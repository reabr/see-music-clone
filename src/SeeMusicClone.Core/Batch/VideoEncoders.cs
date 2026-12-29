using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace SeeMusicClone.Core.Batch;

/// <summary>
/// H.264 video encoders for ffmpeg. "auto" picks a working hardware encoder (NVIDIA NVENC,
/// Intel Quick Sync, AMD AMF) and falls back to the software encoder (libx264), which always works.
/// </summary>
public static class VideoEncoders
{
    public const string Auto = "auto";
    public const string LibX264 = "libx264";
    public const string Nvenc = "h264_nvenc";
    public const string Qsv = "h264_qsv";
    public const string Amf = "h264_amf";

    /// <summary>Hardware encoders tried, in order, when the choice is <see cref="Auto"/>.</summary>
    public static IReadOnlyList<string> HardwareCandidates { get; } = [Nvenc, Qsv, Amf];

    private static readonly ConcurrentDictionary<string, string> AutoCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The encoder for this run: the explicit choice, or for auto the first hardware encoder that
    /// starts on this machine, else libx264. The probe result is cached for the process lifetime.
    /// </summary>
    public static string Select(string ffmpegExe, string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested) && !requested.Equals(Auto, StringComparison.OrdinalIgnoreCase))
            return requested;

        return AutoCache.GetOrAdd(ffmpegExe, exe =>
        {
            foreach (var candidate in HardwareCandidates)
            {
                if (Probe(exe, candidate))
                    return candidate;
            }

            return LibX264;
        });
    }

    /// <summary>
    /// Encoder and quality arguments for ffmpeg. "auto" here means software: probing happens in
    /// <see cref="Select"/>, so pure argument building stays deterministic.
    /// </summary>
    public static IReadOnlyList<string> GetEncoderArguments(string? encoder, int crf, string preset)
    {
        var quality = Math.Clamp(crf, 0, 51).ToString(CultureInfo.InvariantCulture);
        return encoder switch
        {
            Nvenc => ["-c:v", Nvenc, "-preset", NvencPreset(preset), "-rc", "vbr", "-cq", quality, "-b:v", "0"],
            Qsv => ["-c:v", Qsv, "-preset", preset, "-global_quality", quality],
            Amf => ["-c:v", Amf, "-quality", AmfQuality(preset), "-rc", "cqp", "-qp_i", quality, "-qp_p", quality],
            _ => ["-c:v", LibX264, "-preset", preset, "-crf", quality]
        };
    }

    private static string NvencPreset(string preset) => preset switch
    {
        "ultrafast" or "superfast" or "veryfast" => "p1",
        "faster" or "fast" => "p2",
        "medium" => "p4",
        "slow" => "p5",
        "slower" => "p6",
        "veryslow" or "placebo" => "p7",
        _ => "p4"
    };

    private static string AmfQuality(string preset) => preset switch
    {
        "ultrafast" or "superfast" or "veryfast" or "faster" or "fast" => "speed",
        "medium" => "balanced",
        _ => "quality"
    };

    /// <summary>
    /// Encodes a few tiny black frames to see whether the encoder actually starts on this machine.
    /// A driver or GPU that cannot encode makes ffmpeg exit with an error, so the exit code tells.
    /// </summary>
    public static bool Probe(string ffmpegExe, string encoder)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffmpegExe,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in new[]
                     {
                         "-hide_banner", "-loglevel", "error",
                         "-f", "lavfi", "-i", "color=c=black:s=256x144:r=30:d=0.2",
                         "-frames:v", "5", "-c:v", encoder, "-pix_fmt", "yuv420p", "-f", "null", "-"
                     })
            {
                psi.ArgumentList.Add(arg);
            }

            using var process = Process.Start(psi);
            if (process == null)
                return false;

            _ = process.StandardError.ReadToEndAsync();
            _ = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(20000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                    // The probe process is already gone.
                }

                return false;
            }

            return process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
