using System.Text.Json;

namespace SeeMusicClone.Core.Updates;

public enum UpdateStatus
{
    UpToDate,
    Available,
    Invalid
}

/// <summary>Outcome of comparing the running version with the latest GitHub release.</summary>
public sealed record UpdateCheckResult(
    UpdateStatus Status,
    string CurrentVersion,
    string? LatestVersion,
    string? ReleaseUrl,
    string Message);

/// <summary>
/// Pure update check: compares the running app version with the JSON of the
/// latest release (GitHub "releases/latest" response). The network call lives
/// in the app; parsing the answer and the version comparison are tested here.
/// </summary>
public static class UpdateChecker
{
    /// <summary>GitHub's "latest release" endpoint of this repo (unauthenticated GET).</summary>
    public const string ReleasesApiUrl = "https://api.github.com/repos/reabr/see-music-clone/releases/latest";

    /// <summary>
    /// Evaluates a releases/latest JSON body against the running version. The
    /// release page URL is only accepted when it is an https://github.com/ link,
    /// so a malformed answer can never send the app somewhere else.
    /// </summary>
    public static UpdateCheckResult Evaluate(string currentVersion, string latestReleaseJson)
    {
        if (ParseVersion(currentVersion) is null)
        {
            return new UpdateCheckResult(
                UpdateStatus.Invalid, currentVersion, null, null,
                $"The running version ({currentVersion}) cannot be compared with a release.");
        }

        string tag;
        string url;
        try
        {
            using var document = JsonDocument.Parse(latestReleaseJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid(currentVersion, "The release information is not a JSON object.");
            }
            tag = root.TryGetProperty("tag_name", out var tagElement) && tagElement.ValueKind == JsonValueKind.String
                ? tagElement.GetString() ?? string.Empty
                : string.Empty;
            url = root.TryGetProperty("html_url", out var urlElement) && urlElement.ValueKind == JsonValueKind.String
                ? urlElement.GetString() ?? string.Empty
                : string.Empty;
        }
        catch (JsonException)
        {
            return Invalid(currentVersion, "The release information is not valid JSON.");
        }

        if (string.IsNullOrWhiteSpace(tag))
        {
            return Invalid(currentVersion, "The latest release has no version tag.");
        }
        var latest = ParseVersion(tag);
        if (latest is null)
        {
            return Invalid(currentVersion, $"The latest release tag ({tag}) is not a version.");
        }
        if (!Uri.TryCreate(url, UriKind.Absolute, out var releaseUri)
            || releaseUri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(releaseUri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            return Invalid(currentVersion, "The latest release has no usable release page link.");
        }

        var latestText = tag.Trim().TrimStart('v', 'V');
        var comparison = CompareVersions(latest, ParseVersion(currentVersion)!);
        if (comparison > 0)
        {
            return new UpdateCheckResult(
                UpdateStatus.Available, currentVersion, latestText, releaseUri.AbsoluteUri,
                $"See Music Clone {latestText} is available (you have {currentVersion}).");
        }
        return new UpdateCheckResult(
            UpdateStatus.UpToDate, currentVersion, latestText, releaseUri.AbsoluteUri,
            $"You are running the latest version ({currentVersion}).");
    }

    /// <summary>
    /// Parses the numeric dotted part of a version: "v1.2.0", "1.2.0+abc123" and
    /// "1.2" are versions; anything without a leading number is not.
    /// </summary>
    public static IReadOnlyList<int>? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var trimmed = text.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
        {
            trimmed = trimmed[1..];
        }
        // Only the numeric dotted prefix counts: "+abc" and "-beta1" are ignored.
        var end = 0;
        while (end < trimmed.Length && (char.IsAsciiDigit(trimmed[end]) || trimmed[end] == '.'))
        {
            end++;
        }
        var prefix = trimmed[..end];
        if (prefix.Length == 0 || prefix[^1] == '.')
        {
            return null;
        }
        var pieces = prefix.Split('.');
        var parts = new int[pieces.Length];
        for (var i = 0; i < pieces.Length; i++)
        {
            if (pieces[i].Length == 0 || !int.TryParse(pieces[i], out parts[i]))
            {
                return null;
            }
        }
        return parts;
    }

    private static int CompareVersions(IReadOnlyList<int> latest, IReadOnlyList<int> current)
    {
        var width = Math.Max(latest.Count, current.Count);
        for (var i = 0; i < width; i++)
        {
            var a = i < latest.Count ? latest[i] : 0;
            var b = i < current.Count ? current[i] : 0;
            if (a != b)
            {
                return a.CompareTo(b);
            }
        }
        return 0;
    }

    private static UpdateCheckResult Invalid(string currentVersion, string message) =>
        new(UpdateStatus.Invalid, currentVersion, null, null, message);
}