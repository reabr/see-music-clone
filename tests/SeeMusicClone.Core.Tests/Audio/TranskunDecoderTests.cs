using SeeMusicClone.Core.Audio.Transcription;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class TranskunDecoderTests
{
    private static float[] Score(int t, params (int Begin, int End, float Value)[] entries)
    {
        var score = new float[t * t];
        Array.Fill(score, -10f);
        for (int i = 0; i < t; i++) score[i * t + i] = -1f; // no single-frame notes by default
        foreach (var (b, e, v) in entries) score[e * t + b] = v;
        return score;
    }

    [Fact]
    public void DecodeTrack_PicksTheBestNonOverlappingIntervals()
    {
        // (1,4) and (4,7) together (5 + 5) beat the long (1,7) (8).
        var score = Score(10, (1, 4, 5f), (4, 7, 5f), (1, 7, 8f));

        var result = TranskunDecoder.DecodeTrack(score, 10, forcedStart: 0);

        Assert.Equal(new[] { (1, 4), (4, 7) }, result);
    }

    [Fact]
    public void DecodeTrack_NothingPositive_ReturnsEmpty()
    {
        Assert.Empty(TranskunDecoder.DecodeTrack(Score(8), 8, 0));
    }

    [Fact]
    public void DecodeTrack_ForcedStartSkipsEarlierIntervals()
    {
        var score = Score(10, (1, 3, 5f), (5, 8, 5f));

        Assert.Equal(new[] { (5, 8) }, TranskunDecoder.DecodeTrack(score, 10, forcedStart: 4));
    }

    [Fact]
    public void DecodeTrack_PositiveDiagonalAddsSingleFrameNote()
    {
        var score = Score(6);
        score[2 * 6 + 2] = 3f;

        Assert.Equal(new[] { (2, 2) }, TranskunDecoder.DecodeTrack(score, 6, 0));
    }

    // Expected values from torch.distributions.ContinuousBernoulli(logits=...).mean (torch 2.15).
    [Theory]
    [InlineData(0f, 0.5)]
    [InlineData(0.001f, 0.500083327293396)]  // unstable region: Taylor expansion
    [InlineData(0.3f, 0.5249624252319336)]
    [InlineData(20f, 0.9372742176055908)]    // probability clamped to 1 - float epsilon
    [InlineData(-20f, 0.06272575259208679)]
    public void ContinuousBernoulliMean_MatchesTorch(float logit, double expected)
    {
        Assert.Equal(expected, TranskunDecoder.ContinuousBernoulliMean(logit), 5);
    }

    [Fact]
    public void TimingShift_StaysWithinHalfAFrame()
    {
        Assert.Equal(0.44169, TranskunDecoder.TimingShift(50f), 4);
        Assert.Equal(-0.44169, TranskunDecoder.TimingShift(-50f), 4);
        Assert.Equal(0, TranskunDecoder.TimingShift(0f), 6);
    }

    [Fact]
    public void MergeSegment_ContinuesNoteCutAtSegmentEdge()
    {
        var byPitch = new Dictionary<int, List<TranskunEvent>>();
        var order = new List<int>();
        TranskunDecoder.MergeSegment(byPitch, order, new[]
        {
            new TranskunEvent { Pitch = 60, Start = 1, End = 8, HasOnset = true, HasOffset = false }
        });
        TranskunDecoder.MergeSegment(byPitch, order, new[]
        {
            new TranskunEvent { Pitch = 60, Start = 0.5, End = 9.5, HasOnset = false, HasOffset = true }
        });

        var notes = TranskunDecoder.Finish(byPitch, order);

        var note = Assert.Single(notes);
        Assert.Equal(1, note.Start);
        Assert.Equal(9.5, note.End);
    }

    [Fact]
    public void ResolveOverlapping_EndsSamePitchNoteWhereTheNextStarts()
    {
        var notes = TranskunDecoder.ResolveOverlapping(new List<TranskunEvent>
        {
            new() { Pitch = 60, Start = 0, End = 2, HasOnset = true, HasOffset = true },
            new() { Pitch = 60, Start = 1, End = 3, HasOnset = true, HasOffset = true },
            new() { Pitch = 64, Start = 0.5, End = 2.5, HasOnset = true, HasOffset = true }
        });

        Assert.Equal(3, notes.Count);
        Assert.Equal(1, notes[0].End);
    }
}
