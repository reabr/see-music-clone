using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Scoring;

namespace SeeMusicClone.Core.Tests.Scoring;

public class PlaybackScoreTrackerTests
{
    private static PianoNote Note(int number, double start, double duration = 0.5) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration
    };

    [Fact]
    public void MatchNote_MatchesTheNoteSoundingAtTheHitTime()
    {
        var tracker = new PlaybackScoreTracker();
        var target = Note(60, 1.0);
        tracker.Reset(new[] { target });

        var match = tracker.MatchNote(60, 1.05, toleranceSeconds: 0.1);

        Assert.NotNull(match);
        Assert.Same(target, match.Value.Note);
        Assert.Equal(0.05, match.Value.DeltaSeconds, 6);
        Assert.Equal(1, tracker.HitCount);
        Assert.Equal(NoteJudgement.Hit, tracker.Judgements[target]);
    }

    [Fact]
    public void MatchNote_ReturnsNullWhenNoNoteHasThatPitch()
    {
        var tracker = new PlaybackScoreTracker();
        tracker.Reset(new[] { Note(60, 1.0) });

        Assert.Null(tracker.MatchNote(62, 1.0, toleranceSeconds: 0.1));
        Assert.Equal(0, tracker.HitCount);
    }

    [Fact]
    public void MatchNote_ReturnsNullOutsideTheTimingTolerance()
    {
        var tracker = new PlaybackScoreTracker();
        tracker.Reset(new[] { Note(60, 1.0) });

        Assert.Null(tracker.MatchNote(60, 1.2, toleranceSeconds: 0.1));
        Assert.Equal(0, tracker.HitCount);
        Assert.Equal(1, tracker.PendingCount);
    }

    [Fact]
    public void MatchNote_AcceptsAnEarlyHitWithinTolerance()
    {
        var tracker = new PlaybackScoreTracker();
        tracker.Reset(new[] { Note(60, 1.0) });

        var match = tracker.MatchNote(60, 0.95, toleranceSeconds: 0.1);

        Assert.NotNull(match);
        Assert.Equal(-0.05, match.Value.DeltaSeconds, 6);
    }

    [Fact]
    public void MatchNote_PicksTheClosestPendingNoteWhenThePitchRepeats()
    {
        var tracker = new PlaybackScoreTracker();
        var first = Note(60, 1.0);
        var second = Note(60, 1.5);
        tracker.Reset(new[] { first, second });

        var match = tracker.MatchNote(60, 1.45, toleranceSeconds: 0.1);

        Assert.NotNull(match);
        Assert.Same(second, match.Value.Note);
        Assert.Equal(NoteJudgement.Pending, tracker.Judgements[first]);
    }

    [Fact]
    public void MatchNote_MovesOnToTheNextNoteOnceOneIsHit()
    {
        var tracker = new PlaybackScoreTracker();
        var first = Note(60, 1.0);
        var second = Note(60, 1.05);
        tracker.Reset(new[] { first, second });

        var hit1 = tracker.MatchNote(60, 1.0, toleranceSeconds: 0.1);
        var hit2 = tracker.MatchNote(60, 1.0, toleranceSeconds: 0.1);

        Assert.Same(first, hit1?.Note);
        Assert.Same(second, hit2?.Note);
        Assert.Equal(2, tracker.HitCount);
    }

    [Fact]
    public void MatchNote_MatchesEachNoteOfAChordSeparately()
    {
        var tracker = new PlaybackScoreTracker();
        var c = Note(60, 2.0);
        var e = Note(64, 2.0);
        var g = Note(67, 2.0);
        tracker.Reset(new[] { c, e, g });

        Assert.Same(c, tracker.MatchNote(60, 2.0, 0.1)?.Note);
        Assert.Same(e, tracker.MatchNote(64, 2.0, 0.1)?.Note);
        Assert.Same(g, tracker.MatchNote(67, 2.0, 0.1)?.Note);

        Assert.Equal(3, tracker.HitCount);
        Assert.Equal(0, tracker.PendingCount);
    }

    [Fact]
    public void MatchNote_DoesNotCountAMissedNote()
    {
        var tracker = new PlaybackScoreTracker();
        var note = Note(60, 1.0, duration: 0.5);
        tracker.Reset(new[] { note });
        tracker.AdvanceTime(2.0, graceSeconds: 0.1);

        Assert.Null(tracker.MatchNote(60, 1.0, toleranceSeconds: 0.1));
        Assert.Equal(1, tracker.MissedCount);
        Assert.Equal(0, tracker.HitCount);
    }

    [Fact]
    public void ResetRange_PutsOnlyTheLoopNotesBackToPending()
    {
        var tracker = new PlaybackScoreTracker();
        var before = Note(60, 0.5);
        var inside = Note(62, 1.0);
        var insideMissed = Note(64, 1.5);
        var after = Note(65, 3.0);
        tracker.Reset(new[] { before, inside, insideMissed, after });

        tracker.MatchNote(60, 0.5, 0.1);
        tracker.MatchNote(62, 1.0, 0.1);
        tracker.AdvanceTime(2.0, graceSeconds: 0.1); // 64 missed, 65 still pending (starts at 3.0)

        tracker.ResetRange(0.9, 2.5);

        Assert.Equal(NoteJudgement.Hit, tracker.Judgements[before]);
        Assert.Equal(NoteJudgement.Pending, tracker.Judgements[inside]);
        Assert.Equal(NoteJudgement.Pending, tracker.Judgements[insideMissed]);
        Assert.Equal(NoteJudgement.Pending, tracker.Judgements[after]);
        Assert.Equal(1, tracker.HitCount);
        Assert.Equal(0, tracker.MissedCount);

        // The looped notes can be hit and missed again.
        Assert.Same(inside, tracker.MatchNote(62, 1.0, 0.1)?.Note);
        Assert.Equal(2, tracker.HitCount);
    }

    [Fact]
    public void AdvanceTime_MarksAPendingNoteMissedAfterItsGracePeriod()
    {
        var tracker = new PlaybackScoreTracker();
        var note = Note(60, 1.0, duration: 0.5);
        tracker.Reset(new[] { note });

        tracker.AdvanceTime(1.55, graceSeconds: 0.1);
        Assert.Equal(0, tracker.MissedCount);

        tracker.AdvanceTime(1.65, graceSeconds: 0.1);
        Assert.Equal(1, tracker.MissedCount);
        Assert.Equal(NoteJudgement.Missed, tracker.Judgements[note]);
    }
}
