namespace SeeMusicClone.Core.Rendering;

public sealed class ActiveKeyState
{
    public required int NoteNumber { get; init; }

    public required bool IsRightHand { get; init; }

    public required double PressAmount { get; init; }

    public required double GlowAmount { get; init; }
}
