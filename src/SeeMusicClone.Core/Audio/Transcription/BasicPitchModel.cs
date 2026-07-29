using System.Reflection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Wraps the embedded Basic Pitch ONNX model (Spotify, Apache-2.0).
/// The model sees ~2 second windows of 22050 Hz mono audio and returns, per 256-sample frame,
/// an onset activation and a sustain ("frame") activation for each of the 88 piano keys.
/// </summary>
public sealed class BasicPitchModel : IDisposable
{
    /// <summary>Sample rate the model was trained at. Audio must be resampled to this.</summary>
    public const int SampleRate = 22050;

    /// <summary>Samples between consecutive model output frames, so ~11.6 ms of time resolution.</summary>
    public const int FrameHopSamples = 256;

    /// <summary>Samples the model consumes per window.</summary>
    public const int WindowSamples = 43844;

    /// <summary>Output frames the model produces per window.</summary>
    public const int WindowFrames = 172;

    /// <summary>88 piano keys, index 0 = MIDI 21 (A0).</summary>
    public const int PitchCount = 88;

    /// <summary>
    /// Frames dropped from each end of a window. The model is weakest at window edges where it
    /// lacks temporal context, so windows overlap and only the confident middle is kept.
    /// </summary>
    public const int ContextFrames = 15;

    /// <summary>
    /// Frames kept per window. Deliberately 141, not 172 - 2 * 15 = 142: 141 * 256 = 36096 samples,
    /// so successive windows advance by a whole number of frames. Keeping 142 would advance by
    /// 36164 samples = 141.27 frames and accumulate a timing drift of ~85 ms per 10 windows.
    /// </summary>
    public const int KeptFramesPerWindow = 141;

    private const int HopSamples = KeptFramesPerWindow * FrameHopSamples;
    private const int LeadingPadSamples = ContextFrames * FrameHopSamples;

    // Graph output names for the embedded nmp.onnx. Verified against the model:
    // ":2" is the sparse onset head, ":1" is the sustained frame head, ":0" is the 264-bin contour
    // head (3 bins per semitone) which the note builder does not need.
    private const string InputName = "serving_default_input_2:0";
    private const string OnsetOutputName = "StatefulPartitionedCall:2";
    private const string FrameOutputName = "StatefulPartitionedCall:1";

    private const string ResourceName = "SeeMusicClone.Core.Audio.Transcription.Assets.nmp.onnx";

    private readonly InferenceSession _session;

    public BasicPitchModel()
    {
        var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
        };

        _session = new InferenceSession(LoadEmbeddedModel(), options);

        var outputNames = _session.OutputMetadata.Keys;
        if (!outputNames.Contains(OnsetOutputName) || !outputNames.Contains(FrameOutputName))
        {
            _session.Dispose();
            throw new InvalidOperationException(
                $"Embedded Basic Pitch model does not expose the expected outputs " +
                $"'{OnsetOutputName}' and '{FrameOutputName}'.");
        }
    }

    /// <summary>Seconds represented by one output frame.</summary>
    public static double FrameDurationSeconds => (double)FrameHopSamples / SampleRate;

    /// <summary>
    /// Runs the model across the whole buffer and returns aligned onset and frame activation maps.
    /// Frame <c>k</c> of both maps starts at sample <c>k * 256</c> of <paramref name="samples"/>.
    /// </summary>
    public (PitchActivationMap Onsets, PitchActivationMap Frames) Run(
        ReadOnlyMemory<float> samples,
        int batchSize = 8,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var totalFrames = samples.Length == 0
            ? 0
            : (int)Math.Ceiling((double)samples.Length / FrameHopSamples);

        var onsets = new PitchActivationMap(totalFrames, PitchCount);
        var frames = new PitchActivationMap(totalFrames, PitchCount);
        if (totalFrames == 0)
            return (onsets, frames);

        var windowCount = (int)Math.Ceiling((double)totalFrames / KeptFramesPerWindow);
        var input = new DenseTensor<float>(new[] { batchSize, WindowSamples, 1 });
        var inputSpan = input.Buffer.Span;
        var source = samples.Span;

        for (var windowStart = 0; windowStart < windowCount; windowStart += batchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var windowsInBatch = Math.Min(batchSize, windowCount - windowStart);
            inputSpan.Clear();

            for (var slot = 0; slot < windowsInBatch; slot++)
            {
                // Window w begins LeadingPadSamples before its first kept frame, so that after
                // trimming ContextFrames the kept frames line up with original sample positions.
                var sourceStart = (windowStart + slot) * HopSamples - LeadingPadSamples;
                CopyWindow(source, sourceStart, inputSpan.Slice(slot * WindowSamples, WindowSamples));
            }

            // The batch dimension is dynamic, so a short final batch must be re-shaped rather than
            // padded with silence: silent windows would still cost inference time.
            var batchInput = windowsInBatch == batchSize
                ? input
                : SliceBatch(input, windowsInBatch);

            using var results = _session.Run(
                new[] { NamedOnnxValue.CreateFromTensor(InputName, batchInput) },
                new[] { OnsetOutputName, FrameOutputName });

            var onsetTensor = results.First(r => r.Name == OnsetOutputName).AsTensor<float>();
            var frameTensor = results.First(r => r.Name == FrameOutputName).AsTensor<float>();

            for (var slot = 0; slot < windowsInBatch; slot++)
            {
                var firstFrame = (windowStart + slot) * KeptFramesPerWindow;
                CopyKeptFrames(onsetTensor, slot, firstFrame, onsets);
                CopyKeptFrames(frameTensor, slot, firstFrame, frames);
            }

            progress?.Report(Math.Clamp((double)(windowStart + windowsInBatch) / windowCount, 0.0, 1.0));
        }

        return (onsets, frames);
    }

    public void Dispose() => _session.Dispose();

    private static void CopyWindow(ReadOnlySpan<float> source, int sourceStart, Span<float> destination)
    {
        // Regions before the start of the audio and past its end stay zero, which is the padding
        // the reference implementation uses.
        var copyStart = Math.Max(0, sourceStart);
        var copyEnd = Math.Min(source.Length, sourceStart + WindowSamples);
        if (copyEnd <= copyStart)
            return;

        source[copyStart..copyEnd].CopyTo(destination[(copyStart - sourceStart)..]);
    }

    private static void CopyKeptFrames(
        Tensor<float> tensor,
        int batchIndex,
        int firstDestinationFrame,
        PitchActivationMap destination)
    {
        for (var frame = 0; frame < KeptFramesPerWindow; frame++)
        {
            var destinationFrame = firstDestinationFrame + frame;
            if (destinationFrame >= destination.FrameCount)
                return;

            var sourceFrame = ContextFrames + frame;
            for (var pitch = 0; pitch < PitchCount; pitch++)
                destination[destinationFrame, pitch] = tensor[batchIndex, sourceFrame, pitch];
        }
    }

    private static DenseTensor<float> SliceBatch(DenseTensor<float> full, int batchCount)
    {
        var sliced = new DenseTensor<float>(new[] { batchCount, WindowSamples, 1 });
        full.Buffer.Span[..(batchCount * WindowSamples)].CopyTo(sliced.Buffer.Span);
        return sliced;
    }

    private static byte[] LoadEmbeddedModel()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded transcription model '{ResourceName}' was not found in {assembly.GetName().Name}.");

        using var buffer = new MemoryStream((int)stream.Length);
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
