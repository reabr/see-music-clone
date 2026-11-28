"""Export Transkun V2 (MIT licence, github.com/Yujia-Yan/Transkun) to ONNX for the app's native engine.

Run once by a developer, with the Python environment made by tools/setup-transkun.ps1 plus
`pip install onnx onnxruntime`:

    <env>\\Scripts\\python.exe tools\\export-transkun-onnx.py <output folder>

Writes two models:
  transkun_backbone.onnx  frames[1, 1, 691, 4096] (one 16 s mono segment, framed)
                          -> score[90, 691, 691]  interval score, [pitch track, end frame, begin frame]
                             ctx[90, 691, 256]    per-frame features used by the heads
  transkun_heads.onnx     features[N, 768] (begin ctx, end ctx, their product)
                          -> velocity[N, 128] logits, offsets[N, 4] (onset/offset refine logits, presence logits)

The app does everything else in C#: framing, 16 s segmenting, the semi-CRF Viterbi decode, the
note attribute read-out and joining segments, mirroring TransKun.transcribe().
"""
import math
import os
import sys

import moduleconf
import torch
import torch.nn as nn
import torch.nn.functional as F

import transkun

import transkun.LayersTransformer as layers

SEGMENT_FRAMES = 691  # makeFrame of 16 s at 44.1 kHz, hop 1024: ceil(705600 / 1024) + 1


class BackboneExport(nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model
        self.register_buffer("pitches", torch.tensor(model.targetMIDIPitch))

    def forward(self, frames):
        m = self.model
        # The model was trained on stereo; the app feeds mono, duplicated here so the gain
        # normalisation (mean/std over channels, frames and samples) matches exactly.
        frames = frames.expand(1, 2, frames.shape[2], frames.shape[3])
        mean = torch.mean(frames, dim=[1, 2, 3], keepdim=True)
        std = torch.std(frames, dim=[1, 2, 3], keepdim=True)
        frames = (frames - mean) / (std + 1e-8)

        features = m.framewiseFeatureExtractor(frames).contiguous()
        features = features.view(1, *features.shape[-3:])
        ctx = m.backbone(features, outputIndices=self.pitches)  # [1, P, T, D]

        scorer = m.scorer
        size = scorer.size * scorer.expansionFactor
        q, k, diag = scorer.map(ctx).split([size, size, 1], dim=-1)
        q = q / math.sqrt(q.shape[-1])
        s = torch.matmul(q, k.transpose(-1, -2))  # [1, P, end, begin]
        idx = torch.arange(s.shape[-1], dtype=s.dtype)
        s = s * (idx.unsqueeze(-1) - idx.unsqueeze(0)).abs()
        s = s + torch.diag_embed(diag.squeeze(-1))
        return s[0], ctx[0]


class HeadsExport(nn.Module):
    def __init__(self, model):
        super().__init__()
        self.velocity = model.velocityPredictor
        self.offsets = model.refinedOFPredictor

    def forward(self, features):
        return self.velocity(features), self.offsets(features)


def plain_attention(q, k, v):
    # The exporter only maps 4-D scaled_dot_product_attention; Transkun calls it on 5-D tensors.
    w = torch.softmax(torch.matmul(q, k.transpose(-1, -2)) / math.sqrt(q.shape[-1]), dim=-1)
    return torch.matmul(w, v)


def main():
    layers.F = type("F", (), {**{n: getattr(F, n) for n in dir(F) if not n.startswith("__")},
                              "scaled_dot_product_attention": staticmethod(plain_attention)})

    out_dir = sys.argv[1] if len(sys.argv) > 1 else "."
    os.makedirs(out_dir, exist_ok=True)

    pretrained = os.path.join(os.path.dirname(transkun.__file__), "pretrained")
    conf = moduleconf.parseFromFile(os.path.join(pretrained, "2.0.conf"))
    model = conf["Model"].module.TransKun(conf=conf["Model"].config)
    checkpoint = torch.load(os.path.join(pretrained, "2.0.pt"), map_location="cpu")
    model.load_state_dict(checkpoint.get("best_state_dict", checkpoint.get("state_dict")), strict=False)
    model.eval()
    model.backbone.useGradientCheckpoint = False
    torch.set_grad_enabled(False)

    frames = torch.randn(1, 1, SEGMENT_FRAMES, model.windowSize) * 0.1
    torch.onnx.export(
        BackboneExport(model).eval(), (frames,), os.path.join(out_dir, "transkun_backbone.onnx"),
        input_names=["frames"], output_names=["score", "ctx"], opset_version=18, dynamo=True, external_data=False)

    d = model.conf.baseSize * model.conf.scoringExpansionFactor * 3
    torch.onnx.export(
        HeadsExport(model).eval(), (torch.randn(5, d),), os.path.join(out_dir, "transkun_heads.onnx"),
        input_names=["features"], output_names=["velocity", "offsets"],
        dynamic_axes={"features": {0: "n"}, "velocity": {0: "n"}, "offsets": {0: "n"}},
        opset_version=18, dynamo=True, external_data=False)
    print("exported to", out_dir)


if __name__ == "__main__":
    main()
