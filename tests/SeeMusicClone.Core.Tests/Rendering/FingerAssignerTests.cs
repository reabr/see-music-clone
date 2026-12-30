using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public class FingerAssignerTests
{
    private static PianoNote Note(int noteNumber, double start, Hand hand = Hand.Unknown, double duration = 0.5) => new()
    {
        NoteNumber = noteNumber,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Hand = hand
    };

    private static int[] Fingers(IReadOnlyDictionary<PianoNote, int> map, params PianoNote[] notes) =>
        notes.Select(n => map[n]).ToArray();

    [Fact]
    public void Assign_EmptyNotes_ReturnsEmpty()
    {
        Assert.Empty(FingerAssigner.Assign(Array.Empty<PianoNote>()));
    }

    [Fact]
    public void Assign_EveryNoteGetsAFingerFromOneToFive()
    {
        var notes = new[]
        {
            Note(48, 0.0, Hand.Left), Note(60, 0.0, Hand.Right), Note(64, 0.0, Hand.Right),
            Note(67, 0.0, Hand.Right), Note(52, 0.5, Hand.Left), Note(55, 0.5, Hand.Left),
            Note(72, 1.0, Hand.Right), Note(36, 1.0, Hand.Left)
        };

        var fingers = FingerAssigner.Assign(notes);

        Assert.Equal(notes.Length, fingers.Count);
        Assert.All(fingers.Values, f => Assert.InRange(f, 1, 5));
    }

    [Fact]
    public void RightHandTriad_UsesThumbMiddlePinky()
    {
        var c = Note(60, 0.0, Hand.Right);
        var e = Note(64, 0.0, Hand.Right);
        var g = Note(67, 0.0, Hand.Right);

        Assert.Equal(new[] { 1, 3, 5 }, Fingers(FingerAssigner.Assign(new[] { c, e, g }), c, e, g));
    }

    [Fact]
    public void LeftHandTriad_ThumbIsOnTheHighestNote()
    {
        var c = Note(48, 0.0, Hand.Left);
        var e = Note(52, 0.0, Hand.Left);
        var g = Note(55, 0.0, Hand.Left);

        Assert.Equal(new[] { 5, 3, 1 }, Fingers(FingerAssigner.Assign(new[] { c, e, g }), c, e, g));
    }

    [Fact]
    public void Octaves_UseThumbAndLittleFinger()
    {
        var rightLow = Note(60, 0.0, Hand.Right);
        var rightHigh = Note(72, 0.0, Hand.Right);
        var leftLow = Note(48, 0.0, Hand.Left);
        var leftHigh = Note(60, 0.0, Hand.Left);

        var fingers = FingerAssigner.Assign(new[] { rightLow, rightHigh, leftLow, leftHigh });

        Assert.Equal(1, fingers[rightLow]);
        Assert.Equal(5, fingers[rightHigh]);
        Assert.Equal(5, fingers[leftLow]);
        Assert.Equal(1, fingers[leftHigh]);
    }

    [Fact]
    public void WideRightHandChord_SpreadsFromThumbToLittleFinger()
    {
        var c3 = Note(48, 0.0, Hand.Right);
        var g3 = Note(55, 0.0, Hand.Right);
        var c4 = Note(60, 0.0, Hand.Right);

        Assert.Equal(new[] { 1, 3, 5 }, Fingers(FingerAssigner.Assign(new[] { c3, g3, c4 }), c3, g3, c4));
    }

    [Fact]
    public void RightHandAscendingScale_FollowsTheHandThenTucksTheThumbUnder()
    {
        int[] pitches = { 60, 62, 64, 65, 67, 69, 71, 72 };
        var notes = pitches.Select((p, i) => Note(p, i * 0.25, Hand.Right)).ToArray();

        var fingers = FingerAssigner.Assign(notes);

        Assert.Equal(new[] { 1, 2, 3, 4, 5, 1, 2, 3 }, Fingers(fingers, notes));
    }

    [Fact]
    public void RightHandDescendingScale_CrossesUnderAfterTheThumb()
    {
        int[] pitches = { 72, 71, 69, 67, 65, 64, 62, 60 };
        var notes = pitches.Select((p, i) => Note(p, i * 0.25, Hand.Right)).ToArray();

        var fingers = FingerAssigner.Assign(notes);

        Assert.Equal(new[] { 5, 4, 3, 2, 1, 3, 2, 1 }, Fingers(fingers, notes));
    }

    [Fact]
    public void LeftHandAscendingScale_CrossesOverAfterTheThumb()
    {
        int[] pitches = { 48, 50, 52, 53, 55, 57, 59, 60 };
        var notes = pitches.Select((p, i) => Note(p, i * 0.25, Hand.Left)).ToArray();

        var fingers = FingerAssigner.Assign(notes);

        Assert.Equal(new[] { 5, 4, 3, 2, 1, 3, 2, 1 }, Fingers(fingers, notes));
    }

    [Fact]
    public void LeftHandDescendingScale_StartsOnTheThumbAndCrossesNearTheBottom()
    {
        int[] pitches = { 60, 59, 57, 55, 53, 52, 50, 48 };
        var notes = pitches.Select((p, i) => Note(p, i * 0.25, Hand.Left)).ToArray();

        var fingers = FingerAssigner.Assign(notes);

        Assert.Equal(new[] { 1, 2, 3, 4, 5, 3, 4, 5 }, Fingers(fingers, notes));
    }

    [Fact]
    public void NotesStruckTogetherWithinTheChordWindow_AreFingeredAsAChord()
    {
        // E4 first, C4 a few milliseconds later: struck as a chord, so C is the thumb and E the middle finger.
        var e = Note(64, 0.0, Hand.Right);
        var c = Note(60, 0.03, Hand.Right);

        Assert.Equal(new[] { 1, 3 }, Fingers(FingerAssigner.Assign(new[] { e, c }), c, e));
    }

    [Fact]
    public void RepeatedNotes_KeepTheSameFinger()
    {
        var notes = new[] { Note(60, 0.0, Hand.Right), Note(60, 0.5, Hand.Right), Note(60, 1.0, Hand.Right) };

        Assert.Equal(new[] { 1, 1, 1 }, Fingers(FingerAssigner.Assign(notes), notes));
    }

    [Fact]
    public void BlackKeys_BetweenWhiteKeys_UseTheFingerBetween()
    {
        var c = Note(60, 0.0, Hand.Right);
        var cSharp = Note(61, 0.25, Hand.Right);
        var d = Note(62, 0.5, Hand.Right);

        Assert.Equal(new[] { 1, 2, 2 }, Fingers(FingerAssigner.Assign(new[] { c, cSharp, d }), c, cSharp, d));
    }

    [Fact]
    public void BlackKeyDyad_DoesNotShareAFinger()
    {
        var c = Note(60, 0.0, Hand.Right);
        var cSharp = Note(61, 0.0, Hand.Right);

        Assert.Equal(new[] { 1, 2 }, Fingers(FingerAssigner.Assign(new[] { c, cSharp }), c, cSharp));
    }

    [Fact]
    public void UnknownHands_FallBackToTheMiddleCSplit()
    {
        var low = Note(48, 0.0);   // C3: left hand
        var high = Note(72, 0.0);  // C5: right hand

        var fingers = FingerAssigner.Assign(new[] { low, high });

        Assert.Equal(5, fingers[low]);
        Assert.Equal(1, fingers[high]);
    }

    [Fact]
    public void HandPosition_CarriesFromMelodyIntoTheFollowingChord()
    {
        var c = Note(60, 0.0, Hand.Right);
        var d = Note(62, 0.25, Hand.Right);
        var e = Note(64, 0.5, Hand.Right);
        var chordE = Note(64, 1.0, Hand.Right);
        var chordG = Note(67, 1.0, Hand.Right);

        var fingers = FingerAssigner.Assign(new[] { c, d, e, chordE, chordG });

        Assert.Equal(new[] { 1, 2, 3, 3, 5 }, Fingers(fingers, c, d, e, chordE, chordG));
    }

    [Fact]
    public void HandsAreAssignedIndependently()
    {
        var leftChordC = Note(48, 0.0, Hand.Left);
        var leftChordG = Note(55, 0.0, Hand.Left);
        var right1 = Note(64, 0.0, Hand.Right);
        var right2 = Note(67, 0.0, Hand.Right);

        var fingers = FingerAssigner.Assign(new[] { leftChordC, leftChordG, right1, right2 });

        // Left hand: C3 and G3 are a fifth apart -> pinky and thumb. Right hand: E4 and G4 -> thumb and middle finger,
        // or middle and little finger, either way distinct and increasing with pitch.
        Assert.Equal(5, fingers[leftChordC]);
        Assert.Equal(1, fingers[leftChordG]);
        Assert.True(fingers[right1] < fingers[right2]);
    }
}