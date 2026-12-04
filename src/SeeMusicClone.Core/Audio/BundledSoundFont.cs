namespace SeeMusicClone.Core.Audio;

/// <summary>
/// The piano SoundFont shipped with the app (SoundFonts\piano.sf2 next to the executable), used for
/// exports when the user has not chosen their own .sf2. Absent in builds made without the file.
/// </summary>
public static class BundledSoundFont
{
    public const string FileName = "piano.sf2";

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "SoundFonts", FileName);

    public static bool Exists => File.Exists(FilePath);

    /// <summary>
    /// The SoundFont exports should use: <paramref name="chosenPath"/> when it exists, else the bundled
    /// one when present, else null (exports stay silent).
    /// </summary>
    public static string? Resolve(string? chosenPath)
    {
        if (!string.IsNullOrWhiteSpace(chosenPath) && File.Exists(chosenPath))
            return chosenPath;

        return Exists ? FilePath : null;
    }
}
