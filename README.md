# See Music Clone

A Windows desktop piano-roll visualizer for MIDI and audio files. Load a MIDI file
or transcribe piano audio into notes, play it with synchronized falling notes, tune
the visual timing, save the result as a MIDI file, and export visualizations as MP4 video.

## Features

- 88-key piano keyboard with live note highlighting
- Falling-note visualization synced to MIDI playback
- Polyphonic piano transcription: turns chords in an audio recording into notes
- Monophonic transcription mode for voice, whistling, and solo melody instruments
- Save any loaded or transcribed song as a standard `.mid` file
- WAV, MP3, AIFF, WMA, M4A, and AAC file import
- Video import (MP4, MOV, MKV, WEBM, AVI, M4V, WMV, FLV): the soundtrack is extracted with ffmpeg and transcribed
- Live microphone note detection with tuning feedback
- Playback controls with seek, stop, and play/pause
- Adjustable note fall speed
- Adjustable playback speed from 0.25x to 2x
- Audio sync offset control for fine-tuning visual alignment
- Export the current song to MP4; songs transcribed from audio or video keep their original sound in the MP4
- MIDI exports get a piano soundtrack synthesized from a SoundFont (`.sf2`) you choose
- Export at 1080p, 4K, or vertical Shorts, 30 or 60 fps, with a quality picker
- Songs opened from a video can show that video picture-in-picture in the export
- Cancel any export; progress shows an estimate of the time left
- Batch render every MIDI file in a folder
- Shared layout logic between the live WPF view and the headless video renderer

## Requirements

- Windows
- .NET 8 SDK with the Windows desktop workload
- ffmpeg on `PATH` for video export and video import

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
2. Click `Open File` and choose a MIDI, audio, or video file.
3. For audio or video, wait for analysis to finish. The button can cancel analysis.
4. Use `Play`, `Pause`, `Stop`, and the seek bar to control playback.
5. Adjust `Note Speed` to change how quickly notes fall on screen.
6. Adjust `Playback` to change MIDI playback speed. Audio files play at original speed.
7. Click `Save MIDI` (`Ctrl+S`) to write the notes to a `.mid` file.
8. Adjust `Audio Sync` if the visuals need to lead or lag the audio slightly.
9. Pick resolution, fps, and quality under `Export`, then click `Export Video`. Audio and video sources
   include their soundtrack; MIDI songs get sound when `Piano Sound` has a SoundFont selected.
   For songs opened from a video, `Show video` puts the original video in the top-right corner.
   Click `Cancel Export` to stop; the unfinished file is deleted.
10. Click `Batch Render` to export every MIDI file in a folder.

## Transcription Modes

`Piano (chords)` runs Spotify's Basic Pitch neural model, embedded in the app. It is
polyphonic, so several notes sounding at once are transcribed separately, and it
resolves note timing to about 12 ms. This is the mode to use for piano recordings.

`Melody (single note)` follows one dominant pitch at a time using YIN autocorrelation.
It is cheaper and steadier on solo voice, whistling, or flute, but it cannot represent
chords: overlapping notes collapse into whichever pitch is loudest.

Neither mode separates instruments. Transcribing a full mixed track will pick up
whatever is pitched and prominent, not only the piano.

## Video Export

The renderer sends raw frames to ffmpeg and writes H.264 MP4 files. When the song
was transcribed from an audio or video file, that audio is muxed in as an AAC track
(delayed by the title card, so it stays in sync).

MIDI songs have no recording, so the exporter synthesizes one with
[MeltySynth](https://github.com/sinshu/meltysynth) and a SoundFont you pick with
`Piano Sound` (or the `Piano sound` field in Batch Render). Any General MIDI or piano
`.sf2` works, for example GeneralUser GS or a Salamander Grand Piano SoundFont. Without
a SoundFont, MIDI videos stay silent.

Note speed is tuned for 1080p and scaled with the frame size, so a 4K video shows the
same notes on screen as 1080p, only sharper. 4K at 60 fps is slow to render.

When a song was opened from a video and `Show video` is on, the original video is
overlaid picture-in-picture in the top-right corner (about a third of the width in
landscape, half in Shorts), starting with the notes after the title card.

For batch export, choose:

- input folder containing `.mid` or `.midi` files
- output folder for generated `.mp4` files
- resolution
- frame rate
- note speed

If ffmpeg is not on `PATH`, set `BatchRenderOptions.FfmpegPath` to the full path
of `ffmpeg.exe`.

## Project Structure

```text
Directory.Build.props    shared compiler/analyzer settings
Directory.Packages.props central NuGet package versions
src/
  SeeMusicClone.App/      WPF desktop application
  SeeMusicClone.Core/     MIDI loading, playback helpers, rendering, and export
tests/
  SeeMusicClone.Core.Tests/ focused unit tests for core audio behavior
```

Key files:

- `src/SeeMusicClone.App/MainWindow.xaml` - main playback and visualization UI
- `src/SeeMusicClone.App/Controls/FallingNotesControl.cs` - live falling notes
- `src/SeeMusicClone.App/Controls/PianoKeyboardControl.cs` - 88-key keyboard
- `src/SeeMusicClone.App/ViewModels/MainViewModel.cs` - playback, export, and UI state
- `src/SeeMusicClone.App/Views/BatchRenderWindow.xaml` - batch export dialog
- `src/SeeMusicClone.Core/Midi/MidiLoader.cs` - MIDI parsing
- `src/SeeMusicClone.Core/Midi/MidiWriter.cs` - writes notes back out as a `.mid` file
- `src/SeeMusicClone.Core/Audio/AudioFileTranscriber.cs` - monophonic audio-to-note transcription
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchTranscriber.cs` - polyphonic piano transcription
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchModel.cs` - ONNX model windowing and inference
- `src/SeeMusicClone.Core/Audio/Transcription/BasicPitchNoteBuilder.cs` - activations to discrete notes
- `src/SeeMusicClone.Core/Playback/PlaybackController.cs` - MIDI playback control
- `src/SeeMusicClone.Core/Rendering/PianoLayout.cs` - shared key layout
- `src/SeeMusicClone.Core/Rendering/FrameRenderer.cs` - headless frame renderer
- `src/SeeMusicClone.Core/Batch/BatchRenderer.cs` - ffmpeg video export pipeline

## Dependencies

- `Melanchall.DryWetMidi` for MIDI parsing, playback, and writing
- `MeltySynth` for rendering MIDI to audio with a SoundFont during export
- `NAudio` for microphone capture and audio-file decoding/playback/resampling
- `Microsoft.ML.OnnxRuntime` for neural transcription inference
- `SkiaSharp` for headless frame rendering during export
- `ffmpeg` for MP4 encoding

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

If restore fails because a package version is unavailable, update the affected
package version in the relevant `.csproj` file and restore again.
