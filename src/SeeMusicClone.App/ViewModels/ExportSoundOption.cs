namespace SeeMusicClone.App.ViewModels;

/// <summary>
/// An entry in the export sound picker, for songs opened from audio or video: keep the original
/// recording, or play the detected notes on the piano SoundFont.
/// </summary>
public sealed record ExportSoundOption(string DisplayName, bool UseOriginalAudio)
{
    public override string ToString() => DisplayName;
}
