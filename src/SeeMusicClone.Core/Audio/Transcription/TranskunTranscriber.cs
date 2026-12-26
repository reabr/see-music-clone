using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Piano transcription with Transkun V2 (MIT licence), a piano-specific model that is far more
/// accurate than Basic Pitch on piano: on a real solo-piano recording scored against its sheet
/// music it reached F1 0.99 versus 0.92. Runs natively: the network is ONNX (see
/// <see cref="TranskunModel"/>) and the decoding is a C# port (see <see cref="TranskunDecoder"/>)
/// of Transkun's own transcribe(), so the results match the Python package.
/// </summary>
public sealed class TranskunTranscriber : ITranscriptionEngine, IDisposable
{
    // Transkun.transcribe defaults: 16 s segments every 8 s, the first and last padded by 8 s.
    private const int PadSamples = 8 * TranskunModel.SampleRate;
    private const int StepFrames = (PadSamples + TranskunModel.HopSize - 1) / TranskunModel.HopSize; // 345
    private const int StepSamples = StepFrames * TranskunModel.HopSize;
    private const int FirstForcedStart = PadSamples / TranskunModel.HopSize; // 344
    private static readonly int LastFrameIndex = (int)Math.Round((double)TranskunModel.SegmentSamples / TranskunModel.HopSize);
    private const double FrameSeconds = (double)TranskunModel.HopSize / TranskunModel.SampleRate;

    private readonly object _modelLock = new();
    private readonly string? _modelFolder;
    private readonly bool _useDirectMl;
    private TranskunModel? _model;

    public TranskunTranscriber(string? modelFolder = null, bool useDirectMl = true)
    {
        _modelFolder = modelFolder;
        _useDirectMl = useDirectMl;
    }

    public string DisplayName => "Piano – best (Transkun)";

    /// <summary>Whether the GPU (DirectML) execution provider is requested; ignored if unavailable.</summary>
    public bool UseDirectMl => _useDirectMl;

    public bool SupportsPolyphony => true;

    public MidiSong Transcribe(string filePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var audio = MonoAudioLoader.Load(filePath, TranskunModel.SampleRate, cancellationToken);

        var events = TranscribeEvents(audio.Samples, progress, cancellationToken);
        var notes = ToNotes(events);
        progress?.Report(1.0);

        return new MidiSong
        {
            FilePath = filePath,
            Notes = notes,
            DurationSeconds = audio.SourceDurationSeconds > 0 ? audio.SourceDurationSeconds : audio.DurationSeconds,
            SourceType = SongSourceType.Audio,
            SustainPedal = ToSustainPedal(events)
        };
    }

    /// <summary>Transcribes 44.1 kHz mono samples into piano notes (pedal events are dropped).</summary>
    public IReadOnlyList<PianoNote> TranscribeSamples(float[] samples, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        return ToNotes(TranscribeEvents(samples, progress, cancellationToken));
    }

    /// <summary>The sustain pedal track (pitch -64) as pedal-down spans.</summary>
    public static IReadOnlyList<PedalSpan> ToSustainPedal(IEnumerable<TranskunEvent> events) =>
        PedalSpan.Normalize(events
            .Where(e => e.Pitch == -64)
            .Select(e => new PedalSpan(e.Start, e.End)));

    private static List<PianoNote> ToNotes(IEnumerable<TranskunEvent> events)
    {
        return events
            .Where(e => e.Pitch > 0)
            .Select(e => new PianoNote
            {
                NoteNumber = e.Pitch,
                StartTimeSeconds = e.Start,
                DurationSeconds = e.End - e.Start,
                Velocity = Math.Clamp(e.Velocity, 1, 127)
            })
            .ToList();
    }

    /// <summary>All decoded events including the pedal tracks (negative pitch), in seconds.</summary>
    public List<TranskunEvent> TranscribeEvents(float[] samples, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        lock (_modelLock)
        {
            _model ??= new TranskunModel(_modelFolder, _useDirectMl);
            // First report only once the model is loaded, so time-left estimates measure the
            // steady per-segment work and not the one-off load.
            progress?.Report(0.05);
            return Run(_model, samples, progress, cancellationToken);
        }
    }

