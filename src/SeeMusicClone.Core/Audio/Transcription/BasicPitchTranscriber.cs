using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Audio.Transcription;

/// <summary>
/// Polyphonic audio-to-notes transcription using the embedded Basic Pitch model.
/// Unlike the YIN engine this reports simultaneous notes, so piano chords survive.
/// </summary>
public sealed class BasicPitchTranscriber : ITranscriptionEngine, IDisposable
{
    private const double DecodeProgressShare = 0.05;
    private const double InferenceProgressShare = 0.9;

    private readonly object _modelLock = new();
    private BasicPitchOptions _options;

    private BasicPitchModel? _model;
    private bool _isDisposed;

    public BasicPitchTranscriber(BasicPitchOptions? options = null)
    {
        _options = options ?? new BasicPitchOptions();
        _options.Validate();
    }

    /// <summary>
    /// Tuning knobs for the next <see cref="Transcribe"/> call. Settable independently of the
    /// cached ONNX session (<see cref="GetModel"/>) so callers can retune per file without paying
    /// model-construction cost again.
    /// </summary>
    public BasicPitchOptions Options
    {
        get => _options;
        set
        {
            value.Validate();
            _options = value;
        }
    }

    public string DisplayName => "Piano (polyphonic)";

    public bool SupportsPolyphony => true;

    public MidiSong Transcribe(
        string filePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);

        var audio = MonoAudioLoader.Load(filePath, BasicPitchModel.SampleRate, cancellationToken);
        progress?.Report(DecodeProgressShare);

        var model = GetModel();
        var inferenceProgress = progress == null
            ? null
            : new Progress<double>(value => progress.Report(
                DecodeProgressShare + value * InferenceProgressShare));

        var (onsets, frames) = model.Run(
            audio.Samples, _options.BatchSize, inferenceProgress, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        var notes = BasicPitchNoteBuilder.Build(
            onsets, frames, _options, BasicPitchModel.FrameDurationSeconds);

        progress?.Report(1.0);

        return new MidiSong
        {
            FilePath = filePath,
            Notes = notes,
            // The decoded buffer is the resampled length; the source duration is what playback uses.
            DurationSeconds = audio.SourceDurationSeconds > 0 ? audio.SourceDurationSeconds : audio.DurationSeconds,
            SourceType = SongSourceType.Audio
        };
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;

        lock (_modelLock)
        {
            _model?.Dispose();
            _model = null;
        }
    }

    /// <summary>
    /// The ONNX session is built on first use and then reused: creating it costs far more than
    /// running it, and batch transcription would otherwise pay that cost per file.
    /// </summary>
    private BasicPitchModel GetModel()
    {
        lock (_modelLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _model ??= new BasicPitchModel();
        }
    }
}
