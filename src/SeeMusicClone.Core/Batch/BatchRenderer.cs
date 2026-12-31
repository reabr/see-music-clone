using SeeMusicClone.Core.Analysis;
using System.Diagnostics;
using System.Globalization;
using System.Text;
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
    private const double ReferenceHeightPixels = 1080.0;
    public const string AudioBitrate = "320k";
    public const string AudioSampleRate = "48000";

    /// <summary>
    /// ffmpeg loudnorm filter bringing the soundtrack to -14 LUFS integrated with -1.5 dBTP peak
    /// headroom: the level YouTube, YouTube Shorts, TikTok and Reels normalise playback to, so
    /// the exported video is not turned down or up against other videos.
    /// </summary>
    public const string LoudnessFilter = "loudnorm=I=-14:TP=-1.5:LRA=11";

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
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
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
        var song = HandAssigner.Apply(MidiLoader.Load(midiPath));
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
        bool clipped = options.ClipLengthSeconds > 0;
        if (clipped)
            song = ClipSong(song, options.ClipStartSeconds, options.ClipLengthSeconds);

        bool oneHand = options.Hands != ExportHands.Both;
        if (oneHand)
        {
            song = SelectHands(song, options.Hands);
            if (song.Notes.Count == 0)
                return options.Hands == ExportHands.RightOnly
                    ? "The song has no right-hand notes."
                    : "The song has no left-hand notes.";
        }

        if (!string.IsNullOrWhiteSpace(options.AudioPath) || !ShouldSynthesizeAudio(song, options))
        {
            return await RenderVideoAsync(
                song, outputPath, options.AudioPath, extraSeconds: 0,
                fileIndex, totalFiles, options, progress, cancellationToken,
                trimAudioToClip: !string.IsNullOrWhiteSpace(options.AudioPath));
        }

        // MIDI songs have no recording, and transcribed songs can ask for piano instead of the
        // recording: synthesize one with the SoundFont and mux it in.
        progress.Report(new BatchRenderProgress
        {
            FileName = song.FileName,
            FileIndex = fileIndex,
            TotalFiles = totalFiles,
            Stage = "Synthesizing piano audio"
        });
        var tempFolder = Path.Combine(Path.GetTempPath(), "SeeMusicClone");
        Directory.CreateDirectory(tempFolder);
        var wavPath = Path.Combine(tempFolder, Guid.NewGuid().ToString("N") + ".wav");
        string? notesMidiPath = null;
        try
        {
            var midiPath = song.FilePath;
            if (!IsMidiFile(song) || oneHand || clipped)
            {
                // No MIDI file behind the song (e.g. transcribed audio), or only one hand's notes
                // should sound: write the notes to one.
                notesMidiPath = Path.Combine(tempFolder, Guid.NewGuid().ToString("N") + ".mid");
                MidiWriter.Write(song, notesMidiPath);
                midiPath = notesMidiPath;
            }

            _midiAudioRenderer.RenderToWav(midiPath, options.SoundFontPath!, wavPath, cancellationToken);
            return await RenderVideoAsync(
                song, outputPath, wavPath, extraSeconds: MidiAudioRenderer.ReleaseTailSeconds,
                fileIndex, totalFiles, options, progress, cancellationToken,
                trimAudioToClip: false);
        }
        finally
        {
            try { File.Delete(wavPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (notesMidiPath != null)
                try { File.Delete(notesMidiPath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// The song cropped to [startSeconds, startSeconds + lengthSeconds] and shifted so the
    /// section starts at 0: notes and sustain pedal crossing the edges are shortened.
    /// </summary>
    public static MidiSong ClipSong(MidiSong song, double startSeconds, double lengthSeconds)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (lengthSeconds <= 0)
            return song;

        double start = Math.Max(0, startSeconds);
        double end = start + lengthSeconds;

        var notes = new List<PianoNote>();
        foreach (var note in song.Notes)
        {
            double s = Math.Max(note.StartTimeSeconds, start);
            double e = Math.Min(note.EndTimeSeconds, end);
            if (e <= s)
                continue;

            notes.Add(new PianoNote
            {
                NoteNumber = note.NoteNumber,
                StartTimeSeconds = s - start,
                DurationSeconds = e - s,
                Velocity = note.Velocity,
                Channel = note.Channel,
                Hand = note.Hand
            });
        }

        var pedal = PedalSpan.Normalize(song.SustainPedal
            .Select(p =>
            {
                double s = Math.Max(p.StartTimeSeconds, start);
                double e = Math.Min(p.EndTimeSeconds, end);
                return e > s ? new PedalSpan(s - start, e - start) : null;
            })
            .Where(p => p != null)
            .Select(p => p!));

        double sourceDuration = Math.Max(song.DurationSeconds,
            song.Notes.Count > 0 ? song.Notes.Max(n => n.EndTimeSeconds) : 0);
        double duration = sourceDuration > start
            ? Math.Min(lengthSeconds, sourceDuration - start)
            : lengthSeconds;

        return new MidiSong
        {
            FilePath = song.FilePath,
            Notes = notes,
            DurationSeconds = duration,
            SourceType = song.SourceType,
            SustainPedal = pedal,
            SourceVideoPath = song.SourceVideoPath
        };
    }

    /// <summary>
    /// The song with only the chosen hand's notes (notes without a known hand go by the middle-C
    /// split, as they are coloured). Both returns the song unchanged.
    /// </summary>
    public static MidiSong SelectHands(MidiSong song, ExportHands hands)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (hands == ExportHands.Both)
            return song;

        bool right = hands == ExportHands.RightOnly;
        return new MidiSong
        {
            FilePath = song.FilePath,
            Notes = song.Notes.Where(n => n.IsRightHand == right).ToList(),
            DurationSeconds = song.DurationSeconds,
            SourceType = song.SourceType,
            SustainPedal = song.SustainPedal,
            SourceVideoPath = song.SourceVideoPath
        };
    }

    /// <summary>
    /// Synthesize when a SoundFont is chosen and no recording was given: MIDI songs, and
    /// transcribed songs exported with "Piano sound" (the caller leaves AudioPath empty).
    /// </summary>
    public static bool ShouldSynthesizeAudio(MidiSong song, BatchRenderOptions options) =>
        !string.IsNullOrWhiteSpace(options.SoundFontPath) &&
        File.Exists(options.SoundFontPath) &&
        (IsMidiFile(song) || song.Notes.Count > 0);

    internal static bool IsMidiFile(MidiSong song) =>
        song.SourceType == SongSourceType.Midi &&
        File.Exists(song.FilePath) &&
        (song.FilePath.EndsWith(".mid", StringComparison.OrdinalIgnoreCase) ||
         song.FilePath.EndsWith(".midi", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The note speed setting is tuned for 1080p. Scale it with the frame height so every format
    /// shows the same seconds of music falling: 4K and 720p look like 1080p, and tall Shorts get
    /// longer, faster notes instead of short dashes spread over a mostly empty screen.
    /// </summary>
    public static double GetScaledNoteSpeed(BatchRenderOptions options) =>
        options.NoteSpeedPixelsPerSecond * options.Height / ReferenceHeightPixels;

    private static async Task<string?> RenderVideoAsync(
        MidiSong song,
        string outputPath,
        string? audioPath,
        double extraSeconds,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken,
        bool trimAudioToClip)
    {
        using var renderer = new FrameRenderer(options.Width, options.Height)
        {
            NoteSpeedPixelsPerSecond = GetScaledNoteSpeed(options),
            LeftHandColor = new SKColor(options.LeftHandColor.R, options.LeftHandColor.G, options.LeftHandColor.B),
            RightHandColor = new SKColor(options.RightHandColor.R, options.RightHandColor.G, options.RightHandColor.B),
            NoteLabelStyle = options.NoteLabelStyle,
            FingerNumbers = options.ShowFingerNumbers ? FingerAssigner.Assign(song.Notes) : null,
            KeyRange = options.FitKeyboardToNotes
                ? PianoLayout.GetFittedRange(song.Notes.Select(n => n.NoteNumber))
                : (PianoLayoutHelper.LowestNote, PianoLayoutHelper.HighestNote),
            ShowEffects = options.ShowEffects,
            ShowSheetMusic = options.ShowSheetMusicInVideo,
            Particles = options.Particles,
            ParticleAmount = options.ParticleAmount,
            ShowLedStrip = options.ShowLedStrip,
            NoteShape = options.NoteShape,
            Perspective = options.Perspective,
            ShowHands = options.ShowHands,
            BackgroundImagePaths = options.BackgroundImagePaths,
            BackgroundSlideSeconds = BackgroundSlideshow.GetSlideSeconds(
                song.DurationSeconds, options.BackgroundImagePaths.Count),
            // Full-frame and keyboard-aligned footage replace the background: the frames leave it
            // transparent for ffmpeg's overlay. Keyboard-aligned also leaves out the drawn keyboard
            // so the footage's own keyboard shows where the notes land.
            TransparentBackground =
                !string.IsNullOrWhiteSpace(options.OverlayVideoPath) &&
                options.OverlayVideoLayout is OverlayVideoLayout.FullFrame or OverlayVideoLayout.KeyboardAligned,
            ShowKeyboard = !(
                !string.IsNullOrWhiteSpace(options.OverlayVideoPath) &&
                options.OverlayVideoLayout == OverlayVideoLayout.KeyboardAligned),
            WatermarkText = options.WatermarkText,
            Chords = options.ShowChordNames ? ChordDetector.Detect(song.Notes) : Array.Empty<ChordSpan>(),
            Difficulty = options.ShowDifficulty ? DifficultyRating.Compute(song.Notes) : null
        };

        var ffmpegExe = string.IsNullOrWhiteSpace(options.FfmpegPath) ? "ffmpeg" : options.FfmpegPath;

        int titleFrameCount = options.ShowTitleCard
            ? Math.Max(0, (int)Math.Round(options.TitleDurationSeconds * options.Fps))
            : 0;
        int noteFrameCount = Math.Max(1, (int)Math.Ceiling((song.DurationSeconds + extraSeconds) * options.Fps));

        var encoder = VideoEncoders.Select(ffmpegExe, options.VideoEncoder);
        var errorMessage = await RenderVideoWithEncoderAsync(
            renderer, song, outputPath, audioPath, ffmpegExe, encoder, titleFrameCount, noteFrameCount,
            fileIndex, totalFiles, options, progress, cancellationToken, trimAudioToClip);

        if (errorMessage != null && encoder != VideoEncoders.LibX264)
        {
            // The hardware encoder could not start or stopped mid-way (driver, GPU memory...):
            // render again with the software encoder so the export still succeeds.
            TryDelete(outputPath);
            errorMessage = await RenderVideoWithEncoderAsync(
                renderer, song, outputPath, audioPath, ffmpegExe, VideoEncoders.LibX264, titleFrameCount, noteFrameCount,
                fileIndex, totalFiles, options, progress, cancellationToken, trimAudioToClip);
        }

        return errorMessage;
    }

    private static async Task<string?> RenderVideoWithEncoderAsync(
        FrameRenderer renderer,
        MidiSong song,
        string outputPath,
        string? audioPath,
        string ffmpegExe,
        string encoder,
        int titleFrameCount,
        int noteFrameCount,
        int fileIndex,
        int totalFiles,
        BatchRenderOptions options,
        IProgress<BatchRenderProgress> progress,
        CancellationToken cancellationToken,
        bool trimAudioToClip)
    {
        var outputFolder = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputFolder))
            Directory.CreateDirectory(outputFolder);

        int totalFrames = titleFrameCount + noteFrameCount;

        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var arg in BuildFfmpegArguments(options, outputPath, audioPath, titleFrameCount, trimAudioToClip, encoder))
            psi.ArgumentList.Add(arg);

        Process process;
        try
        {
            process = Process.Start(psi)
                ?? throw new InvalidOperationException(FfmpegMissingMessage);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException(FfmpegMissingMessage, ex);
        }

        using var _ = process;

        // Drain stderr so ffmpeg doesn't block on a full pipe buffer, and keep it for error messages.
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        var stopwatch = Stopwatch.StartNew();
        void Report(int framesDone)
        {
            double fraction = framesDone / (double)totalFrames;
            progress.Report(new BatchRenderProgress
            {
                FileName = song.FileName,
                FileIndex = fileIndex,
                TotalFiles = totalFiles,
                FractionComplete = fraction,
                IsFileComplete = false,
                EstimatedSecondsRemaining = EstimateSecondsRemaining(stopwatch.Elapsed.TotalSeconds, fraction)
            });
        }

        bool ffmpegClosedEarly = false;
        try
        {
            using var stdin = process.StandardInput.BaseStream;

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
                        Report(frame + 1);
                }
            }

            for (int frame = 0; frame < noteFrameCount; frame++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                double t = frame / (double)options.Fps;
                byte[] pixels = renderer.RenderFrame(song.Notes, t);
                await stdin.WriteAsync(pixels, cancellationToken);

                if (frame % 5 == 0 || frame == noteFrameCount - 1)
                    Report(titleFrameCount + frame + 1);
            }
        }
        catch (OperationCanceledException)
        {
            // Stop ffmpeg and remove the half-written file so a cancelled export leaves nothing behind.
            TryKill(process);
            await WaitQuietlyAsync(process);
            TryDelete(outputPath);
            throw;
        }
        catch (IOException)
        {
            // ffmpeg exited while frames were still being written (bad input, codec error...).
            // Its exit code and stderr below explain why.
            ffmpegClosedEarly = true;
        }

        await process.WaitForExitAsync(CancellationToken.None);
        var stderr = await stderrTask;

        string? errorMessage = null;
        if (process.ExitCode != 0 || ffmpegClosedEarly)
        {
            var detail = LastMeaningfulLine(stderr);
            errorMessage = $"ffmpeg exited with code {process.ExitCode}" +
                           (string.IsNullOrEmpty(detail) ? string.Empty : $": {detail}");
        }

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

    private const string FfmpegMissingMessage =
        "Could not start ffmpeg. Check that it is installed and on PATH, or set BatchRenderOptions.FfmpegPath.";

    /// <summary>Linear time-left estimate; null until there is enough progress to be meaningful.</summary>
    public static double? EstimateSecondsRemaining(double elapsedSeconds, double fractionComplete)
    {
        if (fractionComplete < 0.01 || elapsedSeconds < 1.0)
            return null;
        if (fractionComplete >= 1.0)
            return 0;

        return elapsedSeconds * (1.0 - fractionComplete) / fractionComplete;
    }

    private static string? LastMeaningfulLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .LastOrDefault(line => line.Length > 0);

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    private static async Task WaitQuietlyAsync(Process process)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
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

    /// <summary>
    /// ffmpeg arguments. <paramref name="trimAudioToClip"/> trims the audio input to the clip: true
    /// for a recording (which still starts at the song start), false for synthesized audio that
    /// was already rendered from the clipped notes. The source-video overlay is always trimmed.
    /// </summary>
    public static IReadOnlyList<string> BuildFfmpegArguments(
        BatchRenderOptions options,
        string outputPath,
        string? audioPath,
        int titleFrameCount,
        bool trimAudioToClip = false,
        string? encoder = null)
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
        bool hasOverlay = !string.IsNullOrWhiteSpace(options.OverlayVideoPath);
        int nextInput = 1;
        int audioInput = -1;
        int overlayInput = -1;

        bool clip = options.ClipLengthSeconds > 0;
        if (hasAudio)
        {
            if (clip && trimAudioToClip)
                args.AddRange(new[] { "-ss", Fmt(options.ClipStartSeconds), "-t", Fmt(options.ClipLengthSeconds) });
            args.AddRange(new[] { "-i", audioPath! });
            audioInput = nextInput++;
        }

        if (hasOverlay)
        {
            if (clip)
                args.AddRange(new[] { "-ss", Fmt(options.ClipStartSeconds), "-t", Fmt(options.ClipLengthSeconds) });
            args.AddRange(new[] { "-i", options.OverlayVideoPath! });
            overlayInput = nextInput++;
        }

        // The title card holds the notes back; delay the soundtrack and source video by the same amount.
        double delaySeconds = titleFrameCount / (double)options.Fps;
        long delayMs = (long)Math.Round(delaySeconds * 1000.0);

        if (hasOverlay)
        {
            args.AddRange(new[] { "-filter_complex", BuildOverlayFilter(options, overlayInput, delaySeconds) });
            args.AddRange(new[] { "-map", "[outv]" });
        }
        else
        {
            args.AddRange(new[] { "-map", "0:v:0" });
        }

        if (hasAudio)
        {
            args.AddRange(new[] { "-map", $"{audioInput}:a:0" });
            var audioFilters = new List<string>();
            if (delayMs > 0)
                audioFilters.Add($"adelay={delayMs}:all=1");
            if (options.NormalizeLoudness)
                audioFilters.Add(LoudnessFilter);
            if (audioFilters.Count > 0)
                args.AddRange(new[] { "-af", string.Join(",", audioFilters) });

            // 320 kbps AAC at 48 kHz (YouTube's native rate): keeps piano attacks and quiet
            // decays clean through YouTube's own re-encode, unlike the old 192 kbps.
            args.AddRange(new[] { "-c:a", "aac", "-b:a", AudioBitrate, "-ar", AudioSampleRate, "-shortest" });
        }
        else
        {
            args.Add("-an");
        }

        // VideoEncoder "auto" lands on libx264 here; the render probes for a working hardware
        // encoder and passes it in as encoder.
        var videoEncoder = string.IsNullOrWhiteSpace(encoder) ? options.VideoEncoder : encoder;
        args.AddRange(VideoEncoders.GetEncoderArguments(
            videoEncoder,
            options.Crf,
            string.IsNullOrWhiteSpace(options.VideoPreset) ? "medium" : options.VideoPreset));
        args.AddRange(new[] { "-pix_fmt", "yuv420p", "-movflags", "+faststart", outputPath });
        return args;
    }

    private static string Fmt(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);

    // Signed value for an ffmpeg expression: "+192", "-54" or "+0".
    private static string FmtSigned(double value) => value.ToString("+0.###;-0.###;+0", CultureInfo.InvariantCulture);

    /// <summary>
    /// Places the source video in the exported video. Picture-in-picture
    /// (<see cref="OverlayVideoLayout.PictureInPicture"/>, the default) puts it in the top-right
    /// corner above the falling notes: about a third of the width in landscape, half in portrait
    /// (Shorts), with a thin light border. <see cref="OverlayVideoLayout.FullFrame"/> shows the
    /// footage behind the notes instead (their frames are rendered with a transparent background,
    /// see <see cref="FrameRenderer.TransparentBackground"/>). <see cref="OverlayVideoLayout.KeyboardAligned"/>
    /// does the same but leaves out the drawn keyboard so the footage's own keyboard shows where the
    /// notes land; <see cref="BatchRenderOptions.OverlayVideoFit"/> turns, scales and moves the
    /// footage to line it up.
    /// <see cref="BatchRenderOptions.OverlayVideoOffsetSeconds"/> shifts the footage against the notes:
    /// a positive shift shows it later, a negative shift earlier (its head is skipped).
    /// </summary>
    public static string BuildOverlayFilter(BatchRenderOptions options, int overlayInput, double delaySeconds)
    {
        double shiftSeconds = delaySeconds + options.OverlayVideoOffsetSeconds;
        if (options.OverlayVideoLayout == OverlayVideoLayout.FullFrame)
            return BuildFootageBehindNotesFilter(options, overlayInput, shiftSeconds, fit: null);
        if (options.OverlayVideoLayout == OverlayVideoLayout.KeyboardAligned)
            return BuildFootageBehindNotesFilter(options, overlayInput, shiftSeconds, options.OverlayVideoFit);

        var (pipWidth, margin, border) = GetOverlayLayout(options.Width, options.Height);
        var shift = Math.Abs(shiftSeconds).ToString("0.###", CultureInfo.InvariantCulture);
        // Positive shift: "+3/TB" (later). Negative shift: "-2/TB" (earlier; frames before the start are dropped).
        var shiftExpression = shiftSeconds >= 0 ? $"+{shift}" : $"-{shift}";

        var pip =
            $"[{overlayInput}:v]scale={pipWidth}:-2," +
            $"pad=iw+{2 * border}:ih+{2 * border}:{border}:{border}:color=white@0.85," +
            $"setpts=PTS-STARTPTS{shiftExpression}/TB[pip]";

        var overlay = $"[0:v][pip]overlay=W-w-{margin}:{margin}:eof_action=pass";
        if (shiftSeconds > 1e-9)
            overlay += $":enable='gte(t,{shift})'";

        return $"{pip};{overlay}[outv]";
    }

    // Full-frame footage is darkened this much so the notes stay readable on any video.
    private const string FullFrameDim = "rr=0.68:gg=0.68:bb=0.68";

    // Flat fill shown before and after the footage (the dark gradient's shade), so the frame never flashes black.
    private const string FullFrameFill = "0x121019";

    /// <summary>
    /// Full-frame and keyboard-aligned layouts: the footage is scaled and cropped to cover the
    /// whole frame, darkened, and put behind the notes. The notes' frames arrive with a transparent
    /// background (premultiplied alpha), so they are overlaid on the footage. Before the footage
    /// starts (positive shift, title-card delay) a dark fill shows; after it ends its last frame is
    /// held to the end of the video (the overlay repeats the last frame of its secondary input).
    /// With a <paramref name="fit"/> the footage is turned, scaled and moved behind the notes: the
    /// spots it no longer covers show the fill.
    /// </summary>
    private static string BuildFootageBehindNotesFilter(
        BatchRenderOptions options, int overlayInput, double shiftSeconds, OverlayVideoFit? fit)
    {
        var size = $"{options.Width}x{options.Height}";
        var fps = options.Fps.ToString(CultureInfo.InvariantCulture);

        string timing;
        var enable = string.Empty;
        if (shiftSeconds > 1e-9)
        {
            // Positive shift: "+3/TB" starts the footage later; it is shown from that moment on.
            var shift = Fmt(shiftSeconds);
            timing = $"setpts=PTS-STARTPTS+{shift}/TB";
            enable = $":enable='gte(t,{shift})'";
        }
        else if (shiftSeconds < -1e-9)
        {
            // Negative shift: skip the head of the footage instead of moving it before the start
            // (negative timestamps would add a frame to the output).
            timing = $"trim=start={Fmt(-shiftSeconds)},setpts=PTS-STARTPTS";
        }
        else
        {
            timing = "setpts=PTS-STARTPTS";
        }

        var footage = new StringBuilder();
        footage.Append($"[{overlayInput}:v]scale={size}:force_original_aspect_ratio=increase,crop={options.Width}:{options.Height},fps={fps}," +
                       $"colorchannelmixer={FullFrameDim}");

        var placement = "0:0";
        if (fit is { } f && !f.IsIdentity)
        {
            bool rotate = Math.Abs(f.RotationDegrees) > 1e-9;
            bool zoom = Math.Abs(f.Scale - 1) > 1e-9;
            if (rotate || zoom)
                // RGBA so the frame can grow past the canvas (or shrink inside it) with transparent
                // corners instead of opaque ones; the overlay's format=rgb converts it back.
                footage.Append(",format=rgba");
            if (rotate)
            {
                // Turn about the centre; the frame grows to the rotated bounding box.
                var angle = (f.RotationDegrees * Math.PI / 180.0).ToString("0.######", CultureInfo.InvariantCulture);
                footage.Append($",rotate={angle}:ow=rotw({angle}):oh=roth({angle}):fillcolor=none");
            }
            if (zoom)
            {
                var scale = f.Scale.ToString("0.####", CultureInfo.InvariantCulture);
                footage.Append($",scale=iw*{scale}:ih*{scale}");
            }

            // Centre the footage on the frame, then move it by the offsets (percent -> pixels).
            var dx = f.OffsetXPercent / 100.0 * options.Width;
            var dy = f.OffsetYPercent / 100.0 * options.Height;
            placement = $"x=(main_w-overlay_w)/2{FmtSigned(dx)}:y=(main_h-overlay_h)/2{FmtSigned(dy)}";
        }

        footage.Append($",{timing}[foot]");

        // The RGB overlay keeps the footage's colour range; without it the round trip through the
        // notes' RGB frames would wash it out.
        return footage +
               $";color=c={FullFrameFill}:s={size}:r={fps}[fill]" +
               $";[fill][foot]overlay={placement}:format=rgb{enable}[footOnFill]" +
               $";[footOnFill]format=yuv420p,setparams=range=tv[bg]" +
               $";[0:v]setparams=alpha_mode=premultiplied[notes]" +
               $";[bg][notes]overlay=0:0:format=rgb:alpha=premultiplied:shortest=1[outv]";
    }

    public static (int PipWidth, int Margin, int Border) GetOverlayLayout(int width, int height)
    {
        double fraction = width >= height ? 0.32 : 0.5;
        int pipWidth = (int)Math.Round(width * fraction / 2.0) * 2; // even, as yuv420p needs
        int margin = Math.Max(8, (int)Math.Round(Math.Min(width, height) * 0.025));
        int border = Math.Max(2, (int)Math.Round(pipWidth * 0.006));
        return (pipWidth, margin, border);
    }
}
