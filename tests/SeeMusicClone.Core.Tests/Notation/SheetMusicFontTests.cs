using SeeMusicClone.Core.Notation;
using SkiaSharp;

namespace SeeMusicClone.Core.Tests.Notation;

public sealed class SheetMusicFontTests
{
    [Fact]
    public void FontFile_IsCopiedNextToTheApp_WithItsLicence()
    {
        Assert.True(SheetMusicFont.Exists, $"Expected the bundled music font at {SheetMusicFont.FilePath}");
        string? directory = Path.GetDirectoryName(SheetMusicFont.FilePath);
        Assert.NotNull(directory);
        Assert.True(File.Exists(Path.Combine(directory!, "LICENSE.txt")));
    }

    [Theory]
    [InlineData("\uE050", "gClef")]
    [InlineData("\uE062", "fClef")]
    [InlineData("\uE262", "accidentalSharp")]
    [InlineData("\uE260", "accidentalFlat")]
    [InlineData("\uE261", "accidentalNatural")]
    [InlineData("\uE1D5", "metNoteQuarterUp")]
    public void Bravura_ContainsTheSmuflGlyphsTheSheetViewsDraw(string glyph, string name)
    {
        Assert.True(SheetMusicFont.Exists, $"Expected the bundled music font at {SheetMusicFont.FilePath} ({name})");

        using var typeface = SKTypeface.FromFile(SheetMusicFont.FilePath);

        Assert.NotNull(typeface);
        Assert.Equal(SheetMusicFont.FamilyName, typeface!.FamilyName);
        Assert.True(typeface.GetGlyph(glyph[0]) != 0, $"Bravura has no {name} glyph");
    }

    [Fact]
    public void EmSize_IsFourStaffSpaces()
    {
        Assert.Equal(40.0, SheetMusicFont.EmSize(10.0));
    }

    [Fact]
    public void MusicFontGlyphs_UseTheSmuflCodePoints()
    {
        var glyphs = SheetMusicGlyphs.MusicFont;

        Assert.True(glyphs.IsMusicFont);
        Assert.Equal("\uE050", glyphs.TrebleClef);
        Assert.Equal("\uE062", glyphs.BassClef);
        Assert.Equal("\uE262", glyphs.Accidental(NoteAccidental.Sharp));
        Assert.Equal("\uE260", glyphs.Accidental(NoteAccidental.Flat));
        Assert.Equal("\uE261", glyphs.Accidental(NoteAccidental.Natural));
        Assert.Equal(string.Empty, glyphs.Accidental(NoteAccidental.None));
        Assert.Equal("\uE1D5", glyphs.QuarterNote);
    }

    [Fact]
    public void FallbackGlyphs_KeepTheSegoeUiSymbolCharacters()
    {
        var glyphs = SheetMusicGlyphs.Fallback;

        Assert.False(glyphs.IsMusicFont);
        Assert.Equal("\U0001D11E", glyphs.TrebleClef);
        Assert.Equal("\U0001D122", glyphs.BassClef);
        Assert.Equal("\u266F", glyphs.Accidental(NoteAccidental.Sharp));
        Assert.Equal("\u266D", glyphs.Accidental(NoteAccidental.Flat));
        Assert.Equal("\u266E", glyphs.Accidental(NoteAccidental.Natural));
        Assert.Equal("\u2669", glyphs.QuarterNote);
    }
}
