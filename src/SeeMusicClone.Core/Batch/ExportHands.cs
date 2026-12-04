namespace SeeMusicClone.Core.Batch;

/// <summary>Which hand's notes an exported video shows.</summary>
public enum ExportHands
{
    Both,

    /// <summary>Right-hand notes only, with the keyboard fitted to them (bigger keys).</summary>
    RightOnly,

    /// <summary>Left-hand notes only, with the keyboard fitted to them (bigger keys).</summary>
    LeftOnly
}
