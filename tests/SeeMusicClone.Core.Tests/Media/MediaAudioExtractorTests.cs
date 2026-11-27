using SeeMusicClone.Core.Media;

namespace SeeMusicClone.Core.Tests.Media;

public sealed class MediaAudioExtractorTests
{
    [Theory]
    [InlineData("clip.mp4", true)]
    [InlineData("CLIP.MOV", true)]
    [InlineData("clip.webm", true)]
    [InlineData("song.mp3", false)]
    [InlineData("song.mid", false)]
    [InlineData("noextension", false)]
    public void IsVideoFile_RecognisesVideoContainers(string path, bool expected)
    {
        Assert.Equal(expected, MediaAudioExtractor.IsVideoFile(path));
    }

    [Fact]
    public void DeleteExtractedAudio_RemovesFileAndEmptyFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SeeMusicCloneTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var wav = Path.Combine(folder, "clip.wav");
        File.WriteAllBytes(wav, new byte[] { 1, 2, 3 });

        MediaAudioExtractor.DeleteExtractedAudio(wav);

        Assert.False(File.Exists(wav));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void DeleteExtractedAudio_WithNullPath_DoesNothing()
    {
        MediaAudioExtractor.DeleteExtractedAudio(null);
    }
}
