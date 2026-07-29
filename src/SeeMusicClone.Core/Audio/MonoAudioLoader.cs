using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SeeMusicClone.Core.Audio;

/// <summary>
/// Decodes any supported audio file into a single mono float buffer at a requested sample rate.
/// The neural transcription model expects 22050 Hz mono, which almost never matches the source file.
/// </summary>
public static class MonoAudioLoader
{
    public static MonoAudioBuffer Load(
        string filePath,
        int targetSampleRate,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetSampleRate);

        using var reader = new AudioFileReader(filePath);
        var sourceDurationSeconds = reader.TotalTime.TotalSeconds;

        ISampleProvider provider = reader.WaveFormat.Channels == 1
            ? reader
            : new MonoDownmixSampleProvider(reader);

        if (provider.WaveFormat.SampleRate != targetSampleRate)
            provider = new WdlResamplingSampleProvider(provider, targetSampleRate);

        // Pre-size to the expected length so long files do not repeatedly double a huge array.
        var expectedSamples = (int)Math.Min(
            int.MaxValue,
            Math.Max(1024, (long)Math.Ceiling(sourceDurationSeconds * targetSampleRate) + targetSampleRate));

        var samples = new float[expectedSamples];
        var totalRead = 0;
        var readBuffer = new float[targetSampleRate];

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var read = provider.Read(readBuffer, 0, readBuffer.Length);
            if (read == 0)
                break;

            if (totalRead + read > samples.Length)
                Array.Resize(ref samples, Math.Max(samples.Length * 2, totalRead + read));

            Array.Copy(readBuffer, 0, samples, totalRead, read);
            totalRead += read;
        }

        if (totalRead != samples.Length)
            Array.Resize(ref samples, totalRead);

        return new MonoAudioBuffer(samples, targetSampleRate, sourceDurationSeconds);
    }

    private sealed class MonoDownmixSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly int _sourceChannels;
        private float[] _interleaved = Array.Empty<float>();

        public MonoDownmixSampleProvider(ISampleProvider source)
        {
            _source = source;
            _sourceChannels = source.WaveFormat.Channels;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count)
        {
            var required = count * _sourceChannels;
            if (_interleaved.Length < required)
                _interleaved = new float[required];

            var valuesRead = _source.Read(_interleaved, 0, required);
            var framesRead = valuesRead / _sourceChannels;

            for (var frame = 0; frame < framesRead; frame++)
            {
                var sum = 0.0f;
                var sourceOffset = frame * _sourceChannels;
                for (var channel = 0; channel < _sourceChannels; channel++)
                    sum += _interleaved[sourceOffset + channel];

                buffer[offset + frame] = sum / _sourceChannels;
            }

            return framesRead;
        }
    }
}

/// <summary>Decoded mono audio plus the sample rate it was resampled to.</summary>
public sealed record MonoAudioBuffer(float[] Samples, int SampleRate, double SourceDurationSeconds)
{
    public double DurationSeconds => SampleRate <= 0 ? 0 : (double)Samples.Length / SampleRate;
}
