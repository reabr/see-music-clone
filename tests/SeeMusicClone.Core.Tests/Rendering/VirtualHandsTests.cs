using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class VirtualHandsTests
{
    private static PianoNote Note(int noteNumber, double start, double duration = 0.5, Hand hand = Hand.Right) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Hand = hand
    };

    private static Dictionary<PianoNote, int> Fingers(params (PianoNote Note, int Finger)[] pairs) =>
        pairs.ToDictionary(p => p.Note, p => p.Finger);

    [Fact]
    public void FingersAt_NoNotes_IsEmpty()
    {
        Assert.Empty(VirtualHands.FingersAt(Array.Empty<PianoNote>(), 0.0, new Dictionary<PianoNote, int>()));
    }

    [Fact]
    public void FingersAt_FarFromItsFirstNote_IsNotShownYet()
    {
        var note = Note(60, start: 5.0);
        var fingers = FingersAt(new[] { note }, Fingers(note, 1), time: 5.0 - VirtualHands.LookAheadSeconds - 0.1);

        Assert.Empty(fingers);
    }

    [Fact]
    public void FingersAt_FirstNote_AppearsAheadOfTimeAndFadesIn()
    {
        var note = Note(60, start: 3.0);
        double appearAt = 3.0 - VirtualHands.LookAheadSeconds;
        var fingers = Fingers(note, 2);

        Assert.Empty(VirtualHands.FingersAt(new[] { note }, appearAt - 0.01, fingers));

        var justAppeared = Assert.Single(VirtualHands.FingersAt(new[] { note }, appearAt, fingers));
        Assert.Equal(0.0, justAppeared.Alpha, 9);
        Assert.Equal(60, justAppeared.FromNote);
        Assert.Equal(60, justAppeared.ToNote);
        Assert.Equal(0.0, justAppeared.Press);

        var halfFadedIn = Assert.Single(VirtualHands.FingersAt(new[] { note }, appearAt + VirtualHands.FadeInSeconds / 2, fingers));
        Assert.Equal(0.5, halfFadedIn.Alpha, 9);

        var waiting = Assert.Single(VirtualHands.FingersAt(new[] { note }, 2.9, fingers));
        Assert.Equal(1.0, waiting.Alpha, 9);
        Assert.Equal(0.0, waiting.Press);
        Assert.Equal(60, waiting.FromNote);
    }

    [Fact]
    public void FingersAt_WhileTheNoteSounds_TheFingerPressesItsKey()
    {
        var note = Note(64, start: 1.0, duration: 0.5);
        var fingers = Fingers(note, 3);

        foreach (double t in new[] { 1.0, 1.2, 1.499 })
        {
            var finger = Assert.Single(VirtualHands.FingersAt(new[] { note }, t, fingers));
            Assert.Equal(1.0, finger.Press);
            Assert.Equal(64, finger.FromNote);
            Assert.Equal(64, finger.ToNote);
            Assert.Equal(0.0, finger.Progress);
            Assert.Equal(1.0, finger.Alpha);
            Assert.Equal(3, finger.Finger);
            Assert.True(finger.IsRightHand);
        }
    }

    [Fact]
    public void FingersAt_AfterTheLastNote_HoldsThenFadesOutAndGoes()
    {
        var note = Note(60, start: 1.0, duration: 0.5);
        var fingers = Fingers(note, 1);
        double end = 1.5;

        var holding = Assert.Single(VirtualHands.FingersAt(new[] { note }, end + 0.01, fingers));
        Assert.Equal(0.0, holding.Press);
        Assert.Equal(60, holding.FromNote);
        Assert.Equal(60, holding.ToNote);
        Assert.True(holding.Alpha is > 0.9 and < 1.0);

        var fading = Assert.Single(VirtualHands.FingersAt(new[] { note }, end + VirtualHands.HoldSeconds / 2, fingers));
        Assert.Equal(0.5, fading.Alpha, 9);

        Assert.Empty(VirtualHands.FingersAt(new[] { note }, end + VirtualHands.HoldSeconds, fingers));
        Assert.Empty(VirtualHands.FingersAt(new[] { note }, end + 10, fingers));
    }

    [Fact]
    public void FingersAt_BetweenTwoNotes_RestsThenSlidesToTheNextKey()
    {
        var first = Note(60, start: 0.0, duration: 0.5);
        var second = Note(62, start: 2.0, duration: 0.5);
        var fingers = Fingers((first, 1), (second, 1));
        var notes = new[] { first, second };
        double travelStart = 2.0 - VirtualHands.TravelSeconds;

        var resting = Assert.Single(VirtualHands.FingersAt(notes, 1.0, fingers));
        Assert.Equal(60, resting.FromNote);
        Assert.Equal(62, resting.ToNote);
        Assert.Equal(0.0, resting.Progress);
        Assert.Equal(0.0, resting.Press);

        var travelStarts = Assert.Single(VirtualHands.FingersAt(notes, travelStart, fingers));
        Assert.Equal(0.0, travelStarts.Progress, 9);

        var halfway = Assert.Single(VirtualHands.FingersAt(notes, travelStart + VirtualHands.TravelSeconds / 2, fingers));
        Assert.Equal(0.5, halfway.Progress, 9); // smoothstep(0.5) = 0.5
        Assert.Equal(60, halfway.FromNote);
        Assert.Equal(62, halfway.ToNote);

        var almostThere = Assert.Single(VirtualHands.FingersAt(notes, travelStart + VirtualHands.TravelSeconds * 0.9, fingers));
        Assert.True(almostThere.Progress > 0.9 && almostThere.Progress < 1.0);

        var arriving = Assert.Single(VirtualHands.FingersAt(notes, 1.999, fingers));
        Assert.True(arriving.Progress > 0.99);

        var pressed = Assert.Single(VirtualHands.FingersAt(notes, 2.0, fingers));
        Assert.Equal(1.0, pressed.Press);
        Assert.Equal(62, pressed.FromNote);
        Assert.Equal(62, pressed.ToNote);
    }

    [Fact]
    public void FingersAt_LongGap_RestsOnTheLastKeyUntilTheTravelWindowOpens()
    {
        var first = Note(60, start: 0.0, duration: 0.5);
        var second = Note(72, start: 5.0, duration: 0.5);
        var fingers = Fingers((first, 2), (second, 2));

        var finger = Assert.Single(VirtualHands.FingersAt(new[] { first, second }, 2.0, fingers));

        Assert.Equal(60, finger.FromNote);
        Assert.Equal(72, finger.ToNote);
        Assert.Equal(0.0, finger.Progress);
        Assert.Equal(1.0, finger.Alpha);
    }

    [Fact]
    public void FingersAt_ChordInTheRightHand_GivesEachNoteItsOwnPressedFinger()
    {
        var c = Note(60, 0.0, 1.0);
        var e = Note(64, 0.0, 1.0);
        var g = Note(67, 0.0, 1.0);
        var notes = new[] { c, e, g };
        var fingerNumbers = FingerAssigner.Assign(notes);

        var fingers = VirtualHands.FingersAt(notes, 0.3, fingerNumbers);

        Assert.Equal(3, fingers.Count);
        Assert.All(fingers, f => Assert.True(f.IsRightHand));
        Assert.All(fingers, f => Assert.Equal(1.0, f.Press));
        Assert.Equal(new[] { 60, 64, 67 }, fingers.Select(f => f.FromNote).OrderBy(n => n));
        Assert.Equal(3, fingers.Select(f => f.Finger).Distinct().Count());
    }

    [Fact]
    public void FingersAt_BothHands_KeepTheirOwnHandAndFingers()
    {
        var right = Note(72, 0.0, 1.0, Hand.Right);
        var left = Note(48, 0.0, 1.0, Hand.Left);
        var notes = new[] { right, left };
        var fingerNumbers = Fingers((right, 5), (left, 1));

        var fingers = VirtualHands.FingersAt(notes, 0.5, fingerNumbers);

        Assert.Equal(2, fingers.Count);
        var rightFinger = Assert.Single(fingers, f => f.IsRightHand);
        var leftFinger = Assert.Single(fingers, f => !f.IsRightHand);
        Assert.Equal(72, rightFinger.FromNote);
        Assert.Equal(5, rightFinger.Finger);
        Assert.Equal(48, leftFinger.FromNote);
        Assert.Equal(1, leftFinger.Finger);
    }

    [Fact]
    public void FingersAt_UsesTheFingeringOfEachNote()
    {
        // The same two notes in the same order: swapping the fingering swaps the fingers' paths.
        var a = Note(60, 0.0, 0.5);
        var b = Note(64, 0.0, 0.5);

        var assigned = VirtualHands.FingersAt(new[] { a, b }, 0.1, Fingers((a, 1), (b, 3)));
        var swapped = VirtualHands.FingersAt(new[] { a, b }, 0.1, Fingers((a, 3), (b, 1)));

        Assert.Equal(1, assigned.Single(f => f.FromNote == 60).Finger);
        Assert.Equal(3, assigned.Single(f => f.FromNote == 64).Finger);
        Assert.Equal(3, swapped.Single(f => f.FromNote == 60).Finger);
        Assert.Equal(1, swapped.Single(f => f.FromNote == 64).Finger);
    }

    [Fact]
    public void FingersAt_IsDeterministic()
    {
        var notes = new[] { Note(60, 0.0), Note(64, 0.5), Note(67, 1.0), Note(48, 0.25, hand: Hand.Left) };
        var fingers = FingerAssigner.Assign(notes);

        var first = VirtualHands.FingersAt(notes, 0.9, fingers);
        var second = VirtualHands.FingersAt(notes, 0.9, fingers);

        Assert.Equal(first, second);
    }

    [Fact]
    public void FingersAt_NotesWithoutAFingering_AreSkipped()
    {
        var note = Note(60, 0.0);

        Assert.Empty(VirtualHands.FingersAt(new[] { note }, 0.1, new Dictionary<PianoNote, int>()));
    }

    [Fact]
    public void FingerLengths_ThumbAndLittleFingerAreShorterThanTheMiddleFinger()
    {
        Assert.True(VirtualHands.FingerLength(3) > VirtualHands.FingerLength(1));
        Assert.True(VirtualHands.FingerLength(3) > VirtualHands.FingerLength(5));
        Assert.True(VirtualHands.FingerLength(3) > VirtualHands.FingerLength(2));
    }

    private static IReadOnlyList<VirtualFinger> FingersAt(IReadOnlyList<PianoNote> notes, Dictionary<PianoNote, int> fingers, double time) =>
        VirtualHands.FingersAt(notes, time, fingers);

    private static Dictionary<PianoNote, int> Fingers(PianoNote note, int finger) => new() { [note] = finger };
}
