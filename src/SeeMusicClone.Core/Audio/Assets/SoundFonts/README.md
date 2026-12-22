# Bundled piano SoundFont

`piano.sf2` here is copied next to the app as `SoundFonts\piano.sf2` and used for piano sound
in the app and in exports when no SoundFont is chosen in the app (`BundledSoundFont.Resolve`).

Source: FreePats "Upright Piano KW", a Kawai upright recorded by Gonzalo and Roberto
(https://github.com/freepats/upright-piano-KW, release v1.0.0), released under CC0 1.0 (public
domain dedication). See `LICENSE.txt`. Converted from SFZ + FLAC with `tools/build-piano-sf2.py`.

To replace it, drop another `.sf2` here named `piano.sf2` (keep it under GitHub's 100 MB file limit)
and update `LICENSE.txt`.
