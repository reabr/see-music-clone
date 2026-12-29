namespace SeeMusicClone.App.Services;

public sealed class MidiKeyEventArgs : EventArgs
{
    public MidiKeyEventArgs(int noteNumber, int velocity)
    {
        NoteNumber = noteNumber;
        Velocity = velocity;
    }

    /// <summary>MIDI note number, 0-127.</summary>
    public int NoteNumber { get; }

    /// <summary>Velocity of the key press; 0 for a release.</summary>
    public int Velocity { get; }
}
