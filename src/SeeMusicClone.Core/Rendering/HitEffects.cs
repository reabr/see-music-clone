using SeeMusicClone.Core.Models;

namespace SeeMusicClone.Core.Rendering;

/// <summary>How the particles thrown up from struck keys look.</summary>
public enum ParticleStyle
{
    /// <summary>Small glowing dots arcing up and falling back (the classic look).</summary>
    Sparks,

    /// <summary>Fast thin light trails shooting up from the key.</summary>
    Streaks,

    /// <summary>Soft beams of light rising from the key, brightest at the keyboard.</summary>
    Rays,

    /// <summary>Slow glowing embers drifting up and twinkling for a long time.</summary>
    Embers
}

/// <summary>How many particles each struck key gives off.</summary>
public enum ParticleDensity
{
    Light,
    Normal,
    Dense
}

/// <summary>
/// A particle thrown up from a key that was just struck. Positions are relative so every renderer
/// (live WPF view, exported video) can scale them to its own size.
/// </summary>
/// <param name="NoteNumber">Key the particle came from.</param>
/// <param name="IsRightHand">Hand colour to use.</param>
/// <param name="OffsetX">Horizontal offset of the head from the key centre, in key widths.</param>
/// <param name="Rise">Height of the head above the keyboard, as a fraction of the falling-notes area height.</param>
/// <param name="Length">
/// Length of the trail trailing down from the head towards the keyboard, as a fraction of the
/// falling-notes area height (0 for a dot).
/// </param>
/// <param name="Alpha">Opacity 0..1.</param>
/// <param name="Size">Radius (dots) or half-width (streaks, rays) in key widths.</param>
public readonly record struct Particle(int NoteNumber, bool IsRightHand, double OffsetX, double Rise, double Length, double Alpha, double Size);

/// <summary>
/// Key-hit particles computed purely from the notes and the current time, with a random generator
/// seeded per note. The same frame always looks the same, so the live view matches the export and
/// re-exporting a song gives an identical video. Velocity (how hard a note was played) makes its
/// particles brighter.
/// </summary>
public static class HitEffects
{
    public const double SparkLifeSeconds = 0.75;
    public const int SparksPerNote = 9;
    public const int StreaksPerNote = 10;
    public const int RaysPerNote = 5;
    public const int EmbersPerNote = 6;

    public const double StreakLifeSeconds = 0.5;
    public const double RayLifeSeconds = 0.45;
    public const double EmberLifeSeconds = 1.8;

    // Launch speed and gravity of sparks, as fractions of the falling-notes area height per second.
    private const double MinRiseSpeed = 0.18;
    private const double MaxRiseSpeed = 0.42;
    private const double Gravity = 0.55;

    // Sideways spread, in key widths per second.
    private const double SideSpeed = 2.2;

    /// <summary>How many particles one note gives off in a style at a density.</summary>
    public static int ParticlesPerNote(ParticleStyle style, ParticleDensity density)
    {
        int baseCount = style switch
        {
            ParticleStyle.Streaks => StreaksPerNote,
            ParticleStyle.Rays => RaysPerNote,
            ParticleStyle.Embers => EmbersPerNote,
            _ => SparksPerNote
        };
        double factor = density switch
        {
            ParticleDensity.Light => 0.55,
            ParticleDensity.Dense => 1.7,
            _ => 1.0
        };
        return Math.Max(1, (int)Math.Round(baseCount * factor, MidpointRounding.AwayFromZero));
    }

    /// <summary>The particles alive at a time, in the chosen style and density.</summary>
    public static IEnumerable<Particle> GetParticles(
        IReadOnlyList<PianoNote> notes,
        double timeSeconds,
        ParticleStyle style = ParticleStyle.Sparks,
        ParticleDensity density = ParticleDensity.Normal)
    {
        return style switch
        {
            ParticleStyle.Streaks => GetStreaks(notes, timeSeconds, density),
            ParticleStyle.Rays => GetRays(notes, timeSeconds, density),
            ParticleStyle.Embers => GetEmbers(notes, timeSeconds, density),
            _ => GetSparks(notes, timeSeconds, density)
        };
    }

