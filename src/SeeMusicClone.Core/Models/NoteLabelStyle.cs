namespace SeeMusicClone.Core.Models;

/// <summary>What is written on the piano keys, in the live view and in exported videos.</summary>
public enum NoteLabelStyle
{
    /// <summary>No labels on the keys.</summary>
    None,

    /// <summary>Letter names: C, C#, D, D# ...</summary>
    Letter,

    /// <summary>Fixed-do solfège: Do, Do#, Re, Re# ...</summary>
    Solfege
}
