using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class NoteRenderStyleTests
{
    [Fact]
    public void GetNoteColumn_CentresANoteNarrowerThanItsKey()
    {
        var (x, width) = NoteRenderStyle.GetNoteColumn(keyX: 100, keyWidth: 20, isBlack: false, whiteKeyWidth: 20, tallFrame: false);

        Assert.Equal(20 * NoteRenderStyle.NoteWidthOfKey, width, precision: 9);
        Assert.Equal(100 + (20 - width) / 2, x, precision: 9);
        Assert.True(width < 20, "the note should be narrower than its key");
    }

    [Fact]
    public void GetNoteColumn_LeavesAGapBetweenNeighbouringWhiteKeyNotes()
    {
        var left = NoteRenderStyle.GetNoteColumn(keyX: 100, keyWidth: 20, isBlack: false, whiteKeyWidth: 20, tallFrame: false);
        var right = NoteRenderStyle.GetNoteColumn(keyX: 120, keyWidth: 20, isBlack: false, whiteKeyWidth: 20, tallFrame: false);

        Assert.True(right.X - (left.X + left.Width) > 0, "neighbouring notes should not touch");
    }

    [Fact]
    public void GetNoteColumn_LandscapeBlackKeyNoteIsAShareOfItsOwnNarrowerKey()
    {
        double blackKeyWidth = 20 * 0.62;

        var (x, width) = NoteRenderStyle.GetNoteColumn(keyX: 50, keyWidth: blackKeyWidth, isBlack: true, whiteKeyWidth: 20, tallFrame: false);

        Assert.Equal(blackKeyWidth * NoteRenderStyle.NoteWidthOfKey, width, precision: 9);
        Assert.Equal(50 + (blackKeyWidth - width) / 2, x, precision: 9);
    }

    [Fact]
    public void GetNoteColumn_TallFrameWidensBlackKeyNotesBeforeTheShare()
    {
        double blackKeyWidth = 10 * 0.62;

        var (x, width) = NoteRenderStyle.GetNoteColumn(keyX: 50, keyWidth: blackKeyWidth, isBlack: true, whiteKeyWidth: 10, tallFrame: true);

        Assert.Equal(10 * NoteRenderStyle.PortraitBlackNoteWidthOfWhiteKey * NoteRenderStyle.NoteWidthOfKey, width, precision: 9);
        Assert.Equal(50 + (blackKeyWidth - width) / 2, x, precision: 9);
        Assert.True(width > blackKeyWidth, "a tall-frame black-key note is wider than the key it sits on");
    }
}