    private static List<TranskunEvent> Run(TranskunModel model, float[] samples, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        int frames = TranskunModel.SegmentFrames;
        int tracks = TranskunModel.TrackCount;
        int paddedLength = samples.Length + 2 * PadSamples;
        int segmentCount = (paddedLength + StepSamples - 1) / StepSamples;

        var frameBuffer = new float[frames * TranskunModel.WindowSize];
        var score = new float[tracks * frames * frames];
        var context = new float[tracks * frames * TranskunModel.ContextSize];

        var forcedStart = Enumerable.Repeat(FirstForcedStart, tracks).ToArray();
        var eventsByPitch = new Dictionary<int, List<TranskunEvent>>();
        var pitchOrder = new List<int>();

        for (int segment = 0; segment < segmentCount; segment++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int begin = segment * StepSamples; // in padded coordinates

            FillFrames(samples, begin - PadSamples, frameBuffer);
            model.RunBackbone(frameBuffer, score, context);

            var intervals = new List<(int Begin, int End)>[tracks];
            Parallel.For(0, tracks, new ParallelOptions { CancellationToken = cancellationToken }, track =>
            {
                var trackScore = new ReadOnlySpan<float>(score, track * frames * frames, frames * frames);
                intervals[track] = TranskunDecoder.DecodeTrack(trackScore, frames, forcedStart[track]);
            });

            var segmentEvents = ReadOutEvents(model, intervals, context, out var lastEnds);
            for (int track = 0; track < tracks; track++)
                forcedStart[track] = Math.Max(lastEnds[track] - StepFrames, 0);

            double beginTime = (double)begin / TranskunModel.SampleRate - (double)PadSamples / TranskunModel.SampleRate;
            foreach (var e in segmentEvents)
            {
                e.Start = Math.Max(e.Start + beginTime, 0);
                e.End = Math.Max(e.End + beginTime, e.Start);
            }

            TranskunDecoder.MergeSegment(eventsByPitch, pitchOrder, segmentEvents);
            progress?.Report(0.05 + 0.93 * (segment + 1) / segmentCount);
        }

        return TranskunDecoder.Finish(eventsByPitch, pitchOrder);
    }

    /// <summary>
    /// Frames of one 16 s segment starting at <paramref name="start"/> (song samples; negative or
    /// past the end reads silence), as makeFrame does: centred frames, half a window of padding.
    /// </summary>
    private static void FillFrames(float[] samples, int start, float[] frames)
    {
        int window = TranskunModel.WindowSize;
        int segmentEnd = start + TranskunModel.SegmentSamples; // samples after this are segment padding
        for (int f = 0; f < TranskunModel.SegmentFrames; f++)
        {
            int offset = f * window;
            int first = start + f * TranskunModel.HopSize - window / 2;
            for (int i = 0; i < window; i++)
            {
                int s = first + i;
                frames[offset + i] = s >= start && s < segmentEnd && s >= 0 && s < samples.Length ? samples[s] : 0f;
            }
        }
    }

    /// <summary>Velocity and fine timing for every decoded interval (ModelTransformer.transcribeFrames).</summary>
    private static List<TranskunEvent> ReadOutEvents(TranskunModel model, List<(int Begin, int End)>[] intervals, float[] context, out int[] lastEnds)
    {
        int frames = TranskunModel.SegmentFrames;
        int size = TranskunModel.ContextSize;
        int tracks = intervals.Length;
        lastEnds = new int[tracks];

        int count = intervals.Sum(list => list.Count);
        var features = new float[count * TranskunModel.HeadInputSize];
        int row = 0;
        for (int track = 0; track < tracks; track++)
        {
            foreach (var (b, e) in intervals[track])
            {
                var a = new ReadOnlySpan<float>(context, (track * frames + b) * size, size);
                var z = new ReadOnlySpan<float>(context, (track * frames + e) * size, size);
                var dst = new Span<float>(features, row * TranskunModel.HeadInputSize, TranskunModel.HeadInputSize);
                a.CopyTo(dst);
                z.CopyTo(dst.Slice(size));
                for (int i = 0; i < size; i++) dst[2 * size + i] = a[i] * z[i];
                row++;
            }
        }

        var (velocityLogits, timing) = model.RunHeads(features, count);

        var events = new List<TranskunEvent>(count);
        int n = 0;
        for (int track = 0; track < tracks; track++)
        {
            double lastEnd = 0;
            int lastP = 0;
            foreach (var (b, e) in intervals[track])
            {
                int velocity = ArgMax(new ReadOnlySpan<float>(velocityLogits, n * TranskunModel.VelocityClasses, TranskunModel.VelocityClasses));
                double start = (b + TranskunDecoder.TimingShift(timing[n * 4])) * FrameSeconds;
                double end = (e + TranskunDecoder.TimingShift(timing[n * 4 + 1])) * FrameSeconds;
                bool hasOnset = b > 0 || timing[n * 4 + 2] > 0;
                bool hasOffset = e < LastFrameIndex || timing[n * 4 + 3] > 0;

                start = Math.Max(start, lastEnd);
                end = Math.Max(end, start + 1e-8);
                lastEnd = end;

                events.Add(new TranskunEvent
                {
                    Start = start,
                    End = end,
                    Pitch = TranskunModel.TrackPitches[track],
                    Velocity = velocity,
                    HasOnset = hasOnset,
                    HasOffset = hasOffset
                });

                if (hasOffset) lastP = e;
                n++;
            }

            lastEnds[track] = lastP;
        }

        return events.OrderBy(x => x.Start).ThenBy(x => x.End).ThenBy(x => x.Pitch).ToList();
    }

    private static int ArgMax(ReadOnlySpan<float> values)
    {
        int best = 0;
        for (int i = 1; i < values.Length; i++)
            if (values[i] > values[best]) best = i;
        return best;
    }

    public void Dispose()
    {
        lock (_modelLock)
        {
            _model?.Dispose();
            _model = null;
        }
    }
}
