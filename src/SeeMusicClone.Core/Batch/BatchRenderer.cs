using System.Diagnostics;
using System.Globalization;
using SkiaSharp;
using SeeMusicClone.Core.Audio;
using SeeMusicClone.Core.Midi;
using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Batch;

/// <summary>
/// Renders a folder of MIDI files to individual MP4 videos, one ffmpeg process per file,
/// so many files can be queued up and rendered unattended. Runs off the UI thread.
/// </summary>
public sealed class BatchRenderer
{
    // Long edge of the reference frame (1080p) that the note speed slider is tuned for.
    private const double ReferenceLongEdgePixels = 1920.0;

    private readonly MidiAudioRenderer _midiAudioRenderer = new();

    public async Task RenderFolderAsync(
        string inputFolder,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken = default)
    {
        var files = MidiLoader.FindMidiFiles(inputFolder).ToList();
        Directory.CreateDirectory(options.OutputFolder);

        for (int i = 0; i < files.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = files[i];

            try
            {
                await RenderSingleFileAsync(file, i, files.Count, options, progress, cancellationToken);
            }
            catch (Exception ex)
            {
                progress.Report(new BatchRenderProgress
                {
                    FileName = Path.GetFileName(file),
                    FileIndex = i,
                    TotalFiles = files.Count,
                    FractionComplete = 0,
                    IsFileComplete = true,
                    ErrorMessage = ex.Message
                });
            }
        }
    }

    public Task RenderFileAsync(
        string midiPath,
        string outputPath,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken = default)
    {
        return RenderSingleFileOrThrowAsync(
            midiPath,
            outputPath,
            fileIndex: 0,
            totalFiles: 1,
            options,
            progress,
            cancellationToken);
    }

    /// <summary>
    /// Renders an already-loaded song (for example one transcribed from audio or video) to MP4.
    /// Set <see cref="BatchRenderOptions.AudioPath"/> to include a soundtrack.
    /// </summary>
    public async Task RenderSongAsync(
        MidiSong song,
        string outputPath,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);

        var errorMessage = await RenderSongCoreAsync(
            song, outputPath, fileIndex: 0, totalFiles: 1, options, progress, cancellationToken);

