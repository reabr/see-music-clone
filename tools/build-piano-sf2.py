"""Builds the bundled piano.sf2 from FreePats' "Upright Piano KW" (CC0), published as SFZ + FLAC.

Source: https://github.com/freepats/upright-piano-KW/releases (UprightPianoKW-20220221.zip)
Usage:  python tools/build-piano-sf2.py <unpacked folder> src/SeeMusicClone.Core/Audio/Assets/SoundFonts/piano.sf2
Needs:  numpy, soundfile

Handles only the SFZ opcodes that instrument uses. One thing is added: the SFZ loops the end of
low notes at a constant level, like an organ, so the volume envelope keeps them dying away at the
rate measured just before the loop.
"""
import math
import re
import struct
import sys
from pathlib import Path

import numpy as np
import soundfile as sf

PAN, HOLD, DECAY, SUSTAIN, RELEASE = 17, 35, 36, 37, 38
CUTOFF, INSTRUMENT, KEY_RANGE, VEL_RANGE, SAMPLE_ID, LOOP_MODE = 8, 41, 43, 44, 53, 54
ENVELOPE_DB = 80.0  # MeltySynth's envelope falls about 80 dB in the stated decay time


def parse_sfz(text):
    scopes = {"global": {}, "group": {}}
    regions, current = [], {}
    for line in text.splitlines():
        line = line.split("//")[0].strip()
        for header, key, value in re.findall(r"<(\w+)>|(\w+)=(\S+)", line):
            if header == "region":
                current = {**scopes["global"], **scopes["group"]}
                regions.append(current)
            elif header:
                current = scopes[header] = {}
            else:
                current[key] = value
    return regions


def timecents(seconds):
    return max(-12000, min(8000, round(1200 * math.log2(seconds))))


def level_db(mono):
    return 10 * math.log10(float(np.mean(mono ** 2)) + 1e-12)


def natural_decay(data, rate, loop_start):
    """Decay in dB per second over the three seconds before the loop, kept within sane limits."""
    mono = data.mean(axis=1)
    step = rate // 4
    levels = [level_db(mono[i:i + step]) for i in range(max(rate, loop_start - 3 * rate), loop_start - step, step)]
    slope = -np.polyfit(np.arange(len(levels)) / 4, levels, 1)[0] if len(levels) > 3 else 4.0
    return float(np.clip(slope, 1.5, 12.0))


def chunk(tag, body):
    return tag + struct.pack("<I", len(body)) + body + b"\0" * (len(body) % 2)


def name(text):
    return text.encode("ascii")[:19].ljust(20, b"\0")


def main(folder, target):
    folder = Path(folder)
    regions = parse_sfz(next(folder.glob("*.sfz")).read_text(encoding="utf-8"))
    pcm, headers, zones = [], [], []
    position = 0

    for r in regions:
        data, rate = sf.read(folder / r["sample"], dtype="float64", always_2d=True)
        if data.shape[1] != 2:
            raise ValueError(f"{r['sample']}: expected stereo")
        low = int(r.get("lokey", r.get("key", 0)))
        high = int(r.get("hikey", r.get("key", 127)))
        root = int(r.get("pitch_keycenter", r.get("key", 60)))
        looped = r.get("loop_mode") == "loop_continuous"
        loop_start = int(r["loop_start"]) if looped else 0
        loop_end = int(r["loop_end"]) + 1 if looped else 0  # SF2 loop end is exclusive

        shared = [(RELEASE, timecents(float(r["ampeg_release"])))]
        if "cutoff" in r:
            shared.append((CUTOFF, round(1200 * math.log2(float(r["cutoff"]) / 8.176))))
        if looped:
            slope = natural_decay(data, rate, loop_start)
            shared += [(HOLD, min(5000, timecents(loop_start / rate))),
                       (DECAY, timecents(ENVELOPE_DB / slope)), (SUSTAIN, 1000), (LOOP_MODE, 1)]

        first = len(headers)
        for side, (letter, kind, pan) in enumerate((("L", 4, -500), ("R", 2, 500))):
            samples = np.clip(np.round(data[:, side] * 32767), -32768, 32767).astype("<i2")
            headers.append(name(Path(r["sample"]).stem + letter) + struct.pack(
                "<IIIIIBbHH", position, position + len(samples), position + loop_start,
                position + loop_end, rate, root, 0, first + 1 - side, kind))
            pcm.append(samples.tobytes() + b"\0" * 92)  # 46 silent samples, required by the format
            position += len(samples) + 46
            zones.append([(KEY_RANGE, low | high << 8),
                          (VEL_RANGE, int(r.get("lovel", 0)) | int(r.get("hivel", 127)) << 8),
                          (PAN, pan), *shared, (SAMPLE_ID, first + side)])

    bags, generators = b"", b""
    count = 0
    for zone in zones:
        bags += struct.pack("<HH", count, 0)
        for operator, amount in zone:
            generators += struct.pack("<HH", operator, amount & 0xFFFF)
        count += len(zone)
    bags += struct.pack("<HH", count, 0)

    info = b"INFO" + chunk(b"ifil", struct.pack("<HH", 2, 1)) + chunk(b"isng", b"EMU8000\0") \
        + chunk(b"INAM", b"Upright Piano KW\0\0") + chunk(b"ICOP", b"CC0 1.0, FreePats project\0")
    preset = b"pdta" \
        + chunk(b"phdr", name("Upright Piano KW") + struct.pack("<HHHIII", 0, 0, 0, 0, 0, 0)
                + name("EOP") + struct.pack("<HHHIII", 0, 0, 1, 0, 0, 0)) \
        + chunk(b"pbag", struct.pack("<HHHH", 0, 0, 1, 0)) + chunk(b"pmod", bytes(10)) \
        + chunk(b"pgen", struct.pack("<HHHH", INSTRUMENT, 0, 0, 0)) \
        + chunk(b"inst", name("Upright Piano KW") + struct.pack("<H", 0) + name("EOI") + struct.pack("<H", len(zones))) \
        + chunk(b"ibag", bags) + chunk(b"imod", bytes(10)) + chunk(b"igen", generators + bytes(4)) \
        + chunk(b"shdr", b"".join(headers) + name("EOS") + bytes(26))
    body = b"sfbk" + chunk(b"LIST", info) + chunk(b"LIST", b"sdta" + chunk(b"smpl", b"".join(pcm))) + chunk(b"LIST", preset)
    Path(target).write_bytes(chunk(b"RIFF", body))
    print(f"{target}: {len(regions)} regions, {Path(target).stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2])
