namespace SeeMusicClone.App.Services;

/// <summary>A MIDI output device the ghost-note preview can send to (usually the keyboard being listened to).</summary>
public sealed record MidiKeyboardOutputDevice(int DeviceNumber, string Name);
