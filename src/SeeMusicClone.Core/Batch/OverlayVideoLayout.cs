namespace SeeMusicClone.Core.Batch;

/// <summary>How the source video sits in an exported video that shows it.</summary>
public enum OverlayVideoLayout
{
    /// <summary>Picture-in-picture in the top-right corner, above the falling notes.</summary>
    PictureInPicture,

    /// <summary>Full-frame footage behind the falling notes and keyboard (the notes' background becomes transparent and the footage is darkened so the notes stay readable).</summary>
    FullFrame,

    /// <summary>
    /// The footage is the background and its own keyboard replaces the drawn one: the drawn
    /// keyboard, keys and hands are left out and the notes land on the footage's keyboard. The
    /// footage is moved behind the notes with <see cref="BatchRenderOptions.OverlayVideoFit"/>.
    /// </summary>
    KeyboardAligned
}
