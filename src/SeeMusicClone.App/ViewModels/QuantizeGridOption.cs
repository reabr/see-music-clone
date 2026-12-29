namespace SeeMusicClone.App.ViewModels;

/// <summary>A quantize grid for the note editor: a note value at 120 BPM, in seconds.</summary>
public sealed record QuantizeGridOption(string DisplayName, double Seconds);
