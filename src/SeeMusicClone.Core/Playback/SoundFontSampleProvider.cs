using System.Collections.Concurrent;
using System.Diagnostics;
using MeltySynth;
using NAudio.Wave;
using SeeMusicClone.Core.Audio;

namespace SeeMusicClone.Core.Playback;

/// <summary>
/// Endless audio stream that plays queued MIDI messages with a SoundFont. Messages arrive on the
/// MIDI playback thread and are rendered on the audio thread. The audio device asks for sound in
/// chunks of tens of milliseconds, so each message is time-stamped and placed at its own position
/// inside the chunk; otherwise the rhythm would wobble by up to a whole chunk.
/// </summary>
internal sealed class SoundFontSampleProvider : ISampleProvider
{
    /// <summary>Delay added to every message; must exceed one device chunk to keep timing even.</summary>
    public const double SchedulingDelaySeconds = 0.04;

    // The device fills all its buffers at once when it starts, so the first chunks say nothing
    // about its steady rhythm: follow the clock exactly for these, then smoothly.
    private const int SettlingReads = 8;
    private const double ClockSmoothing = 0.05;
    private const double MaximumClockErrorSeconds = 0.1;

    // Live sound cannot be normalised like an export (the song's peak is not known yet), so loud
    // chords are turned down as they come and the level recovers over about half a second.
    private const float LimiterCeiling = 0.95f;
    private const float LimiterReleaseSeconds = 0.5f;

    // Piano SoundFonts are quiet at MeltySynth's default of 0.5 (a normal note peaks near 0.1).
    // Exports are normalised afterwards; live sound starts louder and leans on the limiter.
    private const float MasterVolume = 1f;

    private readonly record struct Message(double Time, int Channel, int Command, int Data1, int Data2);

    private readonly Synthesizer _synthesizer;
    private readonly ReverbSend _reverbSend = new();
    private readonly ConcurrentQueue<Message> _messages = new();
    private readonly Func<double> _clock;
    private readonly float _limiterRelease;
    private float[] _left = [];
    private float[] _right = [];
    private float _limiterGain = 1f;
    private long _renderedFrames;
    private double _clockOffset; // clock seconds minus stream seconds
    private int _reads;

    public SoundFontSampleProvider(SoundFont soundFont, Func<double>? clock = null)
    {
        var settings = new SynthesizerSettings(MidiAudioRenderer.SampleRate)
        {
            MaximumPolyphony = MidiAudioRenderer.MaximumPolyphony
        };
        _synthesizer = new Synthesizer(soundFont, settings) { MasterVolume = MasterVolume };
        _clock = clock ?? (() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        _limiterRelease = 1f / (LimiterReleaseSeconds * MidiAudioRenderer.SampleRate);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(MidiAudioRenderer.SampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>Queues a MIDI message to sound now (plus the fixed delay). Safe from any thread.</summary>
    public void Send(int channel, int command, int data1, int data2) =>
        _messages.Enqueue(new Message(_clock(), channel, command, data1, data2));

    public int Read(float[] buffer, int offset, int count)
    {
        int frames = count / 2;
        if (_left.Length < frames)
        {
            _left = new float[frames];
            _right = new float[frames];
        }

        UpdateClock();

        int position = 0;
        while (_messages.TryPeek(out var message))
        {
            double streamTime = message.Time - _clockOffset + SchedulingDelaySeconds;
            long due = (long)Math.Round(streamTime * WaveFormat.SampleRate) - _renderedFrames;
            if (due >= frames) break;

            if (due > position)
            {
                Render(position, (int)due - position);
                position = (int)due;
            }

            _messages.TryDequeue(out _);
            _reverbSend.Process(_synthesizer, message.Channel, message.Command, message.Data1, message.Data2);
        }

        Render(position, frames - position);
        _renderedFrames += frames;
        WriteLimited(buffer, offset, frames);
        return frames * 2;
    }

    /// <summary>Follows the slow drift between the sound card's clock and the system clock.</summary>
    private void UpdateClock()
    {
        double measured = _clock() - _renderedFrames / (double)WaveFormat.SampleRate;
        double error = measured - _clockOffset;
        if (_reads < SettlingReads || Math.Abs(error) > MaximumClockErrorSeconds)
            _clockOffset = measured;
        else
            _clockOffset += error * ClockSmoothing;

        if (_reads < SettlingReads) _reads++;
    }

    private void Render(int start, int length)
    {
        if (length > 0)
            _synthesizer.Render(_left.AsSpan(start, length), _right.AsSpan(start, length));
    }

    private void WriteLimited(float[] buffer, int offset, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            float peak = Math.Max(Math.Abs(_left[i]), Math.Abs(_right[i]));
            _limiterGain = Math.Min(1f, _limiterGain + _limiterRelease);
            if (peak * _limiterGain > LimiterCeiling)
                _limiterGain = LimiterCeiling / peak;

            buffer[offset + i * 2] = _left[i] * _limiterGain;
            buffer[offset + i * 2 + 1] = _right[i] * _limiterGain;
        }
    }
}
