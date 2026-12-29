using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Scoring;

/// <summary>
/// Tracks, per note, whether a live player hit it (a played note matched it within
/// tolerance) or missed it (its window passed with no match ever registered).
/// </summary>
public sealed class PlaybackScoreTracker
{
    private readonly Dictionary<PianoNote, NoteJudgement> _judgements = new();

    public IReadOnlyDictionary<PianoNote, NoteJudgement> Judgements => _judgements;

    public int TotalCount => _judgements.Count;
    public int HitCount { get; private set; }
    public int MissedCount { get; private set; }
    public int PendingCount => TotalCount - HitCount - MissedCount;

    public void Reset(IReadOnlyList<PianoNote> notes)
    {
        _judgements.Clear();
        HitCount = 0;
        MissedCount = 0;
        foreach (var note in notes)
            _judgements[note] = NoteJudgement.Pending;
    }

    public void RegisterHit(PianoNote note)
    {
        if (_judgements.TryGetValue(note, out var current) && current == NoteJudgement.Pending)
        {
            _judgements[note] = NoteJudgement.Hit;
            HitCount++;
        }
    }

    /// <summary>
    /// Finds the closest not-yet-hit score note with this pitch sounding around
    /// <paramref name="hitTimeSeconds"/> and marks it hit. Returns null when the score has no
    /// such pending note within tolerance. Used by both the microphone and the MIDI keyboard,
    /// so a chord played on a keyboard is matched one note at a time.
    /// </summary>
    public NoteMatch? MatchNote(int noteNumber, double hitTimeSeconds, double toleranceSeconds)
    {
        NoteMatch? best = null;
        foreach (var (note, judgement) in _judgements)
        {
            if (judgement != NoteJudgement.Pending || note.NoteNumber != noteNumber)
                continue;

            var deltaSeconds = hitTimeSeconds - note.StartTimeSeconds;
            if (Math.Abs(deltaSeconds) > toleranceSeconds)
                continue;

            if (best == null || Math.Abs(deltaSeconds) < Math.Abs(best.Value.DeltaSeconds))
                best = new NoteMatch(note, deltaSeconds);
        }

        if (best != null)
            RegisterHit(best.Value.Note);

        return best;
    }

    /// <summary>
    /// Puts the notes starting inside [<paramref name="startSeconds"/>, <paramref name="endSeconds"/>)
    /// back to pending so a repeated practice loop can be played and scored again.
    /// </summary>
    public void ResetRange(double startSeconds, double endSeconds)
    {
        foreach (var note in _judgements.Keys.ToList())
        {
            if (note.StartTimeSeconds < startSeconds || note.StartTimeSeconds >= endSeconds)
                continue;

            switch (_judgements[note])
            {
                case NoteJudgement.Hit:
                    HitCount--;
                    break;
                case NoteJudgement.Missed:
                    MissedCount--;
                    break;
                default:
                    continue;
            }

            _judgements[note] = NoteJudgement.Pending;
        }
    }

    public void AdvanceTime(double currentTimeSeconds, double graceSeconds)
    {
        foreach (var note in _judgements.Keys)
        {
            if (_judgements[note] != NoteJudgement.Pending)
                continue;

            if (currentTimeSeconds - note.EndTimeSeconds >= graceSeconds)
            {
                _judgements[note] = NoteJudgement.Missed;
                MissedCount++;
            }
        }
    }
}

/// <summary>A score note matched by a live note, and how late (positive) or early (negative) it was.</summary>
public readonly record struct NoteMatch(PianoNote Note, double DeltaSeconds);
