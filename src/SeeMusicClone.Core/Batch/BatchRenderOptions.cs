using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Batch;

public sealed class BatchRenderOptions
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int Fps { get; set; } = 30;
    public double NoteSpeedPixelsPerSecond { get; set; } = 220;
    public string OutputFolder { get; set; } = string.Empty;
    public (byte R, byte G, byte B) LeftHandColor { get; set; } = NoteColorPalette.DefaultLeftHandColor;
    public (byte R, byte G, byte B) RightHandColor { get; set; } = NoteColorPalette.DefaultRightHandColor;

    /// <summary>Full path to ffmpeg.exe. If null, assumes "ffmpeg" is on PATH.</summary>
    public string? FfmpegPath { get; set; }

    /// <summary>Show a static title card before the falling notes start.</summary>
    public bool ShowTitleCard { get; set; }

    /// <summary>Title text to show. If null/empty while ShowTitleCard is true, each file's own name is used.</summary>
    public string? TitleText { get; set; }

    public double TitleDurationSeconds { get; set; } = 3.0;

    /// <summary>What the white keys are labelled with in the video: letter names, solfège, or none.</summary>
    public NoteLabelStyle NoteLabelStyle { get; set; } = NoteLabelStyle.Letter;

    /// <summary>Draw the suggested finger (1 = thumb ... 5 = little finger) on each falling note.</summary>
    public bool ShowFingerNumbers { get; set; }

    /// <summary>
    /// Show only the octaves the song plays (at least two) instead of all 88 keys, so keys and
    /// notes are wider. Matters most for narrow frames like Shorts.
    /// </summary>
    public bool FitKeyboardToNotes { get; set; } = true;

    /// <summary>
    /// Show both hands, or only one hand's notes (practice videos, and bigger keys in Shorts
    /// because the keyboard fits that hand's range). A synthesized soundtrack plays only that
    /// hand too; a recording (<see cref="AudioPath"/>) stays whole.
    /// </summary>
    public ExportHands Hands { get; set; } = ExportHands.Both;

    /// <summary>
    /// Optional audio file muxed into the MP4 as its soundtrack, delayed by the title card so it
    /// stays in sync with the notes. Null keeps the video silent.
    /// </summary>
    public string? AudioPath { get; set; }

    /// <summary>
    /// SoundFont (.sf2) used to synthesize a soundtrack from the notes: for MIDI songs, and for
    /// transcribed songs when <see cref="AudioPath"/> is left empty ("Piano sound"). Null or
    /// missing keeps such videos silent. Ignored when <see cref="AudioPath"/> is set.
    /// </summary>
    public string? SoundFontPath { get; set; }

    /// <summary>
    /// Optional source video shown picture-in-picture in the top-right corner, e.g. the
    /// performance a transcription came from. Null shows the falling notes only.
    /// </summary>
    public string? OverlayVideoPath { get; set; }

    /// <summary>
    /// Shifts the source-video overlay in time against the notes: positive shows the footage later
    /// (it starts that many seconds after the notes), negative shows it earlier (the first seconds
    /// of the footage are skipped). The title-card delay comes on top of this.
    /// </summary>
    public double OverlayVideoOffsetSeconds { get; set; }

    /// <summary>
    /// Where the source video sits: picture-in-picture in the corner (default) or full-frame
    /// behind the falling notes. Only matters while <see cref="OverlayVideoPath"/> is set.
    /// </summary>
    public OverlayVideoLayout OverlayVideoLayout { get; set; } = OverlayVideoLayout.PictureInPicture;

    /// <summary>
    /// How the footage is moved behind the notes in <see cref="OverlayVideoLayout.KeyboardAligned"/>
    /// exports (position, scale, rotation). Ignored by the other layouts.
    /// </summary>
    public OverlayVideoFit OverlayVideoFit { get; set; } = OverlayVideoFit.Identity;

    /// <summary>Name the chord being played (and the next one) at the top of the video.</summary>
    public bool ShowChordNames { get; set; }

    /// <summary>Difficulty rating and song stats on the title card and in a corner badge at the start.</summary>
    public bool ShowDifficulty { get; set; }

    /// <summary>Glowing notes, light bursts and sparks where notes hit the keys.</summary>
    public bool ShowEffects { get; set; } = true;

    /// <summary>Draw the sheet-music panel (the measure being played) in the top-left corner of the video.</summary>
    public bool ShowSheetMusicInVideo { get; set; }

    /// <summary>Shape of the particles thrown up from struck keys (while <see cref="ShowEffects"/> is on).</summary>
    public ParticleStyle Particles { get; set; } = ParticleStyle.Sparks;

    /// <summary>How many particles each struck key gives off.</summary>
    public ParticleDensity ParticleAmount { get; set; } = ParticleDensity.Normal;

    /// <summary>Simulated LED strip above the keys, lighting with each key played.</summary>
    public bool ShowLedStrip { get; set; }

    /// <summary>Shape of the falling notes: the classic bar, a faceted crystal or a 3D block.</summary>
    public NoteBodyShape NoteShape { get; set; } = NoteBodyShape.Bar;

    /// <summary>3D depth: notes fall down lanes that narrow towards a vanishing point above the keyboard.</summary>
    public bool Perspective { get; set; }

    /// <summary>Animated 2D hands: fingertips land on the keys of the notes being played.</summary>
    public bool ShowHands { get; set; }

    /// <summary>
    /// Optional pictures behind the falling notes (cropped to fill, dimmed). Several share the song
    /// evenly, in order, with a cross-fade between them. Empty = dark gradient.
    /// </summary>
    public IReadOnlyList<string> BackgroundImagePaths { get; set; } = Array.Empty<string>();

    /// <summary>Optional text such as a channel name, drawn in the top-right corner.</summary>
    public string? WatermarkText { get; set; }

    /// <summary>
    /// Start of a section to export instead of the whole song (see ShortsClipFinder). Notes and
    /// synthesized audio are cut to [ClipStartSeconds, + ClipLengthSeconds]; a recording and the
    /// source video are trimmed at that point. Ignored when ClipLengthSeconds is 0 or less.
    /// </summary>
    public double ClipStartSeconds { get; set; }

    /// <summary>Length of the exported section in seconds; 0 or less exports the whole song.</summary>
    public double ClipLengthSeconds { get; set; }

    /// <summary>x264 constant rate factor: lower is sharper and bigger. 18 is visually lossless.</summary>
    public int Crf { get; set; } = 20;

    /// <summary>x264 preset: slower presets give smaller files at the same quality.</summary>
    public string VideoPreset { get; set; } = "medium";

    /// <summary>
    /// H.264 encoder: <see cref="VideoEncoders.Auto"/> (a hardware encoder when it works, else
    /// libx264), "libx264", "h264_nvenc", "h264_qsv" or "h264_amf". An explicit hardware encoder
    /// that fails to start also falls back to libx264, so an export never fails over the encoder.
    /// </summary>
    public string VideoEncoder { get; set; } = VideoEncoders.Auto;

    /// <summary>
    /// Bring the soundtrack to -14 LUFS (YouTube's playback level) with a -1.5 dBTP peak limit,
    /// so the video plays at the same loudness as other videos and is not turned down.
    /// </summary>
    public bool NormalizeLoudness { get; set; }
}

public sealed class BatchRenderProgress
{
    public string FileName { get; init; } = string.Empty;
    public int FileIndex { get; init; }
    public int TotalFiles { get; init; }
    public double FractionComplete { get; init; } // 0..1 for the current file
    public bool IsFileComplete { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>Linear estimate for the current file; null while there is too little progress to tell.</summary>
    public double? EstimatedSecondsRemaining { get; init; }

    /// <summary>Work happening before frames are drawn (e.g. audio synthesis); null while rendering frames.</summary>
    public string? Stage { get; init; }
}
