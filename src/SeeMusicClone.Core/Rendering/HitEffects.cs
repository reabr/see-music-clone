using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>
/// A spark flying up from a key that was just struck. Positions are relative so every renderer
/// (live WPF view, exported video) can scale them to its own size.
/// </summary>
/// <param name="NoteNumber">Key the spark came from.</param>
/// <param name="IsRightHand">Hand colour to use.</param>
/// <param name="OffsetX">Horizontal offset from the key centre, in key widths.</param>
/// <param name="Rise">Height above the keyboard, as a fraction of the falling-notes area height.</param>
/// <param name="Alpha">Opacity 0..1.</param>
/// <param name="Size">Radius in key widths.</param>
public readonly record struct Spark(int NoteNumber, bool IsRightHand, double OffsetX, double Rise, double Alpha, double Size);

/// <summary>
/// Key-hit sparks computed purely from the notes and the current time, with a random generator
/// seeded per note. The same frame always looks the same, so the live view matches the export and
/// re-exporting a song gives an identical video.
/// </summary>
public static class HitEffects
{
    public const double SparkLifeSeconds = 0.75;
    public const int SparksPerNote = 9;

    // Launch speed and gravity, as fractions of the falling-notes area height per second.
    private const double MinRiseSpeed = 0.18;
    private const double MaxRiseSpeed = 0.42;
    private const double Gravity = 0.55;

    // Sideways spread, in key widths per second.
    private const double SideSpeed = 2.2;

    public static IEnumerable<Spark> GetSparks(IReadOnlyList<PianoNote> notes, double timeSeconds)
    {
        foreach (var note in notes)
        {
            double age = timeSeconds - note.StartTimeSeconds;
            if (age < 0 || age > SparkLifeSeconds)
                continue;

            var random = new Random(Seed(note));
            double loudness = 0.55 + 0.45 * Math.Clamp(note.Velocity / 127.0, 0, 1);

            for (int i = 0; i < SparksPerNote; i++)
            {
                double riseSpeed = MinRiseSpeed + (MaxRiseSpeed - MinRiseSpeed) * random.NextDouble();
                double sideSpeed = (random.NextDouble() - 0.5) * SideSpeed;
                double sparkLife = 0.6 + 0.4 * random.NextDouble(); // some sparks fade sooner
                double size = 0.10 + 0.12 * random.NextDouble();

                double sparkAge = age / (SparkLifeSeconds * sparkLife);
                if (sparkAge >= 1)
                    continue;

                double rise = riseSpeed * age - 0.5 * Gravity * age * age;
                if (rise < 0)
                    continue;

                yield return new Spark(
                    note.NoteNumber,
                    note.IsRightHand,
                    sideSpeed * age,
                    rise,
                    Math.Pow(1 - sparkAge, 1.1) * loudness,
                    size * (1 - 0.4 * sparkAge));
            }
        }
    }

    /// <summary>Stable per-note seed (independent of process and run).</summary>
    private static int Seed(PianoNote note) =>
        unchecked(note.NoteNumber * 73_856_093 ^ (int)Math.Round(note.StartTimeSeconds * 1000) * 19_349_663);
}