        if (errorMessage != null)
            throw new InvalidOperationException(errorMessage);
    }

    private async Task RenderSingleFileOrThrowAsync(
        string midiPath,
        string outputPath,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken)
    {
        var errorMessage = await RenderSingleFileAsync(
            midiPath,
            outputPath,
            fileIndex,
            totalFiles,
            options,
            progress,
            cancellationToken);

        if (errorMessage != null)
            throw new InvalidOperationException(errorMessage);
    }

    private async Task<string?> RenderSingleFileAsync(
        string midiPath,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken)
    {
        string outputPath = Path.Combine(
            options.OutputFolder,
            Path.GetFileNameWithoutExtension(midiPath) + ".mp4");

        return await RenderSingleFileAsync(midiPath, outputPath, fileIndex, totalFiles, options, progress, cancellationToken);
    }

    private async Task<string?> RenderSingleFileAsync(
        string midiPath,
        string outputPath,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken)
    {
        var song = MidiLoader.Load(midiPath);
        return await RenderSongCoreAsync(song, outputPath, fileIndex, totalFiles, options, progress, cancellationToken);
    }

    private async Task<string?> RenderSongCoreAsync(
        MidiSong song,
        string outputPath,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.AudioPath) || !ShouldSynthesizeAudio(song, options))
        {
            return await RenderVideoAsync(
                song, outputPath, options.AudioPath, extraSeconds: 0,
                fileIndex, totalFiles, options, progress, cancellationToken);
        }

        // MIDI songs have no recording: synthesize one with the SoundFont and mux it in.
        var wavPath = Path.Combine(Path.GetTempPath(), "SeeMusicClone", Guid.NewGuid().ToString("N") + ".wav");
        try
        {
            _midiAudioRenderer.RenderToWav(song.FilePath, options.SoundFontPath!, wavPath, cancellationToken);
            return await RenderVideoAsync(
                song, outputPath, wavPath, extraSeconds: MidiAudioRenderer.ReleaseTailSeconds,
                fileIndex, totalFiles, options, progress, cancellationToken);
        }
        finally
        {
            try { File.Delete(wavPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static bool ShouldSynthesizeAudio(MidiSong song, BatchRenderOptions options) =>
        song.SourceType == SongSourceType.Midi &&
        !string.IsNullOrWhiteSpace(options.SoundFontPath) &&
        File.Exists(song.FilePath);

    /// <summary>
    /// The note speed setting is tuned for 1080p. Scale it with the frame so a 4K or 720p video
    /// shows the same amount of music on screen as 1080p, just sharper or softer.
    /// </summary>
    public static double GetScaledNoteSpeed(BatchRenderOptions options) =>
        options.NoteSpeedPixelsPerSecond * Math.Max(options.Width, options.Height) / ReferenceLongEdgePixels;

    private static async Task<string?> RenderVideoAsync(
        MidiSong song,
        string outputPath,
        string? audioPath,
        double extraSeconds,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken)
    {
        var renderer = new FrameRenderer(options.Width, options.Height)
        {
            NoteSpeedPixelsPerSecond = GetScaledNoteSpeed(options),
            LeftHandColor = new SKColor(options.LeftHandColor.R, options.LeftHandColor.G, options.LeftHandColor.B),
            RightHandColor = new SKColor(options.RightHandColor.R, options.RightHandColor.G, options.RightHandColor.B),
            ShowNoteLabels = options.ShowNoteLabels
        };

        var outputFolder = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputFolder))
            Directory.CreateDirectory(outputFolder);

        var ffmpegExe = string.IsNullOrWhiteSpace(options.FfmpegPath) ? "ffmpeg" : options.FfmpegPath;

        int titleFrameCount = options.ShowTitleCard
            ? Math.Max(0, (int)Math.Round(options.TitleDurationSeconds * options.Fps))
            : 0;
        int noteFrameCount = Math.Max(1, (int)Math.Ceiling((song.DurationSeconds + extraSeconds) * options.Fps));
        int totalFrames = titleFrameCount + noteFrameCount;

        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in BuildFfmpegArguments(options, outputPath, audioPath, titleFrameCount))
            psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Could not start ffmpeg. Check that it is installed and on PATH, or set BatchRenderOptions.FfmpegPath.");

        // Drain stderr so ffmpeg doesn't block on a full pipe buffer.
        _ = Task.Run(() => process.StandardError.ReadToEndAsync(), cancellationToken);

        using (var stdin = process.StandardInput.BaseStream)
        {
            if (titleFrameCount > 0)
            {
                var titleText = string.IsNullOrWhiteSpace(options.TitleText)
                    ? Path.GetFileNameWithoutExtension(song.FileName)
                    : options.TitleText;
                var titlePixels = renderer.RenderTitleFrame(titleText);

                for (int frame = 0; frame < titleFrameCount; frame++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await stdin.WriteAsync(titlePixels, cancellationToken);

                    if (frame % 5 == 0 || frame == titleFrameCount - 1)
                    {
                        progress.Report(new BatchRenderProgress
                        {
                            FileName = song.FileName,
                            FileIndex = fileIndex,
                            TotalFiles = totalFiles,
                            FractionComplete = (frame + 1) / (double)totalFrames,
                            IsFileComplete = false
                        });
                    }
                }
            }

            for (int frame = 0; frame < noteFrameCount; frame++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                double t = frame / (double)options.Fps;
                byte[] pixels = renderer.RenderFrame(song.Notes, t);
                await stdin.WriteAsync(pixels, cancellationToken);

                if (frame % 5 == 0 || frame == noteFrameCount - 1)
                {
                    progress.Report(new BatchRenderProgress
                    {
                        FileName = song.FileName,
                        FileIndex = fileIndex,
                        TotalFiles = totalFiles,
                        FractionComplete = (titleFrameCount + frame + 1) / (double)totalFrames,
                        IsFileComplete = false
                    });
                }
            }
        }

        await process.WaitForExitAsync(cancellationToken);
        var errorMessage = process.ExitCode != 0 ? $"ffmpeg exited with code {process.ExitCode}" : null;

        progress.Report(new BatchRenderProgress
        {
            FileName = song.FileName,
            FileIndex = fileIndex,
            TotalFiles = totalFiles,
            FractionComplete = 1.0,
            IsFileComplete = true,
            ErrorMessage = errorMessage
        });

        return errorMessage;
    }

    public static IReadOnlyList<string> BuildFfmpegArguments(
        BatchRenderOptions options,
        string outputPath,
        string? audioPath,
        int titleFrameCount)
    {
        var fps = options.Fps.ToString(CultureInfo.InvariantCulture);
        var args = new List<string>
        {
            "-y",
            "-f", "rawvideo", "-pixel_format", "bgra",
            "-video_size", $"{options.Width}x{options.Height}",
            "-framerate", fps, "-i", "-"
        };

        bool hasAudio = !string.IsNullOrWhiteSpace(audioPath);
        if (hasAudio)
        {
            args.AddRange(new[] { "-i", audioPath! });
            args.AddRange(new[] { "-map", "0:v:0", "-map", "1:a:0" });

            // The title card holds the notes back; delay the soundtrack by the same amount.
            long delayMs = (long)Math.Round(titleFrameCount * 1000.0 / options.Fps);
            if (delayMs > 0)
                args.AddRange(new[] { "-af", $"adelay={delayMs}:all=1" });

            args.AddRange(new[] { "-c:a", "aac", "-b:a", "192k", "-shortest" });
        }
        else
        {
            args.Add("-an");
        }

        args.AddRange(new[]
        {
            "-c:v", "libx264",
            "-preset", string.IsNullOrWhiteSpace(options.VideoPreset) ? "medium" : options.VideoPreset,
            "-crf", Math.Clamp(options.Crf, 0, 51).ToString(CultureInfo.InvariantCulture),
            "-pix_fmt", "yuv420p", "-movflags", "+faststart", outputPath
        });
        return args;
    }
}
