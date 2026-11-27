using SeeMusicClone.Core.Audio.Transcription;

namespace SeeMusicClone.Core.Tests.Audio;

public sealed class TranskunTranscriberTests
{
    [Fact]
    public void FindPython_PrefersConfiguredPathWhenItExists()
    {
        var fake = Path.Combine(Path.GetTempPath(), $"python-{Guid.NewGuid():N}.exe");
        File.WriteAllText(fake, string.Empty);
        try
        {
            Assert.Equal(fake, TranskunTranscriber.FindPython(fake));
        }
        finally
        {
            File.Delete(fake);
        }
    }

    [Fact]
    public void FindPython_MissingConfiguredPath_FallsBackToDefaultEnvironmentOrNull()
    {
        var result = TranskunTranscriber.FindPython(@"Z:\missing\python.exe");
        var defaultPython = Path.Combine(TranskunTranscriber.DefaultEnvironmentFolder, "Scripts", "python.exe");

        Assert.Equal(File.Exists(defaultPython) ? defaultPython : null, result);
    }

    [Fact]
    public void Transcribe_WithoutPython_ThrowsNotInstalled()
    {
        var engine = new TranskunTranscriber { PythonPath = @"Z:\missing\python.exe" };
        if (TranskunTranscriber.FindPython(engine.PythonPath) != null)
            return; // a real environment is installed on this machine; nothing to check

        Assert.Throws<TranskunNotInstalledException>(() => engine.Transcribe("song.wav"));
    }

    [Fact]
    public void BuildArguments_RunsScriptInIsolatedMode()
    {
        var args = TranskunTranscriber.BuildArguments(@"C:\t\runner.py", @"C:\t\in.wav", @"C:\t\out.mid");

        Assert.Equal(new[] { "-I", @"C:\t\runner.py", @"C:\t\in.wav", @"C:\t\out.mid" }, args);
    }

    [Fact]
    public void RunnerScript_IsEmbeddedInTheLibrary()
    {
        var names = typeof(TranskunTranscriber).Assembly.GetManifestResourceNames();

        Assert.Contains("SeeMusicClone.Core.Audio.Transcription.Assets.transkun_runner.py", names);
    }
}
