using SeeMusicClone.Core.Practice;

namespace SeeMusicClone.Core.Tests.Practice;

public sealed class PracticeProgressTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "see-music-practice-tests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, PracticeProgress.FileName);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup of a temp folder.
        }
    }

    private static PracticeAttempt Run(string key, int hits, int missed, DateTimeOffset? at = null, string name = "song.mid") => new()
    {
        SongKey = key,
        SongName = name,
        Hits = hits,
        Missed = missed,
        CompletedAt = at ?? new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void AccuracyPercent_IsHitsOfJudgedNotes()
    {
        Assert.Equal(75, Run("k", 3, 1).AccuracyPercent);
        Assert.Equal(100, Run("k", 5, 0).AccuracyPercent);
        Assert.Equal(0, Run("k", 0, 5).AccuracyPercent);
        Assert.Equal(0, Run("k", 0, 0).AccuracyPercent);
        Assert.Equal(4, Run("k", 3, 1).Total);
    }

    [Theory]
    [InlineData(@"C:\Songs\Chopin\Nocturne.MID", @"c:\songs\chopin\nocturne.mid")]
    [InlineData(@"C:\Songs\Bach.mid", @"c:\songs\bach.mid")]
    public void SongKeyFor_NormalFiles_IsTheFullPathInLowerCase(string path, string expected)
    {
        Assert.Equal(expected, PracticeProgress.SongKeyFor(path, tempFolder: @"C:\Temp"));
    }

    [Fact]
    public void SongKeyFor_SongsInTheTempFolder_UseTheNameOnly()
    {
        // Sheet-music imports land in a fresh random temp folder each time: the key must survive that.
        var first = PracticeProgress.SongKeyFor(@"C:\Temp\SeeMusicClone\abc123\My Piece.mid", tempFolder: @"C:\Temp");
        var second = PracticeProgress.SongKeyFor(@"C:\Temp\SeeMusicClone\zzz999\My Piece.mid", tempFolder: @"C:\Temp");

        Assert.Equal("name:my piece", first);
        Assert.Equal(first, second);
    }

    [Fact]
    public void SongKeyFor_EmptyPath_IsEmpty()
    {
        Assert.Equal(string.Empty, PracticeProgress.SongKeyFor(null));
        Assert.Equal(string.Empty, PracticeProgress.SongKeyFor("   "));
    }

    [Fact]
    public void Record_AppendsTheRun()
    {
        var history = PracticeProgress.Record(Array.Empty<PracticeAttempt>(), Run("a", 8, 2, at: new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)));
        history = PracticeProgress.Record(history, Run("a", 9, 1, at: new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero)));

        Assert.Equal(2, history.Count);
        Assert.Equal(new[] { 8, 9 }, history.Select(a => a.Hits));
    }

    [Fact]
    public void Record_IgnoresARunWithNoJudgedNotesOrNoSongKey()
    {
        var history = new[] { Run("a", 5, 1) };

        Assert.Single(PracticeProgress.Record(history, Run("a", 0, 0)));
        Assert.Single(PracticeProgress.Record(history, Run("", 3, 1)));
        Assert.Single(PracticeProgress.Record(history, Run("   ", 3, 1)));
    }

    [Fact]
    public void Record_KeepsOnlyTheNewestRunsPastTheLimit()
    {
        var history = Enumerable.Range(0, PracticeProgress.MaxAttemptsKept)
            .Select(i => Run("a", 1, 0, at: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(i)))
            .ToList();

        var updated = PracticeProgress.Record(history, Run("a", 2, 0, at: new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero)));

        Assert.Equal(PracticeProgress.MaxAttemptsKept, updated.Count);
        Assert.DoesNotContain(updated, a => a.CompletedAt == history[0].CompletedAt); // oldest dropped
        Assert.Equal(2, updated[^1].Hits);                                            // newest kept
    }

    [Fact]
    public void Record_StoresACopy_SoLaterEditsDoNotLeakIn()
    {
        var attempt = Run("a", 3, 1);
        var history = PracticeProgress.Record(Array.Empty<PracticeAttempt>(), attempt);

        attempt.Hits = 99;

        Assert.Equal(3, history[0].Hits);
    }

    [Fact]
    public void SummaryFor_NoRuns_IsNull()
    {
        Assert.Null(PracticeProgress.SummaryFor(Array.Empty<PracticeAttempt>(), "a"));
        Assert.Null(PracticeProgress.SummaryFor(new[] { Run("b", 5, 0) }, "a"));
        Assert.Null(PracticeProgress.SummaryFor(new[] { Run("a", 5, 0) }, null));
        Assert.Null(PracticeProgress.SummaryFor(new[] { Run("a", 5, 0) }, "  "));
    }

    [Fact]
    public void SummaryFor_ReportsAttemptsBestAndLatest()
    {
        var history = new[]
        {
            Run("a", 5, 5, at: new DateTimeOffset(2026, 12, 31, 9, 0, 0, TimeSpan.Zero)),   // 50%
            Run("a", 9, 1, at: new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)),  // 90% best
            Run("a", 7, 3, at: new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero)),  // 70% latest
            Run("b", 10, 0, at: new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero))  // other song
        };

        var summary = PracticeProgress.SummaryFor(history, "a");

        Assert.NotNull(summary);
        Assert.Equal(3, summary!.Attempts);
        Assert.Equal(90, summary.BestAccuracyPercent);
        Assert.Equal(9, summary.BestHits);
        Assert.Equal(10, summary.BestTotal);
        Assert.Equal(70, summary.LastAccuracyPercent);
        Assert.Equal(7, summary.LastHits);
        Assert.Equal(10, summary.LastTotal);
        Assert.Equal(new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero), summary.LastAttemptAt);
    }

    [Fact]
    public void SummaryFor_EqualAccuracy_PrefersTheLongerRun()
    {
        var history = new[]
        {
            Run("a", 5, 0, at: new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero)),   // 100% of 5
            Run("a", 10, 0, at: new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero))   // 100% of 10
        };

        var summary = PracticeProgress.SummaryFor(history, "a");

        Assert.Equal(100, summary!.BestAccuracyPercent);
        Assert.Equal(10, summary.BestTotal);
    }

    [Fact]
    public void SaveToFile_ThenLoadFromFile_RoundTrips()
    {
        var history = new[]
        {
            Run("c:\\songs\\a.mid", 8, 2, at: new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.FromHours(3.5)), name: "a.mid"),
            Run("name:my piece", 10, 0, at: new DateTimeOffset(2026, 12, 31, 11, 0, 0, TimeSpan.Zero), name: "My Piece.mid")
        };

        Assert.True(PracticeProgress.SaveToFile(FilePath, history));
        var loaded = PracticeProgress.LoadFromFile(FilePath);

        Assert.Equal(2, loaded.Count);
        Assert.Equal("c:\\songs\\a.mid", loaded[0].SongKey);
        Assert.Equal("a.mid", loaded[0].SongName);
        Assert.Equal(8, loaded[0].Hits);
        Assert.Equal(2, loaded[0].Missed);
        Assert.Equal(80, loaded[0].AccuracyPercent);
        Assert.Equal(history[0].CompletedAt, loaded[0].CompletedAt);
        Assert.Equal("name:my piece", loaded[1].SongKey);
    }

    [Fact]
    public void SaveToFile_CreatesTheFolder()
    {
        Assert.False(Directory.Exists(_folder));

        Assert.True(PracticeProgress.SaveToFile(FilePath, new[] { Run("a", 1, 0) }));

        Assert.True(File.Exists(FilePath));
    }

    [Fact]
    public void LoadFromFile_MissingFile_IsEmpty()
    {
        Assert.Empty(PracticeProgress.LoadFromFile(FilePath));
    }

    [Fact]
    public void LoadFromFile_UnreadableJson_IsEmptyAndDoesNotThrow()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ not json");

        Assert.Empty(PracticeProgress.LoadFromFile(FilePath));
    }

    [Fact]
    public void LoadFromFile_SkipsRunsWithoutAKeyOrNotes()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "[{\"SongKey\":\"a\",\"Hits\":3,\"Missed\":1},{\"SongKey\":\"\",\"Hits\":3,\"Missed\":1},{\"SongKey\":\"b\",\"Hits\":0,\"Missed\":0},null]");

        var loaded = PracticeProgress.LoadFromFile(FilePath);

        var only = Assert.Single(loaded);
        Assert.Equal("a", only.SongKey);
        Assert.Equal(75, only.AccuracyPercent);
    }
}
