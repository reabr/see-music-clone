using MeltySynth;
using NAudio.Wave;

namespace SeeMusicClone.Core.Audio;

/// <summary>
/// Turns a MIDI file into a stereo WAV using a SoundFont (.sf2), so exported videos of MIDI songs
/// have sound. Live playback uses the same synthesizer through Playback.SoundFontOutputDevice.
/// Keeps the last loaded SoundFont, since loading a large .sf2 costs more than rendering a song.
/// </summary>
public sealed class MidiAudioRenderer
{
    // Same rate as the exported AAC track, so ffmpeg does not have to resample the piano.
    public const int SampleRate = 48000;

    // Lets sustained notes and reverb ring out after the last MIDI event.
    public const double ReleaseTailSeconds = 2.0;

    public const int MaximumPolyphony = 256;

    // Synth output level varies a lot between SoundFonts; normalise the peak to this level.
    private const float TargetPeak = 0.89f; // about -1 dBFS

    private string? _soundFontPath;
    private SoundFont? _soundFont;

    /// <summary>Renders <paramref name="midiPath"/> to <paramref name="wavPath"/> as 16-bit stereo PCM.</summary>
    public void RenderToWav(
        string midiPath,
        string soundFontPath,
        string wavPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(midiPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(soundFontPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(wavPath);

        if (!File.Exists(soundFontPath))
            throw new FileNotFoundException($"SoundFont not found: {soundFontPath}", soundFontPath);

        var soundFont = GetSoundFont(soundFontPath);
        // MeltySynth's default of 64 voices is too few for good piano SoundFonts (stereo, layered
        // samples use 2-4 voices per note): pedalled passages run out and notes get cut off.
        var settings = new SynthesizerSettings(SampleRate) { MaximumPolyphony = MaximumPolyphony };
        var synthesizer = new Synthesizer(soundFont, settings);
        var midiFile = new MeltySynth.MidiFile(midiPath);
        var sequencer = new MidiFileSequencer(synthesizer) { OnSendMessage = new ReverbSend().Process };
        sequencer.Play(midiFile, false);

        var totalSamples = (int)Math.Ceiling((midiFile.Length.TotalSeconds + ReleaseTailSeconds) * SampleRate);
        var left = new float[totalSamples];
        var right = new float[totalSamples];

        // Render in one-second blocks so cancellation stays responsive on long songs.
        for (int offset = 0; offset < totalSamples; offset += SampleRate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(SampleRate, totalSamples - offset);
            sequencer.Render(left.AsSpan(offset, count), right.AsSpan(offset, count));
        }

        float gain = ComputeNormalizingGain(left, right);
        WriteWav(wavPath, left, right, gain, cancellationToken);
    }

    /// <summary>Gain that brings the loudest sample to <see cref="TargetPeak"/>; 1 for silence.</summary>
    public static float ComputeNormalizingGain(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        float peak = 0;
        foreach (var s in left) peak = Math.Max(peak, Math.Abs(s));
        foreach (var s in right) peak = Math.Max(peak, Math.Abs(s));
        return peak < 1e-6f ? 1f : TargetPeak / peak;
    }

    private SoundFont GetSoundFont(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (_soundFont == null || !string.Equals(_soundFontPath, fullPath, StringComparison.OrdinalIgnoreCase))
        {
            _soundFont = new SoundFont(fullPath);
            _soundFontPath = fullPath;
        }

        return _soundFont;
    }

    private static void WriteWav(string wavPath, float[] left, float[] right, float gain, CancellationToken cancellationToken)
    {
        var folder = Path.GetDirectoryName(wavPath);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        using var writer = new WaveFileWriter(wavPath, new WaveFormat(SampleRate, 16, 2));
        var block = new byte[SampleRate * 4];

        for (int offset = 0; offset < left.Length; offset += SampleRate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(SampleRate, left.Length - offset);
            for (int i = 0; i < count; i++)
            {
                short l = ToPcm16(left[offset + i] * gain);
                short r = ToPcm16(right[offset + i] * gain);
                block[i * 4] = (byte)l;
                block[i * 4 + 1] = (byte)(l >> 8);
                block[i * 4 + 2] = (byte)r;
                block[i * 4 + 3] = (byte)(r >> 8);
            }

            writer.Write(block, 0, count * 4);
        }
    }

    private static short ToPcm16(float sample) =>
        (short)Math.Round(Math.Clamp(sample, -1f, 1f) * short.MaxValue);
}
