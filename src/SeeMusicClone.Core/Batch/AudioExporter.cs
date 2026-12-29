using System.Diagnostics;
using System.Globalization;
using SeeMusicClone.Core.Audio;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Batch;

/// <summary>
/// Exports just the soundtrack of a song as a WAV or MP3 file, without rendering video. It
/// follows the same choices as the video export: clip, hands (synthesized sound only), the
/// original recording or the piano SoundFont, and the same synthesized piano as the MP4.
/// </summary>
public sealed class AudioExporter
{
    private readonly MidiAudioRenderer _midiAudioRenderer = new();

    /// <summary>
    /// Writes the soundtrack to <paramref name="outputPath"/>: MP3 when the path ends in .mp3,
    /// otherwise 48 kHz 16-bit stereo WAV. Throws <see cref="InvalidOperationException"/> when
    /// there is nothing to export or ffmpeg fails.
    /// </summary>
    public async Task ExportAsync(
        MidiSong song,
        string outputPath,
        BatchRenderOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        bool mp3 = outputPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
        var ffmpegExe = string.IsNullOrWhiteSpace(options.FfmpegPath) ? "ffmpeg" : options.FfmpegPath;

        bool clipped = options.ClipLengthSeconds > 0;
        if (clipped)
            song = BatchRenderer.ClipSong(song, options.ClipStartSeconds, options.ClipLengthSeconds);

        bool oneHand = options.Hands != ExportHands.Both;
        if (oneHand)
        {
            song = BatchRenderer.SelectHands(song, options.Hands);
            if (song.Notes.Count == 0)
            {
                throw new InvalidOperationException(options.Hands == ExportHands.RightOnly
                    ? "The song has no right-hand notes."
                    : "The song has no left-hand notes.");
            }
        }

        var folder = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        // A recording (or audio with piano sound off) is transcoded; notes are synthesized.
        if (!string.IsNullOrWhiteSpace(options.AudioPath) || !BatchRenderer.ShouldSynthesizeAudio(song, options))
        {
            if (string.IsNullOrWhiteSpace(options.AudioPath))
                throw new InvalidOperationException("The song has no recording and no SoundFont is available, so there is nothing to export.");

            await RunFfmpegAsync(
                ffmpegExe,
                BuildAudioArguments(
                    options.AudioPath!,
                    outputPath,
                    mp3,
                    clipped ? options.ClipStartSeconds : null,
                    clipped ? options.ClipLengthSeconds : null,
                    options.NormalizeLoudness),
                cancellationToken);
            return;
        }

        // Synthesize the piano to a temp WAV, then copy it (WAV) or encode it (MP3).
        var tempFolder = Path.Combine(Path.GetTempPath(), "SeeMusicClone");
        Directory.CreateDirectory(tempFolder);
        var wavPath = Path.Combine(tempFolder, Guid.NewGuid().ToString("N") + ".wav");
        string? notesMidiPath = null;
        try
        {
            var midiPath = song.FilePath;
            if (!BatchRenderer.IsMidiFile(song) || oneHand || clipped)
            {
                // No MIDI file behind the song (e.g. transcribed audio), or only one hand / a clip
                // should sound: write the notes to one.
                notesMidiPath = Path.Combine(tempFolder, Guid.NewGuid().ToString("N") + ".mid");
                MidiWriter.Write(song, notesMidiPath);
                midiPath = notesMidiPath;
            }

            await Task.Run(
                () => _midiAudioRenderer.RenderToWav(midiPath, options.SoundFontPath!, wavPath, cancellationToken),
                cancellationToken);

            if (mp3 || options.NormalizeLoudness)
                await RunFfmpegAsync(
                    ffmpegExe,
                    BuildAudioArguments(wavPath, outputPath, mp3, null, null, options.NormalizeLoudness),
                    cancellationToken);
            else
                File.Copy(wavPath, outputPath, overwrite: true);
        }
        finally
        {
            TryDelete(wavPath);
            if (notesMidiPath != null)
                TryDelete(notesMidiPath);
        }
    }

    /// <summary>
    /// ffmpeg arguments for an audio-only file. <paramref name="startSeconds"/> and
    /// <paramref name="durationSeconds"/> trim a recording to the chosen clip before decoding.
    /// </summary>
    public static IReadOnlyList<string> BuildAudioArguments(
        string inputPath,
        string outputPath,
        bool mp3,
        double? startSeconds = null,
        double? durationSeconds = null,
        bool normalizeLoudness = false)
    {
        var args = new List<string> { "-y", "-hide_banner", "-loglevel", "error" };
        if (startSeconds is > 0)
        {
            args.Add("-ss");
            args.Add(Fmt(startSeconds.Value));
        }

        args.Add("-i");
        args.Add(inputPath);
        if (durationSeconds is > 0)
        {
            args.Add("-t");
            args.Add(Fmt(durationSeconds.Value));
        }

        args.Add("-vn");
        if (normalizeLoudness)
            args.AddRange(new[] { "-af", BatchRenderer.LoudnessFilter });
        if (mp3)
            args.AddRange(new[] { "-c:a", "libmp3lame", "-b:a", BatchRenderer.AudioBitrate, "-ar", BatchRenderer.AudioSampleRate });
        else
            args.AddRange(new[] { "-c:a", "pcm_s16le", "-ar", BatchRenderer.AudioSampleRate });

        args.Add(outputPath);
        return args;
    }

    private const string FfmpegMissingMessage =
        "Could not start ffmpeg. Check that it is installed and on PATH, or set BatchRenderOptions.FfmpegPath.";

    private static async Task RunFfmpegAsync(string ffmpegExe, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException(FfmpegMissingMessage);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException(FfmpegMissingMessage, ex);
        }

        using var _ = process;
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        var stderr = await stderrTask;
        await stdoutTask;

        if (process.ExitCode != 0)
        {
            var detail = stderr
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .LastOrDefault();
            throw new InvalidOperationException(
                $"ffmpeg exited with code {process.ExitCode}" +
                (string.IsNullOrEmpty(detail) ? string.Empty : $": {detail}"));
        }
    }

    private static string Fmt(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // Already gone.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
