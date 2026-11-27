"""See Music Clone - Transkun runner.

Transcribes a WAV file with Transkun V2 (MIT licence, github.com/Yujia-Yan/Transkun) and writes
a MIDI file. Reads WAV with scipy, so it needs no ffmpeg. The app writes this script next to its
settings and runs it with the Python of the Transkun environment.

Usage: python transkun_runner.py <in.wav> <out.mid>
Exit codes: 0 ok, 2 Transkun not installed, 1 other error.
"""
import os
import sys
import time


def main():
    wav, out_mid = sys.argv[1], sys.argv[2]
    try:
        import moduleconf
        import numpy as np
        import torch
        import torchaudio  # noqa: F401  (Transkun builds its mel frontend with it)
        from scipy.io import wavfile

        import transkun
        from transkun.Data import writeMidi
    except ImportError as error:
        print(f"MISSING {error}", flush=True)
        return 2

    pretrained = os.path.join(os.path.dirname(transkun.__file__), "pretrained")
    conf_manager = moduleconf.parseFromFile(os.path.join(pretrained, "2.0.conf"))
    model = conf_manager["Model"].module.TransKun(conf=conf_manager["Model"].config)
    checkpoint = torch.load(os.path.join(pretrained, "2.0.pt"), map_location="cpu")
    model.load_state_dict(checkpoint.get("best_state_dict", checkpoint.get("state_dict")), strict=False)
    model.eval()
    torch.set_grad_enabled(False)
    print("MODEL_LOADED", flush=True)

    fs, audio = wavfile.read(wav)
    audio = audio.astype(np.float32)
    if audio.ndim == 1:
        audio = audio[:, None]
    if audio.shape[1] == 1:
        audio = np.repeat(audio, 2, axis=1)  # the model was trained on stereo
    if fs != model.fs:
        import soxr
        audio = soxr.resample(audio, fs, model.fs)

    started = time.time()
    notes = model.transcribe(torch.from_numpy(np.ascontiguousarray(audio)), discardSecondHalf=False)
    writeMidi(notes).write(out_mid)
    print(f"DONE {len(notes)} {time.time() - started:.1f}", flush=True)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as error:  # report to the app, which shows the last lines
        print(f"ERROR {type(error).__name__}: {error}", flush=True)
        sys.exit(1)