    /// <summary>The classic sparks: glowing dots that arc up, slow under gravity and fall back.</summary>
    private static IEnumerable<Particle> GetSparks(IReadOnlyList<PianoNote> notes, double timeSeconds, ParticleDensity density)
    {
        int count = ParticlesPerNote(ParticleStyle.Sparks, density);
        foreach (var note in notes)
        {
            double age = timeSeconds - note.StartTimeSeconds;
            if (age < 0 || age > SparkLifeSeconds)
                continue;

            var random = new Random(Seed(note));
            double loudness = 0.55 + 0.45 * Math.Clamp(note.Velocity / 127.0, 0, 1);

            for (int i = 0; i < count; i++)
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

                yield return new Particle(
                    note.NoteNumber,
                    note.IsRightHand,
                    sideSpeed * age,
                    rise,
                    0,
                    Math.Pow(1 - sparkAge, 1.1) * loudness,
                    size * (1 - 0.4 * sparkAge));
            }
        }
    }

    /// <summary>Fast thin trails of light that shoot nearly straight up and fade quickly.</summary>
    private static IEnumerable<Particle> GetStreaks(IReadOnlyList<PianoNote> notes, double timeSeconds, ParticleDensity density)
    {
        int count = ParticlesPerNote(ParticleStyle.Streaks, density);
        foreach (var note in notes)
        {
            double age = timeSeconds - note.StartTimeSeconds;
            if (age < 0 || age > StreakLifeSeconds)
                continue;

            var random = new Random(Seed(note));
            double loudness = 0.55 + 0.45 * Math.Clamp(note.Velocity / 127.0, 0, 1);

            for (int i = 0; i < count; i++)
            {
                double speed = 0.55 + 0.55 * random.NextDouble();     // area heights per second
                double sideSpeed = (random.NextDouble() - 0.5) * 0.7; // key widths per second
                double life = 0.55 + 0.45 * random.NextDouble();
                double width = 0.035 + 0.04 * random.NextDouble();

                double streakAge = age / (StreakLifeSeconds * life);
                if (streakAge >= 1)
                    continue;

                double rise = speed * age - 0.5 * 0.25 * age * age;
                if (rise < 0)
                    continue;

                double trail = speed * 0.11 * (0.7 + 0.3 * (1 - streakAge));
                yield return new Particle(
                    note.NoteNumber,
                    note.IsRightHand,
                    sideSpeed * age,
                    rise,
                    Math.Min(rise, trail),
                    Math.Pow(1 - streakAge, 1.2) * loudness,
                    width);
            }
        }
    }

    /// <summary>Soft beams of light rising from the key, fading at their top and as they age.</summary>
    private static IEnumerable<Particle> GetRays(IReadOnlyList<PianoNote> notes, double timeSeconds, ParticleDensity density)
    {
        int count = ParticlesPerNote(ParticleStyle.Rays, density);
        foreach (var note in notes)
        {
            double age = timeSeconds - note.StartTimeSeconds;
            if (age < 0 || age > RayLifeSeconds)
                continue;

            var random = new Random(Seed(note));
            double loudness = 0.55 + 0.45 * Math.Clamp(note.Velocity / 127.0, 0, 1);

            for (int i = 0; i < count; i++)
            {
                double offset = (random.NextDouble() - 0.5) * 0.9; // across the key, in key widths
                double speed = 0.8 + 0.6 * random.NextDouble();
                double life = 0.6 + 0.4 * random.NextDouble();
                double width = 0.05 + 0.06 * random.NextDouble();
                double maxLength = 0.16 + 0.18 * random.NextDouble();

                double rayAge = age / (RayLifeSeconds * life);
                if (rayAge >= 1)
                    continue;

                double rise = speed * age;
                yield return new Particle(
                    note.NoteNumber,
                    note.IsRightHand,
                    offset,
                    rise,
                    Math.Min(rise, maxLength),
                    Math.Pow(1 - rayAge, 1.4) * loudness,
                    width);
            }
        }
    }

    /// <summary>Slow embers that drift up, twinkle and last much longer than the other styles.</summary>
    private static IEnumerable<Particle> GetEmbers(IReadOnlyList<PianoNote> notes, double timeSeconds, ParticleDensity density)
    {
        int count = ParticlesPerNote(ParticleStyle.Embers, density);
        foreach (var note in notes)
        {
            double age = timeSeconds - note.StartTimeSeconds;
            if (age < 0 || age > EmberLifeSeconds)
                continue;

            var random = new Random(Seed(note));
            double loudness = 0.55 + 0.45 * Math.Clamp(note.Velocity / 127.0, 0, 1);

            for (int i = 0; i < count; i++)
            {
                double speed = 0.05 + 0.10 * random.NextDouble();
                double sideSpeed = (random.NextDouble() - 0.5) * 0.9;
                double life = 0.6 + 0.4 * random.NextDouble();
                double size = 0.05 + 0.06 * random.NextDouble();
                double phase = random.NextDouble() * Math.PI * 2;

                double emberAge = age / (EmberLifeSeconds * life);
                if (emberAge >= 1)
                    continue;

                double flicker = 0.65 + 0.35 * Math.Sin(age * 9 + phase);
                yield return new Particle(
                    note.NoteNumber,
                    note.IsRightHand,
                    sideSpeed * age,
                    speed * age,
                    0,
                    Math.Pow(1 - emberAge, 0.9) * flicker * loudness,
                    size * (1 - 0.3 * emberAge));
            }
        }
    }

    /// <summary>Stable per-note seed (independent of process and run).</summary>
    private static int Seed(PianoNote note) =>
        unchecked(note.NoteNumber * 73_856_093 ^ (int)Math.Round(note.StartTimeSeconds * 1000) * 19_349_663);
}
