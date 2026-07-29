using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class ActiveNoteCalculatorTests
{
    [Fact]
    public void GetActiveNotes_UsesExactNoteStartAndEndTimes()
    {
        var notes = new[]
        {
            new PianoNote
            {
                NoteNumber = 60,
                StartTimeSeconds = 1.0,
                DurationSeconds = 0.5
            }
        };

        Assert.Empty(ActiveNoteCalculator.GetActiveNotes(notes, 0.999, 140, 500));
        Assert.Contains(60, ActiveNoteCalculator.GetActiveNotes(notes, 1.0, 140, 500));
        Assert.Contains(60, ActiveNoteCalculator.GetActiveNotes(notes, 1.5, 140, 500));
        Assert.Empty(ActiveNoteCalculator.GetActiveNotes(notes, 1.501, 140, 500));
    }

    [Fact]
    public void GetActiveKeyStates_ReleasesAfterEndForSpringAnimation()
    {
        var notes = new[]
        {
            new PianoNote
            {
                NoteNumber = 64,
                StartTimeSeconds = 1.0,
                DurationSeconds = 0.4
            }
        };

        var held = ActiveNoteCalculator.GetActiveKeyStates(notes, 1.3)[64];
        var releasing = ActiveNoteCalculator.GetActiveKeyStates(notes, 1.45)[64];

        Assert.Equal(1.0, held.PressAmount, precision: 3);
        Assert.InRange(releasing.PressAmount, 0.0, 1.0);
        Assert.Empty(ActiveNoteCalculator.GetActiveKeyStates(notes, 1.7));
    }

    [Fact]
    public void GetActiveKeyStates_GivesShortNotesVisibleFlash()
    {
        var notes = new[]
        {
            new PianoNote
            {
                NoteNumber = 57,
                StartTimeSeconds = 2.0,
                DurationSeconds = 0.03
            }
        };

        var state = ActiveNoteCalculator.GetActiveKeyStates(notes, 2.01)[57];

        Assert.False(state.IsRightHand);
        Assert.True(state.PressAmount >= 0.8);
    }
}
