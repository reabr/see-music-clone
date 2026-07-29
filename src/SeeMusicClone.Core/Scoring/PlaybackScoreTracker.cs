using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Scoring;

/// <summary>
/// Tracks, per note, whether a live player hit it (a detected pitch onset matched it
/// within tolerance) or missed it (its window passed with no match ever registered).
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
