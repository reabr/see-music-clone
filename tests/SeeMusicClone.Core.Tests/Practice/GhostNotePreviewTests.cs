using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Practice;

namespace SeeMusicClone.Core.Tests.Practice;

public sealed class GhostNotePreviewTests
{
    private static PianoNote Note(int noteNumber, double start, double duration = 0.5) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration
    };

    [Fact]
    public void LitNotesAt_NoNotes_IsEmpty()
    {
        Assert.Empty(GhostNotePreview.LitNotesAt(Array.Empty<PianoNote>(), 1.0));
    }

    [Fact]
    public void LitNotesAt_LightsTheKeyOneAndAHalfSecondsBeforeTheNoteAndUntilItEnds()
    {
        var notes = new[] { Note(60, start: 10.0, duration: 0.5) };
        double appearAt = 10.0 - GhostNotePreview.LookAheadSeconds;

        Assert.Empty(GhostNotePreview.LitNotesAt(notes, appearAt - 0.01));
        Assert.Equal(new[] { 60 }, GhostNotePreview.LitNotesAt(notes, appearAt));
        Assert.Equal(new[] { 60 }, GhostNotePreview.LitNotesAt(notes, 9.99));
        Assert.Equal(new[] { 60 }, GhostNotePreview.LitNotesAt(notes, 10.0));    // sounds: still lit
        Assert.Equal(new[] { 60 }, GhostNotePreview.LitNotesAt(notes, 10.499));
        Assert.Empty(GhostNotePreview.LitNotesAt(notes, 10.5));                  // ended: dark
        Assert.Empty(GhostNotePreview.LitNotesAt(notes, 11.0));
    }

    [Fact]
    public void LitNotesAt_Chord_LightsEveryKeyAscendingWithoutRepeats()
    {
        var notes = new[]
        {
            Note(67, 1.0), Note(60, 1.0), Note(64, 1.0),
            Note(64, 1.2) // the same key struck again while the first is still lit
        };

        Assert.Equal(new[] { 60, 64, 67 }, GhostNotePreview.LitNotesAt(notes, 0.9));
    }

    [Fact]
    public void LitNotesAt_SkipsNoteNumbersOutsideTheMidiRange()
    {
        var notes = new[] { Note(-1, 0.0), Note(0, 0.0), Note(127, 0.0), Note(128, 0.0), Note(200, 0.0) };

        Assert.Equal(new[] { 0, 127 }, GhostNotePreview.LitNotesAt(notes, 0.1));
    }

    [Fact]
    public void LitNotesAt_RespectsACustomLookAhead()
    {
        var notes = new[] { Note(60, start: 10.0) };

        Assert.Empty(GhostNotePreview.LitNotesAt(notes, 8.5, lookAheadSeconds: 1.0));
        Assert.Equal(new[] { 60 }, GhostNotePreview.LitNotesAt(notes, 9.0, lookAheadSeconds: 1.0));
    }

    [Fact]
    public void Changes_TellsWhichKeysToLightAndWhichToDarken()
    {
        var (turnOn, turnOff) = GhostNotePreview.Changes(previous: new[] { 60, 64 }, current: new[] { 64, 67, 72 });

        Assert.Equal(new[] { 67, 72 }, turnOn);
        Assert.Equal(new[] { 60 }, turnOff);
    }

    [Fact]
    public void Changes_NoChange_IsEmpty()
    {
        var (turnOn, turnOff) = GhostNotePreview.Changes(new[] { 60, 64 }, new[] { 64, 60 });

        Assert.Empty(turnOn);
        Assert.Empty(turnOff);
    }

    [Fact]
    public void Changes_FromNothing_EverythingTurnsOn_AndBackTurnsEverythingOff()
    {
        var (on, off) = GhostNotePreview.Changes(Array.Empty<int>(), new[] { 72, 60, 60, 64 });
        Assert.Equal(new[] { 60, 64, 72 }, on);
        Assert.Empty(off);

        var (onAgain, offNow) = GhostNotePreview.Changes(new[] { 60, 64, 72 }, Array.Empty<int>());
        Assert.Empty(onAgain);
        Assert.Equal(new[] { 60, 64, 72 }, offNow);
    }

    [Fact]
    public void AChordPassesThroughThePreview_OneSwitchOnAtTheLookAhead_OneSwitchOffWhenItEnds()
    {
        var notes = new[] { Note(60, 2.0, 0.5), Note(64, 2.0, 0.5), Note(48, 0.5, 0.4) };
        var lit = new List<int>();
        var events = new List<(double Time, int Note, bool On)>();

        for (int i = 0; i < 30; i++)
        {
            double t = Math.Round(i * 0.1, 1);
            var current = GhostNotePreview.LitNotesAt(notes, t);
            var (turnOn, turnOff) = GhostNotePreview.Changes(lit, current);
            foreach (int n in turnOff) events.Add((t, n, false));
            foreach (int n in turnOn) events.Add((t, n, true));
            lit = current.ToList();
        }

        // 48 lights first (0.5 - 1.5 < 0), 60 and 64 light at 0.5, all go dark after their notes end.
        Assert.Equal(1, events.Count(e => e.Note == 48 && e.On));
        Assert.Equal(1, events.Count(e => e.Note == 48 && !e.On));
        Assert.Equal(1, events.Count(e => e.Note == 60 && e.On));
        Assert.Equal(1, events.Count(e => e.Note == 60 && !e.On));
        Assert.Equal(1, events.Count(e => e.Note == 64 && e.On));
        Assert.Equal(1, events.Count(e => e.Note == 64 && !e.On));
        Assert.Equal(0.5, events.Single(e => e.Note == 60 && e.On).Time);
        Assert.Equal(0.9, events.Single(e => e.Note == 48 && !e.On).Time);
        Assert.Equal(2.5, events.Single(e => e.Note == 64 && !e.On).Time);
        Assert.Empty(lit);
    }
}
