using SeeMusicClone.Core.Notation;

namespace SeeMusicClone.Core.Tests.Notation;

public sealed class AudiverisRunnerTests
{
    [Theory]
    [InlineData("page.png", true)]
    [InlineData("SCAN.JPG", true)]
    [InlineData("book.pdf", true)]
    [InlineData("score.tiff", true)]
    [InlineData("score.mxl", false)]
    [InlineData("song.mp3", false)]
    public void IsSheetMusicImage_RecognisesPicturesAndPdf(string path, bool expected)
    {
        Assert.Equal(expected, AudiverisRunner.IsSheetMusicImage(path));
    }

    [Fact]
    public void BuildArguments_RunsBatchExportIntoOutputFolder()
    {
        var args = AudiverisRunner.BuildArguments(@"C:\music\page 1.png", @"C:\temp\omr");

        Assert.Equal(new[] { "-batch", "-export", "-output", @"C:\temp\omr", "--", @"C:\music\page 1.png" }, args);
    }

    [Fact]
    public void FindExecutable_PrefersConfiguredPathWhenItExists()
    {
        var fake = Path.Combine(Path.GetTempPath(), $"Audiveris-{Guid.NewGuid():N}.exe");
        File.WriteAllText(fake, string.Empty);
        try
        {
            Assert.Equal(fake, AudiverisRunner.FindExecutable(fake));
        }
        finally
        {
            File.Delete(fake);
        }
    }

    [Fact]
    public void FindScores_ReturnsMovementsInNumericOrder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"omr-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "book"));
        try
        {
            foreach (var name in new[] { "book.mvt10.mxl", "book.mvt2.mxl", "book.mvt1.mxl", "book.omr" })
                File.WriteAllText(Path.Combine(folder, "book", name), string.Empty);

            var scores = AudiverisRunner.FindScores(folder).Select(Path.GetFileName);

            Assert.Equal(new[] { "book.mvt1.mxl", "book.mvt2.mxl", "book.mvt10.mxl" }, scores);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void FindScores_MissingFolder_ReturnsEmpty()
    {
        Assert.Empty(AudiverisRunner.FindScores(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}")));
    }
}
