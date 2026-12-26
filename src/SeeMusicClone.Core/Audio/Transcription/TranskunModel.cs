using Microsoft.ML.OnnxRuntime;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// The two ONNX halves of Transkun V2 (MIT licence, github.com/Yujia-Yan/Transkun), exported by
/// tools/export-transkun-onnx.py. The backbone turns one 16 s segment of framed audio into an
/// interval score for every (begin frame, end frame) pair of every pitch track, plus per-frame
/// features; the heads turn the features of a decoded note into its velocity and fine timing.
/// </summary>
public sealed class TranskunModel : IDisposable
{
    public const int SampleRate = 44100;
    public const int HopSize = 1024;
    public const int WindowSize = 4096;

    /// <summary>Samples in one segment: 16 s.</summary>
    public const int SegmentSamples = 16 * SampleRate;

    /// <summary>Frames per segment, as Transkun's makeFrame produces them: ceil(705600 / 1024) + 1.</summary>
    public const int SegmentFrames = (SegmentSamples + HopSize - 1) / HopSize + 1;

    /// <summary>Feature size per frame and track.</summary>
    public const int ContextSize = 256;

    /// <summary>Input size of the heads: begin features, end features and their product.</summary>
    public const int HeadInputSize = 3 * ContextSize;

    public const int VelocityClasses = 128;

    /// <summary>
    /// Event tracks in model order: two pedal tracks (sustain 64, soft 67, stored negated) then the
    /// 88 piano keys, MIDI 21-108.
    /// </summary>
    public static readonly int[] TrackPitches = new[] { -64, -67 }.Concat(Enumerable.Range(21, 88)).ToArray();

    public static int TrackCount => TrackPitches.Length;

    public const string BackboneFileName = "transkun_backbone.onnx";
    public const string HeadsFileName = "transkun_heads.onnx";

    private readonly InferenceSession _backbone;
    private readonly InferenceSession _heads;

    public TranskunModel(string? modelFolder = null, bool useDirectMl = true)
    {
        modelFolder ??= DefaultModelFolder;
        var backbonePath = Path.Combine(modelFolder, BackboneFileName);
        var headsPath = Path.Combine(modelFolder, HeadsFileName);
        if (!File.Exists(backbonePath) || !File.Exists(headsPath))
            throw new FileNotFoundException(
                $"The Transkun model files are missing from {modelFolder}. Reinstall the app.", backbonePath);

        if (useDirectMl)
        {
            try
            {
                (_backbone, _heads) = CreateSessions(backbonePath, headsPath, useGpu: true);
                IsUsingDirectMl = true;
                return;
            }
            catch
            {
                // No compatible GPU, an old driver or a GPU op that fails to initialise: run on the CPU.
            }
        }

        (_backbone, _heads) = CreateSessions(backbonePath, headsPath, useGpu: false);
    }

    /// <summary>True when the sessions were created on the DirectML (GPU) execution provider.</summary>
    public bool IsUsingDirectMl { get; }

    private static (InferenceSession Backbone, InferenceSession Heads) CreateSessions(
        string backbonePath, string headsPath, bool useGpu)
    {
        using var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        if (useGpu)
        {
            // Both providers are needed: without the CPU provider an op DirectML does not handle
            // (Softmax, scalar broadcasts, DFT) fails session creation instead of falling back.
            options.AppendExecutionProvider_CPU(1);
            options.AppendExecutionProvider_DML(0);
        }

        var backbone = new InferenceSession(backbonePath, options);
        try
        {
            return (backbone, new InferenceSession(headsPath, options));
        }
        catch
        {
            backbone.Dispose();
            throw;
        }
    }

    /// <summary>Models ship next to the app in Models\.</summary>
    public static string DefaultModelFolder => Path.Combine(AppContext.BaseDirectory, "Models");

    /// <summary>
    /// Runs the backbone on one segment.
    /// <paramref name="frames"/>: [SegmentFrames, WindowSize] mono frames.
    /// <paramref name="score"/>: receives [track, end frame, begin frame], TrackCount * SegmentFrames².
    /// <paramref name="context"/>: receives [track, frame, ContextSize].
    /// </summary>
    public void RunBackbone(float[] frames, float[] score, float[] context)
    {
        if (frames.Length != SegmentFrames * WindowSize) throw new ArgumentException("Wrong frame buffer size.", nameof(frames));
        if (score.Length != TrackCount * SegmentFrames * SegmentFrames) throw new ArgumentException("Wrong score buffer size.", nameof(score));
        if (context.Length != TrackCount * SegmentFrames * ContextSize) throw new ArgumentException("Wrong context buffer size.", nameof(context));

        // Outputs are written straight into the caller's (reused) arrays: the score alone is 172 MB.
        using var input = OrtValue.CreateTensorValueFromMemory(frames, new long[] { 1, 1, SegmentFrames, WindowSize });
        using var scoreValue = OrtValue.CreateTensorValueFromMemory(score, new long[] { TrackCount, SegmentFrames, SegmentFrames });
        using var contextValue = OrtValue.CreateTensorValueFromMemory(context, new long[] { TrackCount, SegmentFrames, ContextSize });
        using var runOptions = new RunOptions();
        _backbone.Run(runOptions, new[] { "frames" }, new[] { input }, new[] { "score", "ctx" }, new[] { scoreValue, contextValue });
    }

    /// <summary>
    /// Runs the heads on <paramref name="count"/> notes.
    /// <paramref name="features"/>: [count, HeadInputSize]. Returns velocity logits [count, 128] and
    /// timing outputs [count, 4]: onset/offset refinement logits, then onset/offset presence logits.
    /// </summary>
    public (float[] Velocity, float[] Timing) RunHeads(float[] features, int count)
    {
        var velocity = new float[count * VelocityClasses];
        var timing = new float[count * 4];
        if (count == 0) return (velocity, timing);

        using var input = OrtValue.CreateTensorValueFromMemory(features, new long[] { count, HeadInputSize });
        using var velocityValue = OrtValue.CreateTensorValueFromMemory(velocity, new long[] { count, VelocityClasses });
        using var timingValue = OrtValue.CreateTensorValueFromMemory(timing, new long[] { count, 4 });
        using var runOptions = new RunOptions();
        _heads.Run(runOptions, new[] { "features" }, new[] { input }, new[] { "velocity", "offsets" }, new[] { velocityValue, timingValue });
        return (velocity, timing);
    }

    public void Dispose()
    {
        _backbone.Dispose();
        _heads.Dispose();
    }
}
