using MeltySynth;

namespace SeeMusicClone.Core.Audio;

/// <summary>
/// Passes MIDI messages to a synthesizer, but first gives each channel <see cref="DefaultLevel"/>
/// when the channel is first used or its controllers are reset. Sending it before the song's own
/// message means a CC 91 in the song overrides it. Shared by export and live playback so both
/// sound the same. Keeps per-channel state: use one instance per synthesizer.
/// </summary>
internal sealed class ReverbSend
{
    // Piano SoundFonts are sampled close and dry; MeltySynth's default of 40 still sounds like a
    // small box, about 60 puts the piano in a room.
    public const int DefaultLevel = 60;

    private const int ControlChange = 0xB0;
    private const int ReverbSendController = 91;
    private const int ResetAllControllers = 121;

    private readonly bool[] _channelStarted = new bool[16];

    public void Process(Synthesizer synthesizer, int channel, int command, int data1, int data2)
    {
        if (channel is >= 0 and < 16 && !_channelStarted[channel])
        {
            _channelStarted[channel] = true;
            synthesizer.ProcessMidiMessage(channel, ControlChange, ReverbSendController, DefaultLevel);
        }

        synthesizer.ProcessMidiMessage(channel, command, data1, data2);

        if (command == ControlChange && data1 == ResetAllControllers)
            synthesizer.ProcessMidiMessage(channel, ControlChange, ReverbSendController, DefaultLevel);
    }
}
