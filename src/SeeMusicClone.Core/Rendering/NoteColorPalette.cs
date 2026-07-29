namespace SeeMusicClone.Core.Rendering;

public static class NoteColorPalette
{
    public const int HandSplitNoteNumber = 60;
    public static readonly (byte R, byte G, byte B) DefaultLeftHandColor = (79, 195, 247);
    public static readonly (byte R, byte G, byte B) DefaultRightHandColor = (255, 138, 101);

    public static (byte R, byte G, byte B) GetRgb(int noteNumber)
    {
        return GetRgb(noteNumber, DefaultLeftHandColor, DefaultRightHandColor);
    }

    public static (byte R, byte G, byte B) GetRgb(
        int noteNumber,
        (byte R, byte G, byte B) leftHandColor,
        (byte R, byte G, byte B) rightHandColor)
    {
        return noteNumber >= HandSplitNoteNumber
            ? rightHandColor
            : leftHandColor;
    }
}
