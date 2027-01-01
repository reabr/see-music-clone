# See Music Clone — free falling-notes piano visualizer for Windows

[![Build](https://github.com/reabr/see-music-clone/actions/workflows/dotnet-desktop.yml/badge.svg?branch=master)](https://github.com/reabr/see-music-clone/actions/workflows/dotnet-desktop.yml)
[![Latest release](https://img.shields.io/github/v/release/reabr/see-music-clone)](https://github.com/reabr/see-music-clone/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/reabr/see-music-clone/total)](https://github.com/reabr/see-music-clone/releases)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Platform: Windows](https://img.shields.io/badge/platform-Windows-0078D6)](https://github.com/reabr/see-music-clone/releases/latest)
[![License: MIT](https://img.shields.io/github/license/reabr/see-music-clone)](LICENSE)
[![Last commit](https://img.shields.io/github/last-commit/reabr/see-music-clone)](https://github.com/reabr/see-music-clone/commits/master)

**A free, open-source SeeMusic / Synthesia alternative:** a Windows desktop piano-roll
(falling notes) visualizer for MIDI, audio, video and sheet music. Load a MIDI file,
transcribe a piano recording or video into notes, or read printed sheet music, then play it
with synchronized falling notes on an 88-key keyboard, save the result as a MIDI or MusicXML
file, and export YouTube-ready MP4 videos with sound — 1080p, 4K or vertical Shorts.

![See Music Clone playing a MIDI file with falling notes](docs/screenshot.png)

## Download

[**Download the latest release for Windows**](https://github.com/reabr/see-music-clone/releases/latest)
— free and open source (MIT). Each release ships a single-file
`SeeMusicClone-<version>-win-x64.exe` that runs straight away and a `.zip` with the full folder.
Requires Windows 10 or 11 (x64).

1. Download the `.exe` from the [latest release](https://github.com/reabr/see-music-clone/releases/latest).
2. Run it and open a `.mid` file — or import a piano recording, a video, or a sheet-music scan.
3. Press Play — or open the Export tab to save a 1080p, 4K or vertical Shorts MP4 for YouTube.

Landing page: https://reabr.github.io/see-music-clone/

## Features

- 88-key piano keyboard with live note highlighting
- Note labels on the keys: letter names (C D E), solfège (Do Re Mi), or none, live and in exports
- Finger numbers: a suggested fingering (1 = thumb ... 5 = little finger) on each falling note,
  live and in exports
- Live sheet music beside the falling notes: the measure being played on treble and bass staves,
  notes lit as they sound, with a play line moving across the bar
- Falling-note visualization synced to MIDI playback
- Polyphonic piano transcription: turns chords in an audio recording into notes
- Monophonic transcription mode for voice, whistling, and solo melody instruments
- Save any loaded or transcribed song as a standard `.mid` file
- Save Audio: export just the soundtrack as an MP3 (320 kbps) or WAV (48 kHz) file, following the
  Export tab's Sound, Hands and Clip choices
- WAV, MP3, AIFF, WMA, M4A, and AAC file import
- Video import (MP4, MOV, MKV, WEBM, AVI, M4V, WMV, FLV): the soundtrack is extracted with ffmpeg and transcribed
- Live microphone note detection with tuning feedback
- MIDI keyboard input for practice: every key and chord note you play is matched exactly to the score
- Ghost notes on a MIDI keyboard: the next keys light on the chosen MIDI output device (a
  keyboard's guide lights) 1.5 s before each note starts, and go dark when it ends or you play it
- A-B loop: repeat any section of the song while practising, with the score fresh on every pass
- Wait for keys: playback pauses on each note or chord until you play it on the keyboard or microphone
- Practice progress: every finished practice run is saved per song, and the `Progress` badge in
  the Practice tab shows the best run's accuracy and how many runs were played
- Save MusicXML: write the notes as a two-staff piano score (right hand treble, left hand bass)
  for MuseScore or printing; timing is written at 120 BPM in 4/4 so the seconds are kept.
  The key signature is detected from the notes (sharps or flats), black keys are spelled for
  that key, notes outside it carry their own sharp, flat or natural sign, and a note held over
  a bar line is written as two tied notes
- Note editor: click a falling note to select it, drag it to another pitch or time, double-click
  empty space to add a note, press Delete to remove it, and Quantize to snap notes to a grid
  (Undo/Redo with Ctrl+Z / Ctrl+Y); edited notes play, export and save as MIDI
- Transpose: shift the whole song up or down a semitone at a time (undoable), to practise in an easier key
- Playback controls with seek, stop, and play/pause
- Adjustable note fall speed
- Adjustable playback speed from 0.25x to 2x
- Audio sync offset control for fine-tuning visual alignment
- Export the current song to MP4; songs transcribed from audio or video keep their original sound in the MP4
- MIDI exports get a piano soundtrack synthesized from a SoundFont (`.sf2`) you choose
- `Piano sound`: songs opened from audio or video can be heard as the detected notes played on piano instead of the original recording (speed slider works; the app and exports use the same SoundFont)
- Export at 1080p, 4K, or vertical Shorts, 30 or 60 fps, with a quality picker
- Normalize loudness (optional): brings exported audio to -14 LUFS with a -1.5 dBTP peak limit,
  the level YouTube and Shorts normalise to, so the video plays as loud as other videos
- Hardware video encoding (NVIDIA NVENC, Intel Quick Sync, AMD AMF) chosen automatically when the
  graphics card supports it, falling back to the CPU (x264) so an export never fails over the encoder
- Songs opened from a video can show that video in the export: picture-in-picture in the
  corner, full frame behind the falling notes, or keyboard aligned (the footage's own
  keyboard replaces the drawn one, fitted with position, scale and rotation sliders)
- Cancel any export; progress shows an estimate of the time left
- Left/right hand colours follow the hands, not a fixed split at middle C
- Video look: glowing notes, light bursts and sparks on key hits, gradient, picture or
  slideshow background, and a watermark (e.g. your channel name)
- Chord names on screen (Am, F, G7...) with the next chord shown beside it, and a
  difficulty rating (1-10, Beginner to Expert) with note count, range and speed
- Export sound choice for recordings: keep the original audio, or play the notes on a piano SoundFont
- Hand-separate exports: right hand only, left hand only, or all three videos in one go
- Auto clip for Shorts: export only the best 30, 60 or 90 seconds (dense chords, both hands, little silence)
- Sheet music import: open MusicXML (`.musicxml`, `.mxl`) directly, or a picture/PDF of
  printed sheet music through Audiveris (installed separately)
- Batch render every MIDI file in a folder
- Check for updates: the `Updates` button asks GitHub for the latest release and offers to open its
  download page, or says you are already on the newest version
- Collapse the settings: the chevron icon at the top right pushes the header, playback row and
  tabs up so the falling notes and keyboard fill the whole window; click it again to bring them back
- Shared layout logic between the live WPF view and the headless video renderer

## Requirements

- Windows
- .NET 10 SDK with the Windows desktop workload
- ffmpeg on `PATH` for video export and video import

Optional:

- A SoundFont (`.sf2`) so exported MIDI videos have sound, e.g. GeneralUser GS
- [Audiveris](https://audiveris.github.io) (needs Java) to read pictures and PDFs of sheet music

Live playback uses the system MIDI output device. On Windows, the built-in
Microsoft GS Wavetable Synth is usually available without extra setup.

## Getting Started

From the repository root:

```powershell
dotnet restore
dotnet build
dotnet run --project src/SeeMusicClone.App
```

You can also open `see-music-clone.sln` in Visual Studio 2022, set
`SeeMusicClone.App` as the startup project, and run it with F5.

## Using The App

1. Pick a transcription mode next to `Open File`. `Piano (chords)` is the default.
2. Click `Open File` and choose a MIDI, audio, video, or sheet music file.
3. For audio, video, or a sheet music picture, wait for analysis to finish. The button
   can cancel analysis.
4. Use `Play`, `Pause`, `Stop`, and the seek bar to control playback.
5. Adjust `Note Speed` to change how quickly notes fall on screen.
6. Adjust `Playback` to change MIDI playback speed. Audio files play at original speed.
7. Click `Save MIDI` (`Ctrl+S`) to write the notes to a `.mid` file.
8. Adjust `Audio Sync` if the visuals need to lead or lag the audio slightly.
9. Pick resolution, fps, and quality under `Export`, then click `Export Video`. Audio and video sources
   include their soundtrack; MIDI songs get sound when `Piano Sound` has a SoundFont selected.
   For songs opened from a video, `Show video` puts the original video in the top-right corner.
   With `Piano sound` on, songs from audio or video export with the notes synthesized on piano
   instead of the recording (needs a `Piano Sound` SoundFont; without one the recording is used).
   `Hands` exports both hands, only the right or left hand, or all three as separate videos
   (`song.mp4`, `song - Right hand.mp4`, `song - Left hand.mp4`). One-hand videos fit the
   keyboard to that hand, so keys are bigger (good for Shorts); with piano sound only that
   hand is heard, the original recording stays whole.
   `Clip` exports only the most interesting 30, 60 or 90 seconds of the song (dense chords,
   both hands playing, little silence), starting a second before its first note; the
   recording, source video and synthesized piano are trimmed to the same section.
   Click `Cancel Export` to stop; the unfinished file is deleted.
10. Click `Batch Render` to export every MIDI file in a folder.
11. Click `Updates` to check GitHub for a newer release. It only asks when you click; if a newer
    version exists it offers to open the release page in your browser. Nothing is downloaded or
    installed automatically.

Settings such as colors, export resolution, fps, quality, SoundFont, and the Audiveris
location are remembered in `%LOCALAPPDATA%\SeeMusicClone\settings.json`.

With the microphone or MIDI keyboard listening, a practice run is saved when every note has
been judged (hit or missed) or the song reaches its end. The `Progress` badge next to `Score`
in the Practice tab shows the song's best accuracy, the notes hit in that run, and how many
runs were played; the status bar says when a run set a new best. Progress is kept per song
in `%LOCALAPPDATA%\SeeMusicClone\practice-stats.json`.

`Ghost notes` in the Practice tab sends the next keys to the `MIDI output` device (usually the
same keyboard as `MIDI keyboard`, picked automatically by name; `Refresh` re-reads the list).
Each note's key lights 1.5 seconds before the note starts, stays lit while it sounds, and goes
dark when it ends or when you play it with `MIDI keyboard` listening. It is off by default;
leave it off if your piano or MIDI software sounds incoming MIDI notes. The device and the
on/off choice are remembered in the settings file.

## Transcription Modes

`Piano – best (Transkun)` runs [Transkun V2](https://github.com/Yujia-Yan/Transkun) (MIT
licence), a model trained only on piano. On a real solo-piano recording scored against its
sheet music it found the notes with F1 0.99, against 0.92 for `Piano (chords)`, including the
melody notes the general model drops. It is built in and needs no setup: the network runs
through ONNX Runtime and the note decoding is a C# port of Transkun's own, giving the same notes
as the Python package (checked note for note on a 100 s recording). Analysis takes about half
the song's length on a typical CPU. `Use GPU (DirectML) for Transkun` in the Transcription tab
(on by default) runs the network on the graphics card when DirectML finds a compatible GPU and
falls back to the CPU otherwise.

`Piano (chords)` runs Spotify's Basic Pitch neural model, embedded in the app. It is
polyphonic, so several notes sounding at once are transcribed separately, and it
resolves note timing to about 12 ms. This is the mode to use for piano recordings.

`Melody (single note)` follows one dominant pitch at a time using YIN autocorrelation.
It is cheaper and steadier on solo voice, whistling, or flute, but it cannot represent
chords: overlapping notes collapse into whichever pitch is loudest.

Basic Pitch is a general-purpose model, and on piano a loud note's overtones (an octave,
an octave and a fifth, two octaves above) show up as extra quieter notes. The `Clean up`
option (on by default, next to the tuning sliders) removes them, and the onset threshold
defaults to 0.6. Both were tuned on a real solo-piano recording scored against its sheet
music: F1 went from 0.62 (reference settings) to 0.72. Turn `Clean up` off if real octaves
go missing; re-open the file to apply. Expect some wrong or missing notes: about 80% of the
real notes are found, and about a third of the shown notes are still extra.

Neither mode separates instruments. Transcribing a full mixed track will pick up
whatever is pitched and prominent, not only the piano. For best results use a solo
piano recording without vocals, strings, or heavy reverb.

## Hands And Video Look

Note colours follow the hand that plays them. Sheet music says it directly (top staff =
right hand), and piano MIDI files with one track per hand are read the same way. For audio
transcriptions and single-track MIDI the app follows both hands through the piece: notes
struck together are split into a left and right part at the point that keeps each hand close
to where it was playing and within reach. On a real ballad recording this put every note in
the right hand, where the old split at middle C got 22% wrong (left-hand chords above C4).
`Save MIDI` writes one track per hand so the hands survive a round trip.

Under `Export`:

- `Finger numbers` (off by default) - a suggested finger (1 = thumb ... 5 = little finger) on
  each falling note, live and in exports. Notes struck together get different fingers, the
  hand only moves as far as it needs to, and scales cross the thumb under or a finger over.
  The same suggestion is drawn in exported videos and batch renders.
- `Effects` - shaded, glowing notes, a light burst where each note hits the keys, particles
  flying up, and a glowing line along the keyboard. The particles are computed from the time
  alone, so the live view matches the video and re-exports are identical.
- `Particles` and `Amount` - the shape and number of particles each struck key gives off
  (with `Effects` on): `Sparks` (small glowing dots that arc up and fall back, the default),
  `Streaks` (fast thin trails of light), `Rays` (soft beams rising from the key) or `Embers`
  (slow embers that drift, twinkle and last much longer); `Light`, `Normal` or `Dense` sets
  how many. Harder-played notes throw brighter particles.
- `LED strip` (off by default) - a simulated light strip just above the keys: each LED lights
  in the hand colour of the key being played, with a glow and a soft wash of light rising
  into the falling notes.
- `Note shape` - how each falling note is drawn, live and in exports: `Bar (classic)` is the
  glossy rounded bar, `Crystal` a faceted gem (darker left facet, lighter right facet, glossy
  centre and a bright ridge), `3D block` the bar with a lit top face that gives it depth.
  Every note sits centred on its key and is a little narrower than the key, so neighbouring
  notes keep a gap; in portrait (Shorts) videos black-key notes are widened so they stay as
  readable as white-key ones.
- `3D perspective` (off by default) - a depth view: the notes fall down lanes that narrow
  towards a vanishing point above the keyboard (the keyboard edge keeps its full width), so
  notes high in the frame are slimmer and lean towards the centre. Works with every note shape.
  In the live view the note editor still uses the flat note positions for clicking and dragging.
- `Hands` (off by default) - animated 2D hands play along with the notes: each finger of each
  hand is a rounded capsule rising from its key, the fingertip slides to its next key during
  the short travel before that note and presses the key (with a small glow) while the note
  sounds. The fingers follow the same fingering as `Finger numbers` (`FingerAssigner`): a
  finger fades in above its first key and fades out after its last note. Left-hand fingers use
  the left-hand colour, right-hand fingers the right-hand colour. Live and in exports.
- `Background` - pictures behind the falling notes, cropped to fill and dimmed so the notes
  stay readable. Pick several (Ctrl/Shift in the file dialog) for a slideshow: the live view
  and the export show them in file-name order, each for an equal part of the song, with a
  1.5 s fade between them. Click again to add more or remove them. Without one, a dark
  gradient is used.
- Watermark box - text such as your channel name, shown in the top-right corner.
- `Chord names` (off by default) - the export names the chord being played at the top centre, with the next
  chord small beside it. Chords are found from the notes (triads, 7ths, sus, dim, slash
  chords for inversions); stretches without a clear chord show nothing.
- `Difficulty` - the title card shows a 1-10 rating (Beginner, Easy, Intermediate, Advanced,
  Expert) with a coloured meter, the note count, octave range and busiest speed; the same
  badge sits in the top-left corner for the first 6 seconds of the notes. The rating weighs
  notes per second, the busiest 3 seconds, chord size, hand jumps and range.
- `Score in video` (off by default) - exported videos draw the sheet-music panel in the
  top-left corner: the measure being played with its key signature, the sounding notes lit
  in their hand colour and a play line across the bar, exactly as in the live view. The
  panel takes a little under half the width in landscape frames and nearly the full width
  at the top of portrait (Shorts) frames; the difficulty badge moves below it.
- `Preset` / `Preset name` / `Save preset` / `Delete` / `Reset look` - save the current look
  under a name and bring it back later. A preset holds the hand colours, key labels, finger
  numbers, sheet-music toggles, effects, particle style and amount, LED strip, note shape,
  3D perspective, hands, fit keys to song, chord names, difficulty, the
  background pictures and the watermark; export-only settings (title card, size, FPS,
  encoder) are not part of it. Pick a preset in the list to apply it straight away; saving
  under an existing name replaces that preset. Presets are kept in
  `%LOCALAPPDATA%\SeeMusicClone\look-presets.json`. `Reset look` returns to the default look
  (default colours, letter labels, effects on, no background or watermark).

These settings are remembered and also used by `Batch Render`, together with your hand colours.

## Live Sheet Music View

Tick `Sheet music` in the Look tab to show the score beside the falling notes (it is off by
default and applies to the live view). The panel follows playback like a scrolling score: it
shows up to three systems stacked, the measure being played on top and the next two below it,
and the page scrolls one system up as each measure starts. Every system is drawn on a treble
staff for the right hand and a bass staff for the left hand, notes sounding now are lit in
their hand colour, notes already played are dimmed, and upcoming notes are bright. A play line
sweeps the bar of the current system and a thin progress bar shows the measure's position.

The layout uses the same 120 BPM 4/4 grid as `Save MusicXML` (quarter notes of half a second,
two-second bars), so notes are placed by their real start times: chords share a stem, long
notes are open, short notes get flags, and durations that are half plus a half get a dot (a
dotted quarter is a quarter with a dot). Eighth notes and shorter are joined by beams: notes
that follow each other without a gap inside one beat share one beam per note value (one beam
for eighths, two for sixteenths), with all the stems of a beam pointing the same way.

The key is worked out from the song's notes (Krumhansl-Schmuckler key profiles, major and
minor; minor keys use their relative major's signature) and printed after each clef: sharp
keys show sharps (F# C# G# ...) and spell the black keys with sharps, flat keys show flats
(Bb Eb Ab ...) and spell them with flats. A note whose accidental is already in the key
signature gets no sign beside it; a note outside the key gets its own sharp, flat or natural.
An accidental then holds for the rest of the measure on that letter and octave of that staff,
so a repeated F sharp is signed once, and a plain F later in the bar shows a natural.

A note that rings over a bar line is written as two tied notes: the first ends at the bar
line with a tie curving out to the right, and the next measure starts with the continuation
and a tie coming in from the left (in the stacked live view, at the start of the next
system). `Save MusicXML` writes the same tied notes, so MuseScore and the sheet-music import
read them back as one held note.

The notation glyphs (clefs, key-signature sharps and flats, accidentals and the tempo mark's
quarter note) are drawn with the bundled Bravura music font (SMuFL, `Fonts\Bravura.otf` next to
the app, SIL OFL 1.1), placed by its staff-space registration so they sit on the right lines.
If that file is missing the panel falls back to Segoe UI Symbol.

The same panel is drawn into exported videos when `Score in video` is ticked in the Look tab
(off by default): the measure being played and its key signature, in the top-left corner.
The live panel stacks the current measure and the next two as scrolling systems; the video
overlay shows only the measure being played, sized to the frame.
The live score is a guide tied to the falling notes; for the full score with repeats and
the original tempo use `Save MusicXML` and open it in MuseScore.

## Sheet Music

MusicXML files (`.musicxml`, `.xml`, `.mxl`) open directly: notes, chords, ties, both
staves, tempo and dynamics marks, transposing instruments, and repeats with first and
second endings are read. D.C., D.S. and Coda jumps are not followed. Scores without a
tempo mark play at 120 BPM. MuseScore.com and IMSLP offer many scores as MusicXML.

Pictures and PDFs (`.png`, `.jpg`, `.tif`, `.bmp`, `.pdf`) are read with
[Audiveris](https://audiveris.github.io), a free optical music recognition program that
you install separately (it needs Java). The app finds it in Program Files or on `PATH`,
or asks you to locate `Audiveris.exe` once. Recognition takes roughly 30 seconds per page.

Recognition is never perfect. Use clean, straight, printed scans at 300 DPI or more;
phone photos and handwriting give poor results. The recognized `.mxl` is saved next to
the picture (existing files are never overwritten), so you can fix wrong notes in
MuseScore and open the corrected `.mxl` again.

## Video Export

The renderer sends raw frames to ffmpeg and writes H.264 MP4 files. When the song
was transcribed from an audio or video file, that audio is muxed in as an AAC track
(delayed by the title card, so it stays in sync).

MIDI songs have no recording, so the exporter synthesizes one with
[MeltySynth](https://github.com/sinshu/meltysynth) and a SoundFont you pick with
`Piano Sound` (or the `Piano sound` field in Batch Render). Any General MIDI or piano
`.sf2` works, for example GeneralUser GS or a Salamander Grand Piano SoundFont. When you
pick none, the app uses its built-in piano (`SoundFonts\piano.sf2` next to the app, the
FreePats Upright Piano KW, CC0). Builds without that file and without a chosen
SoundFont export MIDI videos silent.

Playback in the app uses the same SoundFont, so what you hear is what you export. Without a
SoundFont (or if it cannot be loaded) the app plays the basic Windows MIDI synth.

The piano is rendered at 48 kHz with a medium room reverb (reverb send 60), since piano
SoundFonts are recorded dry. A MIDI file that sets its own reverb (CC 91) keeps it.
The sustain pedal is played too: `Piano – best (Transkun)` detects it in the recording,
MIDI files keep their own (CC 64), and Save MIDI writes it out, so notes ring on like a
real pedalled piano instead of stopping as soon as each key lifts.
For the most natural sound pick a dedicated piano SoundFont (Salamander, FreePats);
General MIDI game sets such as `Touhou.sf2` have small, short piano samples.

Note speed is tuned for 1080p and scaled with the frame size, so a 4K video shows the
same notes on screen as 1080p, only sharper. 4K at 60 fps is slow to render.

When a song was opened from a video and `Show video` is on, the original video is shown
in the export. `Footage layout` picks where: `Picture in picture (corner)` overlays it in
the top-right corner (about a third of the width in landscape, half in Shorts), and
`Full frame (behind the notes)` fills the whole frame behind the falling notes and
keyboard — the footage then replaces the background (gradient, pictures) and is darkened
so the notes stay readable. In both layouts the footage starts with the notes after the
title card; with full frame, a dark fill shows until the footage starts and the last
footage frame is held after it ends. The `Footage sync` slider (from -10 s to +10 s)
shifts the footage against the notes: a positive value shows the footage later (it starts
that many seconds after the notes), a negative value shows it earlier (the first seconds
of the footage are skipped). `Keyboard aligned (fit the footage)` also puts the footage
behind the notes, but leaves out the drawn keyboard, keys, hands and LED strip, so the
piano in the footage shows where the notes land. Four footage sliders fit the footage to
your piano: `Footage sideways` and `Footage up / down` (percent of the frame width and
height; positive moves the footage right or down), `Footage scale` (1.00 covers the
frame, 2.00 doubles it) and `Footage rotation` around the centre (positive turns the
footage clockwise). Anything the footage no longer covers shows the dark fill, and
`Reset fit` puts everything back. The layout, sync offset and fit values are remembered
in the settings file. Automatic keyboard detection and keying (cutting the keyboard out
of the footage) are not planned for now.

For batch export, choose:

- input folder containing `.mid` or `.midi` files
- output folder for generated `.mp4` files
- resolution (720p, 1080p, 4K, or vertical 1080x1920)
- frame rate (30 or 60)
- note speed
- quality
- optional title card and note labels
- optional SoundFont, so every video gets piano sound

Fps, quality, and SoundFont start with the main window's export settings. `Cancel`
stops the run; files already finished are kept.

If ffmpeg is not on `PATH`, set `BatchRenderOptions.FfmpegPath` to the full path
of `ffmpeg.exe`.

## Project Structure

```text
Directory.Build.props    shared compiler/analyzer settings
Directory.Packages.props central NuGet package versions
src/
  SeeMusicClone.App/      WPF desktop application
  SeeMusicClone.Core/     MIDI, audio, sheet music, playback helpers, rendering, and export
tests/
  SeeMusicClone.Core.Tests/ unit tests for the core library
```

Key files:

- `src/SeeMusicClone.App/MainWindow.xaml` - main playback and visualization UI
- `src/SeeMusicClone.App/Controls/FallingNotesControl.cs` - live falling notes
- `src/SeeMusicClone.App/Controls/PianoKeyboardControl.cs` - 88-key keyboard
- `src/SeeMusicClone.App/ViewModels/MainViewModel.cs` - playback, export, and UI state
- `src/SeeMusicClone.App/Views/BatchRenderWindow.xaml` - batch export dialog
- `src/SeeMusicClone.App/Assets/app.ico` - app icon, generated by `tools/make_icon.py` (Pillow)
- `src/SeeMusicClone.Core/Midi/MidiLoader.cs` - MIDI parsing
- `src/SeeMusicClone.Core/Midi/MidiWriter.cs` - writes notes back out as a `.mid` file
- `src/SeeMusicClone.Core/Audio/AudioFileTranscriber.cs` - monophonic audio-to-note transcription
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchTranscriber.cs` - polyphonic piano transcription
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchModel.cs` - ONNX model windowing and inference
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchNoteBuilder.cs` - activations to discrete notes
- `src/SeeMusicClone.Core/Audio/Transcription/NoteCleanup.cs` - removes overtone ghosts and re-joins split held notes
- `src/SeeMusicClone.Core/Audio/Transcription/TranskunTranscriber.cs` - Transkun piano transcription (segments, read-out)
- `src/SeeMusicClone.Core/Audio/Transcription/TranskunModel.cs` - Transkun ONNX models
- `src/SeeMusicClone.Core/Audio/Transcription/TranskunDecoder.cs` - semi-CRF Viterbi decode, joining segments
- `tools/export-transkun-onnx.py` - developer only: re-exports the Transkun ONNX models (Python env from `tools/setup-transkun.ps1` + `pip install onnx onnxruntime onnxscript`)
- `src/SeeMusicClone.Core/Playback/PlaybackController.cs` - MIDI playback control
- `src/SeeMusicClone.Core/Rendering/PianoLayout.cs` - shared key layout
- `src/SeeMusicClone.Core/Rendering/FrameRenderer.cs` - headless frame renderer (effects, background, watermark)
- `src/SeeMusicClone.Core/Rendering/HandAssigner.cs` - decides left/right hand per note
- `src/SeeMusicClone.Core/Rendering/HitEffects.cs` - deterministic key-hit sparks
- `src/SeeMusicClone.Core/Batch/BatchRenderer.cs` - ffmpeg video export pipeline (audio mux, video overlay, cancel)
- `src/SeeMusicClone.Core/Audio/MidiAudioRenderer.cs` - MIDI to WAV with a SoundFont for exports
- `src/SeeMusicClone.Core/Media/MediaAudioExtractor.cs` - pulls the soundtrack out of video files
- `src/SeeMusicClone.Core/Notation/MusicXmlLoader.cs` - MusicXML / `.mxl` to notes
- `src/SeeMusicClone.Core/Notation/SheetMusicFont.cs` - bundled Bravura music font and its SMuFL glyphs
- `src/SeeMusicClone.Core/Notation/SheetMusicImporter.cs` - sheet music to a playable MIDI song
- `src/SeeMusicClone.Core/Notation/AudiverisRunner.cs` - runs Audiveris on pictures and PDFs

## Dependencies

- `Melanchall.DryWetMidi` for MIDI parsing, playback, and writing
- `MeltySynth` for rendering MIDI to audio with a SoundFont during export
- `NAudio` for microphone capture and audio-file decoding/playback/resampling
- `Microsoft.ML.OnnxRuntime` for neural transcription inference
- `SkiaSharp` for headless frame rendering during export
- `ffmpeg` for MP4 encoding
- Transkun V2 (MIT, Yujia Yan) exported to ONNX (`Models\transkun_*.onnx`, 57 MB, shipped next to the app) for the most accurate piano transcription
- Bravura (SIL OFL 1.1, Steinberg) SMuFL music font for the sheet-music glyphs (`Fonts\Bravura.otf`, shipped next to the app)
- Audiveris (optional, separate install, AGPL) for reading pictures and PDFs of sheet music.
  It is run as a separate program and is not bundled

The piano transcription model is Spotify's Basic Pitch (`nmp.onnx`, Apache-2.0, 230 KB).
It is embedded in `SeeMusicClone.Core` at
`src/SeeMusicClone.Core/Audio/Transcription/Assets/nmp.onnx`, so there is no separate
model file to install or download at runtime.

NuGet dependencies are restored automatically by `dotnet restore`.

## Troubleshooting

If playback has no sound, check that Windows has an available MIDI output device
and that system audio is not muted.

If export fails, confirm that `ffmpeg` is installed and available from a terminal:

```powershell
ffmpeg -version
```

The error message includes ffmpeg's own last line, which usually names the problem.
Restart the app after installing ffmpeg so it sees the updated `PATH`.

If an exported MIDI video is silent, choose a SoundFont with `Piano Sound`.

If a picture of sheet music gives no notes or many wrong ones, use a sharper, straight,
printed scan (300 DPI or more), or fix the saved `.mxl` in MuseScore and open it again.
If Audiveris is not found, install it or point the app to `Audiveris.exe` when asked.

If restore fails because a package version is unavailable, update the affected
package version in the relevant `.csproj` file and restore again.

## FAQ

**Is there a free alternative to SeeMusic?**
Yes. See Music Clone is a free, open-source (MIT) Windows alternative to SeeMusic: falling
notes, an 88-key keyboard, MIDI-keyboard practice, virtual hands, look presets and MP4
export — no subscription.

**Is there a free Synthesia alternative for Windows?**
See Music Clone covers the visualizer and practice side for free: falling notes, MIDI
keyboard play-along, A-B loop, wait-for-keys and ghost notes on the keyboard's guide lights.

**How do I make falling-notes piano videos for YouTube?**
Open a MIDI file (or transcribe an audio or video recording), pick a look, then use the
Export tab: 1080p, 4K or vertical Shorts, 30 or 60 fps, normalize loudness, and export an
MP4 with sound.

**Can it turn a piano recording or a video into falling notes?**
Yes. Polyphonic transcription turns chords in a recording into notes; video import extracts
the soundtrack with ffmpeg and transcribes it; printed sheet music is read with Audiveris.

**Does it work with a MIDI keyboard?**
Yes — play along to the score with A-B loop, wait-for-keys, finger numbers, ghost notes on
the keyboard's guide lights, and practice progress.

**Which files can it open and save?**
Opens MIDI (`.mid`), audio (WAV, MP3, AIFF, WMA, M4A, AAC), video (MP4, MOV, MKV, WEBM, AVI,
M4V, WMV, FLV) and sheet-music images or PDFs. Saves MIDI, MusicXML, MP3/WAV audio and MP4
video.

**Is it really free?**
Yes — MIT license, source on GitHub, downloads from the releases page.

## License

See Music Clone is released under the [MIT License](LICENSE). The bundled models and assets keep
their own licences: Basic Pitch (Apache-2.0), Transkun V2 (MIT, see
`src/SeeMusicClone.Core/Audio/Transcription/Assets/Transkun/LICENSE`) and the Bravura music font
(SIL OFL 1.1, see `src/SeeMusicClone.Core/Notation/Assets/Fonts/LICENSE.txt`). Audiveris (AGPL)
is not bundled; the app only runs it if you install it yourself.
