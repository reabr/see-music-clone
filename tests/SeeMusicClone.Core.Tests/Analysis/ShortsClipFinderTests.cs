using SeeMusicClone.Core.Analysis;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Tests.Analysis;

public sealed class ShortsClipFinderTests
{
    private static PianoNote Note(double start, double duration = 0.5, int pitch = 60) => new()
    {
        NoteNumber = pitch,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = 80
    };

    private static MidiSong Song(double duration, params PianoNote[] notes) => new()
    {
        FilePath = "song.mid",
        Notes = notes,
        DurationSeconds = duration
    };

    [Fact]
    public void Find_ShortSong_ReturnsWholeSong()
    {
        var song = Song(20, Note(1), Note(10));

        var clip = ShortsClipFinder.Find(song, targetSeconds: 60);

        Assert.Equal(0, clip.StartSeconds);
        Assert.Equal(20, clip.DurationSeconds);
    }

    [Fact]
    public void Find_PrefersDenseMiddleSection()
    {
        var notes = new List<PianoNote>();
        for (double t = 0; t < 15; t += 3)
            notes.Add(Note(t, 0.3));
        for (double t = 30; t < 38; t += 0.25)
        {
            notes.Add(Note(t, 0.4, 60));
            notes.Add(Note(t, 0.4, 48));
            notes.Add(Note(t, 0.4, 64));
        }
        for (double t = 50; t < 70; t += 3)
            notes.Add(Note(t, 0.3));

        var clip = ShortsClipFinder.Find(Song(70, notes.ToArray()), targetSeconds: 10);

        Assert.InRange(clip.StartSeconds, 27, 31);
        Assert.Equal(10, clip.DurationSeconds, 3);
        Assert.True(clip.StartSeconds <= 30 && clip.EndSeconds >= 38);
    }

    [Fact]
    public void Find_PrefersBothHandsOverOneHand()
    {
        var notes = new List<PianoNote>();
        for (double t = 20; t < 28; t += 0.25)
            notes.Add(Note(t, 0.4, 64)); // right hand only
        for (double t = 45; t < 53; t += 0.25)
        {
            notes.Add(Note(t, 0.4, 48)); // left hand
            notes.Add(Note(t, 0.4, 64)); // right hand
        }

        var clip = ShortsClipFinder.Find(Song(70, notes.ToArray()), targetSeconds: 10);

        Assert.InRange(clip.StartSeconds, 42, 46);
    }

    [Fact]
    public void Find_SectionNearTheEnd_StaysInsideTheSong()
    {
        var notes = new List<PianoNote>();
        for (double t = 55; t < 65; t += 0.25)
            notes.Add(Note(t, 0.4));

        var clip = ShortsClipFinder.Find(Song(65, notes.ToArray()), targetSeconds: 10);

        Assert.True(clip.StartSeconds >= 0);
        Assert.True(clip.StartSeconds + clip.DurationSeconds <= 65 + 1e-6);
        Assert.InRange(clip.StartSeconds, 52, 55);
    }

    [Fact]
    public void Find_IsDeterministic()
    {
        var notes = new[]
        {
            Note(5, 0.5), Note(5.5, 0.5), Note(20, 0.5), Note(20.5, 0.5), Note(40, 0.5)
        };
        var song = Song(50, notes);

        var first = ShortsClipFinder.Find(song, 10);
        var second = ShortsClipFinder.Find(song, 10);

        Assert.Equal(first, second);
    }
}
