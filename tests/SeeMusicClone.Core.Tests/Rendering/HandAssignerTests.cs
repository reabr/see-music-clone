using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class HandAssignerTests
{
    private static PianoNote N(int note, double start, double duration = 0.3, Hand hand = Hand.Unknown) => new()
    {
        NoteNumber = note,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 80,
        Hand = hand
    };

    [Fact]
    public void Assign_LeftHandChordsAboveMiddleC_StayLeft()
    {
        // Ballad pattern: bass G#3, then chords B3+D#4 / A#3+C#4 (above middle C), melody up at C#5-G#5.
        var notes = new List<PianoNote>();
        for (int bar = 0; bar < 4; bar++)
        {
            double t = bar * 2.0;
            notes.Add(N(56, t));
            notes.Add(N(80, t, 1.0));          // melody G#5 with the bass
            notes.Add(N(59, t + 0.33));
            notes.Add(N(63, t + 0.33));
            notes.Add(N(58, t + 0.66));
            notes.Add(N(61, t + 0.66));
            notes.Add(N(73, t + 1.0, 0.5));    // melody C#5
        }

        var assigned = HandAssigner.Assign(notes);

        Assert.All(assigned.Where(n => n.NoteNumber <= 63), n => Assert.Equal(Hand.Left, n.Hand));
        Assert.All(assigned.Where(n => n.NoteNumber >= 73), n => Assert.Equal(Hand.Right, n.Hand));
    }

    [Fact]
    public void Assign_MelodyDippingBelowMiddleC_StaysRight()
    {
        // Low bass octaves in the left hand while the melody walks down to A3.
        var notes = new List<PianoNote>();
        int[] melody = { 67, 65, 64, 62, 60, 59, 57 };
        for (int i = 0; i < melody.Length; i++)
        {
            notes.Add(N(36, i * 0.5));
            notes.Add(N(43, i * 0.5));
            notes.Add(N(melody[i], i * 0.5));
        }

        var assigned = HandAssigner.Assign(notes);

        Assert.All(assigned.Where(n => n.NoteNumber >= 57), n => Assert.Equal(Hand.Right, n.Hand));
        Assert.All(assigned.Where(n => n.NoteNumber <= 43), n => Assert.Equal(Hand.Left, n.Hand));
    }

    [Fact]
    public void Assign_WideChord_IsSplitBetweenHands()
    {
        var chord = new[] { N(36, 0), N(43, 0), N(48, 0), N(64, 0), N(67, 0), N(72, 0) };

        var assigned = HandAssigner.Assign(chord);

        Assert.Equal(new[] { Hand.Left, Hand.Left, Hand.Left, Hand.Right, Hand.Right, Hand.Right },
            assigned.OrderBy(n => n.NoteNumber).Select(n => n.Hand));
    }

    [Fact]
    public void Assign_KeepsKnownHands()
    {
        // A low note explicitly marked right hand (e.g. from the score) must not be changed.
        var notes = new[] { N(40, 0, hand: Hand.Right), N(70, 0), N(30, 0.5) };

        var assigned = HandAssigner.Assign(notes);

        Assert.Equal(Hand.Right, assigned[0].Hand);
        Assert.All(assigned, n => Assert.NotEqual(Hand.Unknown, n.Hand));
    }

    [Fact]
    public void IsRightHand_UnknownHand_FallsBackToMiddleCSplit()
    {
        Assert.True(N(60, 0).IsRightHand);
        Assert.False(N(59, 0).IsRightHand);
        Assert.False(N(80, 0, hand: Hand.Left).IsRightHand);
    }

    [Fact]
    public void MidiWriter_RoundTripsHandsAsTwoTracks()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hands-{Guid.NewGuid():N}.mid");
        try
        {
            var notes = new[] { N(62, 0, hand: Hand.Left), N(64, 0, hand: Hand.Right), N(50, 0.5, hand: Hand.Left), N(76, 0.5, hand: Hand.Right) };
            MidiWriter.Write(notes, path);

            var loaded = MidiLoader.Load(path).Notes;

            Assert.Equal(Hand.Left, loaded.Single(n => n.NoteNumber == 62).Hand);
            Assert.Equal(Hand.Right, loaded.Single(n => n.NoteNumber == 64).Hand);
            Assert.Equal(Hand.Left, loaded.Single(n => n.NoteNumber == 50).Hand);
            Assert.Equal(Hand.Right, loaded.Single(n => n.NoteNumber == 76).Hand);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
