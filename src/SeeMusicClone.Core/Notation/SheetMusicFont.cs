namespace SeeMusicClone.Core.Notation;

/// <summary>
/// Where the sheet-music views find their notation font: Bravura (Steinberg, SIL OFL 1.1), copied
/// next to the app as Fonts\Bravura.otf. Its glyphs are SMuFL music symbols (Private Use Area
/// U+E000..U+F3FF) designed for scoring: 1 em = 4 staff spaces, the baseline sits on the staff
/// line or space a glyph belongs to (a clef's baseline is on the line its pitch names), and the
/// leftmost ink point is at x = 0. When the file is missing both views fall back to the Segoe UI
/// Symbol characters for the same symbols, sized and centred by measured bounds.
/// </summary>
public static class SheetMusicFont
{
    public const string FileName = "Bravura.otf";

    public const string FamilyName = "Bravura";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "Fonts", FileName);

    public static bool Exists => File.Exists(FilePath);

    /// <summary>Em size of a SMuFL glyph for a staff-space size: Bravura is designed at 1 em = 4 staff spaces.</summary>
    public static double EmSize(double staffSpace) => staffSpace * 4.0;

    // SMuFL code points in Bravura: gClef, fClef, accidentalSharp, accidentalFlat, accidentalNatural,
    // metNoteQuarterUp (the quarter note of a tempo mark).
    public const string TrebleClef = "\uE050";
    public const string BassClef = "\uE062";
    public const string Sharp = "\uE262";
    public const string Flat = "\uE260";
    public const string Natural = "\uE261";
    public const string QuarterNote = "\uE1D5";

    // Segoe UI Symbol characters for the same symbols, used only when Bravura is missing.
    public const string FallbackTrebleClef = "\U0001D11E";
    public const string FallbackBassClef = "\U0001D122";
    public const string FallbackSharp = "\u266F";
    public const string FallbackFlat = "\u266D";
    public const string FallbackNatural = "\u266E";
    public const string FallbackQuarterNote = "\u2669";
}

/// <summary>
/// The notation glyphs one renderer draws with: Bravura's SMuFL code points when the font loaded,
/// otherwise the Segoe UI Symbol characters for the same symbols.
/// </summary>
public sealed class SheetMusicGlyphs
{
    /// <summary>True for the SMuFL set (place glyphs by staff position and 1 em = 4 staff spaces).</summary>
    public bool IsMusicFont { get; init; }

    public required string TrebleClef { get; init; }

    public required string BassClef { get; init; }

    public required string Sharp { get; init; }

    public required string Flat { get; init; }

    public required string Natural { get; init; }

    public required string QuarterNote { get; init; }

    /// <summary>The sign for an accidental; empty for <see cref="NoteAccidental.None"/>.</summary>
    public string Accidental(NoteAccidental accidental) => accidental switch
    {
        NoteAccidental.Sharp => Sharp,
        NoteAccidental.Flat => Flat,
        NoteAccidental.Natural => Natural,
        _ => string.Empty
    };

    /// <summary>Bravura's SMuFL glyphs: 1 em = 4 staff spaces, baseline on the glyph's staff position.</summary>
    public static SheetMusicGlyphs MusicFont { get; } = new()
    {
        IsMusicFont = true,
        TrebleClef = SheetMusicFont.TrebleClef,
        BassClef = SheetMusicFont.BassClef,
        Sharp = SheetMusicFont.Sharp,
        Flat = SheetMusicFont.Flat,
        Natural = SheetMusicFont.Natural,
        QuarterNote = SheetMusicFont.QuarterNote
    };

    /// <summary>The Segoe UI Symbol characters used when the Bravura file is missing.</summary>
    public static SheetMusicGlyphs Fallback { get; } = new()
    {
        IsMusicFont = false,
        TrebleClef = SheetMusicFont.FallbackTrebleClef,
        BassClef = SheetMusicFont.FallbackBassClef,
        Sharp = SheetMusicFont.FallbackSharp,
        Flat = SheetMusicFont.FallbackFlat,
        Natural = SheetMusicFont.FallbackNatural,
        QuarterNote = SheetMusicFont.FallbackQuarterNote
    };
}
