using System.Diagnostics;
using System.Reflection;
using System.Text;
using NAudio.Wave;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Piano transcription with Transkun V2 (MIT licence), a piano-specific model that is far more
/// accurate than Basic Pitch on piano: on a real solo-piano recording scored against its sheet
/// music it reached F1 0.99 versus 0.92. It runs in a separate Python environment that the user
/// sets up once with tools/setup-transkun.ps1; the app decodes the audio to WAV itself, so the
/// environment needs no ffmpeg.
/// </summary>
public sealed class TranskunTranscriber : ITranscriptionEngine
{
    private const int ModelSampleRate = 44100;
    private const string RunnerResource = "SeeMusicClone.Core.Audio.Transcription.Assets.transkun_runner.py";

    // Roughly 0.5 s of CPU per second of audio, used only to animate progress.
    private const double ExpectedSecondsPerAudioSecond = 0.6;

    /// <summary>python.exe to use; null looks in <see cref="DefaultEnvironmentFolder"/>.</summary>
    public string? PythonPath { get; set; }

    public string DisplayName => "Piano – best (Transkun)";

    public bool SupportsPolyphony => true;

    /// <summary>Where tools/setup-transkun.ps1 creates the Python environment.</summary>
    public static string DefaultEnvironmentFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeeMusicClone", "transkun-env");

    /// <summary>The configured python.exe if it exists, else the default environment's; null when neither exists.</summary>
    public static string? FindPython(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            return configuredPath;

        var defaultPython = Path.Combine(DefaultEnvironmentFolder, "Scripts", "python.exe");
        return File.Exists(defaultPython) ? defaultPython : null;
    }

    public MidiSong Transcribe(string filePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var python = FindPython(PythonPath) ?? throw new TranskunNotInstalledException();

        var workFolder = Path.Combine(Path.GetTempPath(), "SeeMusicClone", "transkun-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
        try
        {
            var audio = MonoAudioLoader.Load(filePath, ModelSampleRate, cancellationToken);
            var wavPath = Path.Combine(workFolder, "input.wav");
            using (var writer = new WaveFileWriter(wavPath, WaveFormat.CreateIeeeFloatWaveFormat(ModelSampleRate, 1)))
                writer.WriteSamples(audio.Samples, 0, audio.Samples.Length);
            progress?.Report(0.03);

            var midiPath = Path.Combine(workFolder, "output.mid");
            var runner = WriteRunnerScript(workFolder);
            RunPython(python, runner, wavPath, midiPath, audio.DurationSeconds, progress, cancellationToken);

            var notes = MidiLoader.Load(midiPath).Notes;
            progress?.Report(1.0);

            return new MidiSong
            {
                FilePath = filePath,
                Notes = notes,
                DurationSeconds = audio.SourceDurationSeconds > 0 ? audio.SourceDurationSeconds : audio.DurationSeconds,
                SourceType = SongSourceType.Audio
            };
        }
        finally
        {
            try { Directory.Delete(workFolder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    public static IReadOnlyList<string> BuildArguments(string runnerPath, string wavPath, string midiPath) =>
        // -I: isolated mode, so stray PYTHONPATH settings or the working folder cannot inject modules.
        new[] { "-I", runnerPath, wavPath, midiPath };

    private static void RunPython(
        string python,
        string runner,
        string wavPath,
        string midiPath,
        double audioSeconds,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = python,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in BuildArguments(runner, wavPath, midiPath))
            psi.ArgumentList.Add(arg);

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start Python for Transkun.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new TranskunNotInstalledException(ex);
        }

        var log = new StringBuilder();
        bool missingPackages = false;
        int exitCode;
        using (process)
        {
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (log) log.AppendLine(e.Data);
                if (e.Data.StartsWith("MISSING", StringComparison.Ordinal)) missingPackages = true;
            };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (log) log.AppendLine(e.Data); };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var stopwatch = Stopwatch.StartNew();
            double expected = Math.Max(10, audioSeconds * ExpectedSecondsPerAudioSecond);
            while (!process.WaitForExit(250))
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    cancellationToken.ThrowIfCancellationRequested();
                }

                // Transkun reports no progress of its own; estimate from elapsed time, never reaching 100%.
                progress?.Report(0.05 + 0.9 * Math.Min(0.97, stopwatch.Elapsed.TotalSeconds / expected));
            }

            process.WaitForExit(); // flush async output
            exitCode = process.ExitCode; // read before the process object is disposed
        }

        if (missingPackages || exitCode == 2)
            throw new TranskunNotInstalledException();

        if (exitCode != 0 || !File.Exists(midiPath))
        {
            string tail;
            lock (log)
                tail = string.Join("\n", log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(4));
            throw new InvalidOperationException($"Transkun failed (exit code {exitCode}).\n{tail}");
        }
    }

    private static string WriteRunnerScript(string folder)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(RunnerResource)
            ?? throw new InvalidOperationException("Transkun runner script is missing from the app.");
        var path = Path.Combine(folder, "transkun_runner.py");
        using var file = File.Create(path);
        stream.CopyTo(file);
        return path;
    }
}

/// <summary>Transkun's Python environment is missing or incomplete.</summary>
public sealed class TranskunNotInstalledException : Exception
{
    public TranskunNotInstalledException(Exception? inner = null)
        : base("Transkun is not set up. Run tools\\setup-transkun.ps1 once (needs internet), then open the file again.", inner)
    {
    }
}
