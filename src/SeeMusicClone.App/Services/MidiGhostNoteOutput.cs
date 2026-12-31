using NAudio.Midi;
using SeeMusicClone.Core.Practice;

namespace SeeMusicClone.App.Services;

/// <summary>
/// Sends the ghost-note preview to a MIDI output device (usually the same digital piano that is
/// being listened to): a Note On lights the key, a Note Off turns the light off. Keyboards with
/// guide lights (or a MIDI monitor) show the next keys to play. Send failures (unplugged device)
/// are swallowed so playback is never interrupted; the next <see cref="Show"/> tries again.
/// </summary>
public sealed class MidiGhostNoteOutput : IDisposable
{
    // Guide lights are lit with a normal Note On on channel 1; the device itself makes no sound for
    // the light-only models, and the velocity is kept low for ones that do.
    private const int Channel = 1;
    private const int Velocity = 40;

    private readonly object _syncRoot = new();
    private readonly HashSet<int> _lit = new();
    private MidiOut? _midiOut;
    private bool _disposed;

    public bool IsOpen
    {
        get
        {
            lock (_syncRoot)
                return _midiOut != null;
        }
    }

    /// <summary>The MIDI output devices on this machine.</summary>
    public static IReadOnlyList<MidiKeyboardOutputDevice> GetOutputDevices()
    {
        var devices = new List<MidiKeyboardOutputDevice>();
        for (int deviceNumber = 0; deviceNumber < MidiOut.NumberOfDevices; deviceNumber++)
        {
            var name = MidiOut.DeviceInfo(deviceNumber).ProductName;
            devices.Add(new MidiKeyboardOutputDevice(deviceNumber, string.IsNullOrWhiteSpace(name) ? $"MIDI output {deviceNumber + 1}" : name));
        }

        return devices;
    }

    public void Open(int deviceNumber)
    {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_midiOut != null)
                return;

            _midiOut = new MidiOut(deviceNumber);
            _lit.Clear();
        }
    }

    /// <summary>Turns every lit key off and closes the device.</summary>
    public void Close()
    {
        MidiOut? midiOut;
        lock (_syncRoot)
        {
            midiOut = _midiOut;
            _midiOut = null;
            _lit.Clear();
        }

        if (midiOut != null)
            Release(midiOut, clearLights: true);
    }

    /// <summary>
    /// Lights exactly these notes: notes that are new get a Note On, notes no longer listed get a
    /// Note Off, the rest are left as they are. Does nothing when the output is not open.
    /// </summary>
    public void Show(IEnumerable<int> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        lock (_syncRoot)
        {
            if (_midiOut == null)
                return;

            var wanted = notes.Where(n => n is >= 0 and <= 127).Distinct().ToList();
            var (turnOn, turnOff) = GhostNotePreview.Changes(_lit, wanted);

            foreach (int note in turnOff)
            {
                Send(_midiOut, MidiMessage.StopNote(note, 0, Channel));
                _lit.Remove(note);
            }

            foreach (int note in turnOn)
            {
                Send(_midiOut, MidiMessage.StartNote(note, Velocity, Channel));
                _lit.Add(note);
            }
        }
    }

    /// <summary>Turns every lit key off but keeps the device open.</summary>
    public void Clear()
    {
        lock (_syncRoot)
        {
            if (_midiOut == null)
                return;

            foreach (int note in _lit)
                Send(_midiOut, MidiMessage.StopNote(note, 0, Channel));
            _lit.Clear();
        }
    }

    public void Dispose()
    {
        MidiOut? midiOut;
        lock (_syncRoot)
        {
            if (_disposed)
                return;
            _disposed = true;
            midiOut = _midiOut;
            _midiOut = null;
            _lit.Clear();
        }

        if (midiOut != null)
            Release(midiOut, clearLights: true);
    }

    private static void Send(MidiOut midiOut, MidiMessage message)
    {
        try
        {
            midiOut.Send(message.RawData);
        }
        catch (Exception)
        {
            // The device went away (unplugged): skip this message and try again next time.
        }
    }

    private static void Release(MidiOut midiOut, bool clearLights)
    {
        try
        {
            if (clearLights)
                midiOut.Reset();
        }
        catch (Exception)
        {
            // Best-effort: the device may already be gone.
        }

        try
        {
            midiOut.Close();
        }
        catch (Exception)
        {
            // Best-effort close.
        }

        try
        {
            midiOut.Dispose();
        }
        catch (Exception)
        {
            // Best-effort dispose.
        }
    }
}
