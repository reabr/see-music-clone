namespace SeeMusicClone.Core.Models;

/// <summary>Which hand plays a note. Drives the left/right note colours.</summary>
public enum Hand
{
    /// <summary>Not decided yet; renderers fall back to splitting at middle C.</summary>
    Unknown,
    Left,
    Right
}
