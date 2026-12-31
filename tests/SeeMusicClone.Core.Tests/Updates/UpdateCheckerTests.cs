using SeeMusicClone.Core.Updates;

namespace SeeMusicClone.Core.Tests.Updates;

public class UpdateCheckerTests
{
    private const string ReleaseUrl = "https://github.com/reabr/see-music-clone/releases/tag/v1.3.0";

    private static string Release(string tag, string url = ReleaseUrl) =>
        $$"""{"tag_name": "{{tag}}", "html_url": "{{url}}", "name": "See Music Clone"}""";

    [Fact]
    public void Evaluate_NewerRelease_IsAvailable()
    {
        var result = UpdateChecker.Evaluate("1.2.0", Release("v1.3.0"));

        Assert.Equal(UpdateStatus.Available, result.Status);
        Assert.Equal("1.2.0", result.CurrentVersion);
        Assert.Equal("1.3.0", result.LatestVersion);
        Assert.Equal(ReleaseUrl, result.ReleaseUrl);
        Assert.Contains("1.3.0", result.Message);
        Assert.Contains("1.2.0", result.Message);
    }

    [Theory]
    [InlineData("v1.2.0")]
    [InlineData("1.2.0")]
    [InlineData("v1.2")]
    [InlineData("v1.1.1")]
    [InlineData("v1.1.9")]
    public void Evaluate_SameOrOlderRelease_IsUpToDate(string tag)
    {
        var result = UpdateChecker.Evaluate("1.2.0", Release(tag));

        Assert.Equal(UpdateStatus.UpToDate, result.Status);
        Assert.NotNull(result.LatestVersion);
        Assert.Contains("latest version", result.Message);
    }

    [Theory]
    [InlineData("1.2.0+52bbb6d")]
    [InlineData("1.2.0.0")]
    [InlineData("v1.2.0")]
    public void Evaluate_InformationalVersionSuffix_IsUpToDate(string current)
    {
        var result = UpdateChecker.Evaluate(current, Release("v1.2.0"));

        Assert.Equal(UpdateStatus.UpToDate, result.Status);
    }

    [Fact]
    public void Evaluate_ComparesNumbersNotText()
    {
        Assert.Equal(
            UpdateStatus.Available,
            UpdateChecker.Evaluate("1.9.9", Release("v1.10.0")).Status);
        Assert.Equal(
            UpdateStatus.UpToDate,
            UpdateChecker.Evaluate("1.10.0", Release("v1.9.9")).Status);
    }

    [Fact]
    public void Evaluate_TwoPartCurrentVersion_IsAvailable()
    {
        var result = UpdateChecker.Evaluate("1.2", Release("v1.2.3"));

        Assert.Equal(UpdateStatus.Available, result.Status);
        Assert.Equal("1.2.3", result.LatestVersion);
    }

    [Fact]
    public void Evaluate_PrereleaseSuffix_ComparesByNumbersOnly()
    {
        Assert.Equal(
            UpdateStatus.UpToDate,
            UpdateChecker.Evaluate("1.2.1-beta1", Release("v1.2.1")).Status);
        Assert.Equal(
            UpdateStatus.Available,
            UpdateChecker.Evaluate("1.2.1-beta1", Release("v1.2.2")).Status);
    }

    [Theory]
    [InlineData("""{"html_url": "https://github.com/reabr/see-music-clone/releases/tag/v1.3.0"}""", "no version tag")]
    [InlineData("""{"tag_name": "", "html_url": "https://github.com/x/y"}""", "no version tag")]
    [InlineData("""{"tag_name": "nightly", "html_url": "https://github.com/x/y"}""", "not a version")]
    [InlineData("""{"tag_name": "v1.3.0", "html_url": "http://github.com/reabr/see-music-clone/releases/tag/v1.3.0"}""", "release page link")]
    [InlineData("""{"tag_name": "v1.3.0", "html_url": "https://evil.example/v1.3.0"}""", "release page link")]
    [InlineData("""{"tag_name": "v1.3.0"}""", "release page link")]
    [InlineData("""{"message": "Not Found"}""", "no version tag")]
    [InlineData("""[1, 2]""", "not a JSON object")]
    [InlineData("""not json""", "not valid JSON")]
    public void Evaluate_UnusableRelease_IsInvalid(string json, string expectedMessagePart)
    {
        var result = UpdateChecker.Evaluate("1.2.0", json);

        Assert.Equal(UpdateStatus.Invalid, result.Status);
        Assert.Null(result.LatestVersion);
        Assert.Null(result.ReleaseUrl);
        Assert.Contains(expectedMessagePart, result.Message);
    }

    [Fact]
    public void Evaluate_UnreadableCurrentVersion_IsInvalid()
    {
        var result = UpdateChecker.Evaluate("dev-build", Release("v1.3.0"));

        Assert.Equal(UpdateStatus.Invalid, result.Status);
        Assert.Contains("dev-build", result.Message);
    }

    [Theory]
    [InlineData("v1.2.3", new[] { 1, 2, 3 })]
    [InlineData("V1.2.3", new[] { 1, 2, 3 })]
    [InlineData("1.2.3", new[] { 1, 2, 3 })]
    [InlineData(" 1.2 ", new[] { 1, 2 })]
    [InlineData("1.2.0+abc123", new[] { 1, 2, 0 })]
    [InlineData("1.2-beta1", new[] { 1, 2 })]
    [InlineData("0.0.0-dev.42", new[] { 0, 0, 0 })]
    [InlineData("1.2.3.4", new[] { 1, 2, 3, 4 })]
    public void ParseVersion_ReadsNumericPrefix(string text, int[] expected)
    {
        Assert.Equal(expected, UpdateChecker.ParseVersion(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v")]
    [InlineData("abc")]
    [InlineData("1.2.")]
    [InlineData("1..2")]
    [InlineData(".1")]
    [InlineData("99999999999.0")]
    public void ParseVersion_RejectsUnreadable(string text)
    {
        Assert.Null(UpdateChecker.ParseVersion(text));
    }

    [Fact]
    public void ReleasesApiUrl_PointsAtThisRepo()
    {
        Assert.Equal(
            "https://api.github.com/repos/reabr/see-music-clone/releases/latest",
            UpdateChecker.ReleasesApiUrl);
    }
}