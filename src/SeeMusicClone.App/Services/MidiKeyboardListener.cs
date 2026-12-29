using NAudio.Midi;

namespace SeeMusicClone.App.Services;

/// <summary>
/// Listens to a MIDI keyboard (or any MIDI input device) through Windows' MIDI input.
/// Unlike the microphone path it reports the exact notes, with every chord note
/// arriving as its own key press.
/// </summary>
public sealed class MidiKeyboardListener : IDisposable
{
    private readonly object _syncRoot = new();
    private MidiIn? _midiIn;
    private bool _disposed;

    public event EventHandler<MidiKeyEventArgs>? NotePressed;
    public event EventHandler<MidiKeyEventArgs>? NoteReleased;

    public bool IsListening
    {
        get
        {
            lock (_syncRoot)
                return _midiIn != null;
        }
    }

    public static IReadOnlyList<MidiKeyboardInputDevice> GetInputDevices()
    {
        var devices = new List<MidiKeyboardInputDevice>();
        for (var deviceNumber = 0; deviceNumber < MidiIn.NumberOfDevices; deviceNumber++)
        {
            var name = MidiIn.DeviceInfo(deviceNumber).ProductName;
            devices.Add(new MidiKeyboardInputDevice(deviceNumber, string.IsNullOrWhiteSpace(name) ? $"MIDI input {deviceNumber + 1}" : name));
        }

        return devices;
    }

    public void Start(int deviceNumber)
    {
        MidiIn midiIn;

        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_midiIn != null)
                return;

            midiIn = new MidiIn(deviceNumber);
            midiIn.MessageReceived += OnMessageReceived;
            _midiIn = midiIn;
        }

        try
        {
            midiIn.Start();
        }
        catch
        {
            lock (_syncRoot)
            {
                if (ReferenceEquals(_midiIn, midiIn))
                    _midiIn = null;
            }

            Release(midiIn, stop: false);
            throw;
        }
    }

    public void Stop()
    {
        MidiIn? midiIn;
        lock (_syncRoot)
        {
            midiIn = _midiIn;
            _midiIn = null;
        }

        if (midiIn != null)
            Release(midiIn, stop: true);
    }

    // NAudio's MidiIn raises every incoming message from here. A Note On with velocity 0
    // is a release: many keyboards send that instead of a Note Off.
    private void OnMessageReceived(object? sender, MidiInMessageEventArgs e)
    {
        if (e.MidiEvent is not NoteEvent note)
            return;

        var isNoteOn = e.MidiEvent.CommandCode == MidiCommandCode.NoteOn;
        var pressed = isNoteOn && note.Velocity > 0;
        if (!isNoteOn && e.MidiEvent.CommandCode != MidiCommandCode.NoteOff)
            return;

        lock (_syncRoot)
        {
            if (!ReferenceEquals(sender, _midiIn))
                return;
        }

        var args = new MidiKeyEventArgs(note.NoteNumber, pressed ? note.Velocity : 0);
        if (pressed)
            NotePressed?.Invoke(this, args);
        else
            NoteReleased?.Invoke(this, args);
    }

    private void Release(MidiIn midiIn, bool stop)
    {
        midiIn.MessageReceived -= OnMessageReceived;

        try
        {
            if (stop)
                midiIn.Stop();
        }
        finally
        {
            midiIn.Dispose();
        }
    }

    public void Dispose()
    {
        Stop();
        lock (_syncRoot)
            _disposed = true;
    }
}
