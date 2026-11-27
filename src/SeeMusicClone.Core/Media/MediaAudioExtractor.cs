using System.Diagnostics;

namespace SeeMusicClone.Core.Media;

/// <summary>
/// Pulls the soundtrack out of a video file with ffmpeg so it can be transcribed and played
/// like any other audio file. NAudio cannot decode video containers on its own.
/// </summary>
public static class MediaAudioExtractor
{
    public static readonly IReadOnlyList<string> VideoExtensions = new[]
    {
        ".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v", ".wmv", ".flv"
    };

    public static bool IsVideoFile(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return VideoExtensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Writes the first audio stream of <paramref name="videoPath"/> to a 44.1 kHz stereo WAV in a
    /// fresh temp folder. The WAV keeps the video's base name so the UI and title card read naturally.
    /// The caller owns the returned file and should delete it (see <see cref="DeleteExtractedAudio"/>).
    /// </summary>
    public static async Task<string> ExtractToWavAsync(
        string videoPath,
        string? ffmpegPath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(videoPath);

        var folder = Path.Combine(Path.GetTempPath(), "SeeMusicClone", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var wavPath = Path.Combine(folder, Path.GetFileNameWithoutExtension(videoPath) + ".wav");

        var psi = new ProcessStartInfo
        {
            FileName = string.IsNullOrWhiteSpace(ffmpegPath) ? "ffmpeg" : ffmpegPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[]
                 {
                     "-y", "-i", videoPath, "-vn", "-map", "0:a:0",
                     "-acodec", "pcm_s16le", "-ar", "44100", "-ac", "2", wavPath
                 })
        {
            psi.ArgumentList.Add(arg);
        }

        Process process;
        try
        {
            process = Process.Start(psi)
                ?? throw new InvalidOperationException("Could not start ffmpeg.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            DeleteExtractedAudio(wavPath);
            throw new InvalidOperationException(
                "Could not start ffmpeg to read the video's audio. Check that ffmpeg is installed and on PATH.", ex);
        }

        using (process)
        {
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                DeleteExtractedAudio(wavPath);
                throw;
            }

            var stderr = await stderrTask;
            if (process.ExitCode != 0 || !File.Exists(wavPath))
            {
                DeleteExtractedAudio(wavPath);
                var lastLine = stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
                throw new InvalidOperationException(
                    $"ffmpeg could not extract audio (exit code {process.ExitCode}). " +
                    (string.IsNullOrEmpty(lastLine) ? "The video may have no audio track." : lastLine));
            }
        }

        return wavPath;
    }

    /// <summary>Deletes an extracted WAV and its temp folder. Never throws.</summary>
    public static void DeleteExtractedAudio(string? wavPath)
    {
        if (string.IsNullOrWhiteSpace(wavPath))
            return;

        try
        {
            if (File.Exists(wavPath))
                File.Delete(wavPath);

            var folder = Path.GetDirectoryName(wavPath);
            if (folder != null && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
