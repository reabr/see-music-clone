using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Presets;

/// <summary>
/// A named look for the live view and exports: hand colours, key labels, the look toggles, the
/// background pictures and the watermark. Saved as JSON in the user's settings folder so a
/// chosen style can be applied again with one click. Times, notes and export settings (size,
/// FPS, encoder) are not part of a look.
/// </summary>
public sealed class LookPreset
{
    public static readonly string DefaultLeftHandColorHex = ToHex(NoteColorPalette.DefaultLeftHandColor);
    public static readonly string DefaultRightHandColorHex = ToHex(NoteColorPalette.DefaultRightHandColor);

    public string Name { get; set; } = string.Empty;

    /// <summary>Hand colours as #RRGGBB.</summary>
    public string LeftHandColor { get; set; } = DefaultLeftHandColorHex;

    public string RightHandColor { get; set; } = DefaultRightHandColorHex;

    /// <summary>"Letter", "Solfege" or "None" (matches <see cref="SeeMusicClone.Core.Models.NoteLabelStyle"/>).</summary>
    public string NoteLabelStyle { get; set; } = "Letter";

    public bool ShowFingerNumbers { get; set; }

    public bool ShowSheetMusic { get; set; }

    public bool ShowSheetMusicInVideo { get; set; }

    public bool ShowEffects { get; set; } = true;

    /// <summary>"Sparks", "Streaks", "Rays" or "Embers" (matches <see cref="ParticleStyle"/>).</summary>
    public string Particles { get; set; } = nameof(ParticleStyle.Sparks);

    /// <summary>"Light", "Normal" or "Dense" (matches <see cref="ParticleDensity"/>).</summary>
    public string ParticleAmount { get; set; } = nameof(ParticleDensity.Normal);

    public bool ShowLedStrip { get; set; }

    /// <summary>"Bar", "Crystal" or "Block" (matches <see cref="NoteBodyShape"/>).</summary>
    public string NoteShape { get; set; } = nameof(NoteBodyShape.Bar);

    /// <summary>3D depth: lanes narrow towards a vanishing point above the keyboard.</summary>
    public bool Perspective { get; set; }

    /// <summary>Animated 2D hands: fingertips land on the keys of the notes being played.</summary>
    public bool ShowHands { get; set; }

    public bool FitKeyboardToSong { get; set; } = true;

    public bool ShowChordNames { get; set; }

    public bool ShowDifficulty { get; set; } = true;

    public List<string> BackgroundImagePaths { get; set; } = new();

    public string? WatermarkText { get; set; }

    /// <summary>A copy with its own background list, so editing one preset never changes another.</summary>
    public LookPreset Clone() => new()
    {
        Name = Name,
        LeftHandColor = LeftHandColor,
        RightHandColor = RightHandColor,
        NoteLabelStyle = NoteLabelStyle,
        ShowFingerNumbers = ShowFingerNumbers,
        ShowSheetMusic = ShowSheetMusic,
        ShowSheetMusicInVideo = ShowSheetMusicInVideo,
        ShowEffects = ShowEffects,
        Particles = Particles,
        ParticleAmount = ParticleAmount,
        ShowLedStrip = ShowLedStrip,
        NoteShape = NoteShape,
        Perspective = Perspective,
        ShowHands = ShowHands,
        FitKeyboardToSong = FitKeyboardToSong,
        ShowChordNames = ShowChordNames,
        ShowDifficulty = ShowDifficulty,
        BackgroundImagePaths = new List<string>(BackgroundImagePaths),
        WatermarkText = WatermarkText
    };

    private static string ToHex((byte R, byte G, byte B) color) =>
        $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
