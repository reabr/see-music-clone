using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class PianoLayoutTests
{
    [Fact]
    public void GetFittedRange_WithNoNotes_ReturnsFullKeyboard()
    {
        Assert.Equal(
            (PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote),
            PianoLayout.GetFittedRange([]));
    }

    [Fact]
    public void GetFittedRange_AddsOneWhiteKeyEachSide()
    {
        // E3 (52) .. G5 (79) -> D3 (50) .. A5 (81)
        Assert.Equal((50, 81), PianoLayout.GetFittedRange([52, 60, 79]));
    }

    [Fact]
    public void GetFittedRange_BlackKeyAtEdge_EndsOnWhiteKeys()
    {
        // C#3 (49) .. F#5 (78) -> C3 (48) .. G5 (79)
        var (low, high) = PianoLayout.GetFittedRange([49, 78]);
        Assert.Equal((48, 79), (low, high));
        Assert.False(PianoLayoutHelper.IsBlackKey(low));
        Assert.False(PianoLayoutHelper.IsBlackKey(high));
    }

    [Fact]
    public void GetFittedRange_NarrowMelody_WidensToTwoOctaves()
    {
        // D4..G4 is a narrow melody -> widened to at least 24 keys, ends on white keys.
        var (low, high) = PianoLayout.GetFittedRange([62, 64, 67]);
        Assert.True(high - low + 1 >= 24);
        Assert.True(low <= 61 && high >= 68);
        Assert.False(PianoLayoutHelper.IsBlackKey(low));
        Assert.False(PianoLayoutHelper.IsBlackKey(high));
    }

    [Fact]
    public void GetFittedRange_AtKeyboardEdges_StaysWithin88Keys()
    {
        var (low, high) = PianoLayout.GetFittedRange([21, 22]);
        Assert.Equal(PianoLayoutHelper.LowestNote, low);
        Assert.True(high - low + 1 >= 24);

        (low, high) = PianoLayout.GetFittedRange([108]);
        Assert.Equal(PianoLayoutHelper.HighestNote, high);
        Assert.True(high - low + 1 >= 24);
    }

    [Fact]
    public void Compute_WithRange_SpreadsOnlyThoseKeysAcrossTheWidth()
    {
        var keys = PianoLayout.Compute(1080, 100, lowestNote: 48, highestNote: 83);

        Assert.Equal(36, keys.Count);
        Assert.Equal(48, keys.Min(k => k.NoteNumber));
        Assert.Equal(83, keys.Max(k => k.NoteNumber));
        var whites = keys.Where(k => !k.IsBlack).ToList();
        Assert.Equal(21, whites.Count);
        Assert.Equal(1080.0 / 21, whites[0].Width, 6);
        Assert.All(keys, k => Assert.InRange(k.X, 0, 1080));
    }
}
