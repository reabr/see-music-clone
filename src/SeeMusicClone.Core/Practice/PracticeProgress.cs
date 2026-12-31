using System.Text.Json;
using System.Text.Json.Serialization;

namespace SeeMusicClone.Core.Practice;

/// <summary>One finished practice run of a song: how many notes were hit and how many missed.</summary>
public sealed class PracticeAttempt
{
    /// <summary>Identifies the song (see <see cref="PracticeProgress.SongKeyFor"/>).</summary>
    public string SongKey { get; set; } = string.Empty;

    /// <summary>The song's file name, for display.</summary>
    public string SongName { get; set; } = string.Empty;

    public DateTimeOffset CompletedAt { get; set; }

    public int Hits { get; set; }

    public int Missed { get; set; }

    [JsonIgnore]
    public int Total => Hits + Missed;

    /// <summary>Notes hit as a percentage of the notes judged (hit + missed).</summary>
    [JsonIgnore]
    public int AccuracyPercent => Total <= 0 ? 0 : (int)Math.Round(100.0 * Hits / Total);
}

/// <summary>How a song has gone over its practice runs: the best run and the latest run.</summary>
public sealed record PracticeSummary(
    int Attempts,
    int BestAccuracyPercent,
    int BestHits,
    int BestTotal,
    int LastAccuracyPercent,
    int LastHits,
    int LastTotal,
    DateTimeOffset LastAttemptAt);

/// <summary>
/// Practice progress over time: a list of finished runs kept in one JSON file (<see cref="FileName"/>)
/// in the app's settings folder. Pure list maths plus load/save, so the stats can be reviewed and
/// tested without the UI. The oldest runs are dropped once <see cref="MaxAttemptsKept"/> is reached.
/// </summary>
public static class PracticeProgress
{
    public const string FileName = "practice-stats.json";
    public const int MaxAttemptsKept = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// A stable key for a song file: the full path in lower case. Songs from the temp folder
    /// (sheet-music imports get a new random temp folder every time) are keyed by their file name
    /// only, so their progress survives across sessions.
    /// </summary>
    public static string SongKeyFor(string? filePath, string? tempFolder = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return string.Empty;

        string full;
        try
        {
            full = Path.GetFullPath(filePath.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = filePath.Trim();
        }

        string temp;
        try
        {
            temp = Path.GetFullPath(tempFolder ?? Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            temp = (tempFolder ?? Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        if (full.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return "name:" + Path.GetFileNameWithoutExtension(full).ToLowerInvariant();

        return full.ToLowerInvariant();
    }

    /// <summary>
    /// Adds a finished run to the history (dropping the oldest runs past <see cref="MaxAttemptsKept"/>).
    /// A run that judged no notes, or has no song key, is ignored. Returns a new list.
    /// </summary>
    public static IReadOnlyList<PracticeAttempt> Record(IReadOnlyList<PracticeAttempt> attempts, PracticeAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(attempt);

        var result = attempts.Where(a => a != null).ToList();
        if (attempt.Total <= 0 || string.IsNullOrWhiteSpace(attempt.SongKey))
            return result;

        result.Add(new PracticeAttempt
        {
            SongKey = attempt.SongKey,
            SongName = attempt.SongName ?? string.Empty,
            CompletedAt = attempt.CompletedAt,
            Hits = attempt.Hits,
            Missed = attempt.Missed
        });

        if (result.Count > MaxAttemptsKept)
            result.RemoveRange(0, result.Count - MaxAttemptsKept);

        return result;
    }

    /// <summary>
    /// The summary for one song: how many runs, the best run (highest accuracy, then the longer run)
    /// and the latest run (by completion time). Null when the song has no runs.
    /// </summary>
    public static PracticeSummary? SummaryFor(IReadOnlyList<PracticeAttempt> attempts, string? songKey)
    {
        ArgumentNullException.ThrowIfNull(attempts);
        if (string.IsNullOrWhiteSpace(songKey))
            return null;

        var runs = attempts
            .Where(a => a != null && a.Total > 0 && string.Equals(a.SongKey, songKey, StringComparison.Ordinal))
            .ToList();
        if (runs.Count == 0)
            return null;

        var best = runs
            .OrderByDescending(a => (double)a.Hits / a.Total)
            .ThenByDescending(a => a.Total)
            .ThenByDescending(a => a.CompletedAt)
            .First();
        var last = runs.OrderByDescending(a => a.CompletedAt).First();

        return new PracticeSummary(
            runs.Count,
            best.AccuracyPercent,
            best.Hits,
            best.Total,
            last.AccuracyPercent,
            last.Hits,
            last.Total,
            last.CompletedAt);
    }

    /// <summary>The saved runs, oldest first. A missing or unreadable file is an empty list.</summary>
    public static IReadOnlyList<PracticeAttempt> LoadFromFile(string path)
    {
        try
        {
            if (!File.Exists(path))
                return Array.Empty<PracticeAttempt>();

            var attempts = JsonSerializer.Deserialize<List<PracticeAttempt?>>(File.ReadAllText(path), JsonOptions);
            return (attempts ?? new List<PracticeAttempt?>())
                .Where(a => a != null && !string.IsNullOrWhiteSpace(a.SongKey) && a.Total > 0)
                .Select(a => a!)
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return Array.Empty<PracticeAttempt>();
        }
    }

    /// <summary>Writes the runs; returns false when the file could not be written.</summary>
    public static bool SaveToFile(string path, IReadOnlyList<PracticeAttempt> attempts)
    {
        try
        {
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
                Directory.CreateDirectory(folder);
            File.WriteAllText(path, JsonSerializer.Serialize(attempts, JsonOptions));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }
}
