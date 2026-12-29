using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Rendering;

public class NoteLabelTests
{
    [Theory]
    [InlineData(60, "C", "Do")]
    [InlineData(61, "C#", "Do#")]
    [InlineData(62, "D", "Re")]
    [InlineData(64, "E", "Mi")]
    [InlineData(65, "F", "Fa")]
    [InlineData(67, "G", "Sol")]
    [InlineData(69, "A", "La")]
    [InlineData(71, "B", "Si")]
    [InlineData(21, "A", "La")]
    [InlineData(108, "C", "Do")]
    public void GetNoteLabel_LetterAndSolfege(int noteNumber, string letter, string solfege)
    {
        Assert.Equal(letter, PianoLayoutHelper.GetNoteLabel(noteNumber, NoteLabelStyle.Letter));
        Assert.Equal(solfege, PianoLayoutHelper.GetNoteLabel(noteNumber, NoteLabelStyle.Solfege));
    }

    [Fact]
    public void GetNoteLabel_None_IsEmpty()
    {
        Assert.Equal(string.Empty, PianoLayoutHelper.GetNoteLabel(60, NoteLabelStyle.None));
    }

    [Fact]
    public void BlackKeys_HaveSharpNamesInBothStyles()
    {
        Assert.Equal("F#", PianoLayoutHelper.GetNoteLabel(66, NoteLabelStyle.Letter));
        Assert.Equal("Fa#", PianoLayoutHelper.GetNoteLabel(66, NoteLabelStyle.Solfege));
        Assert.Equal("Sol#", PianoLayoutHelper.GetNoteLabel(68, NoteLabelStyle.Solfege));
    }
}
