using MeltySynth;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;
using NAudio.Wave;

namespace SeeMusicClone.Core.Playback;

/// <summary>
/// MIDI output that plays through a SoundFont instead of the Windows synth, so live playback has
/// the same piano as exported videos.
/// </summary>
internal sealed class SoundFontOutputDevice : IOutputDevice
{
    // Together with the scheduling delay this is close to the Windows synth's own latency, which
    // the app's default audio sync offset is tuned for.
    private const int LatencyMilliseconds = 100;

    private readonly SoundFontSampleProvider _provider;
    private readonly WaveOutEvent _output;

    public SoundFontOutputDevice(SoundFont soundFont)
    {
        _provider = new SoundFontSampleProvider(soundFont);
        _output = new WaveOutEvent { DesiredLatency = LatencyMilliseconds, NumberOfBuffers = 3 };
        try
        {
            _output.Init(_provider);
            _output.Play();
        }
        catch
        {
            _output.Dispose();
            throw;
        }
    }

    public event EventHandler<MidiEventSentEventArgs>? EventSent;

    public void PrepareForEventsSending()
    {
    }

    public void SendEvent(MidiEvent midiEvent)
    {
        if (TryGetMessage(midiEvent, out var m))
            _provider.Send(m.Channel, m.Command, m.Data1, m.Data2);

        EventSent?.Invoke(this, new MidiEventSentEventArgs(midiEvent));
    }

    public void Dispose() => _output.Dispose();

    /// <summary>Raw MIDI message for the events the synthesizer understands; false for the rest.</summary>
    internal static bool TryGetMessage(MidiEvent midiEvent, out (int Channel, int Command, int Data1, int Data2) message)
    {
        message = midiEvent switch
        {
            NoteOffEvent e => (e.Channel, 0x80, e.NoteNumber, e.Velocity),
            NoteOnEvent e => (e.Channel, 0x90, e.NoteNumber, e.Velocity),
            ControlChangeEvent e => (e.Channel, 0xB0, e.ControlNumber, e.ControlValue),
            ProgramChangeEvent e => (e.Channel, 0xC0, e.ProgramNumber, 0),
            PitchBendEvent e => (e.Channel, 0xE0, e.PitchValue & 0x7F, e.PitchValue >> 7),
            _ => default
        };
        return message.Command != 0;
    }
}
