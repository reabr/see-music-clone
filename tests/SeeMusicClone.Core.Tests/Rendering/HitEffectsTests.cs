using SeeMusicClone.Core.Models;
using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.Core.Tests.Rendering;

public sealed class HitEffectsTests
{
    private static PianoNote Note(int number = 60, double start = 0.0, double duration = 1.0, int velocity = 80) => new()
    {
        NoteNumber = number,
        StartTimeSeconds = start,
        DurationSeconds = duration,
        Velocity = velocity,
        Hand = Hand.Right
    };

    [Theory]
    [InlineData(ParticleStyle.Sparks)]
    [InlineData(ParticleStyle.Streaks)]
    [InlineData(ParticleStyle.Rays)]
    [InlineData(ParticleStyle.Embers)]
    public void GetParticles_BeforeTheNoteStarts_IsEmpty(ParticleStyle style)
    {
        var particles = HitEffects.GetParticles(new[] { Note(start: 1.0) }, timeSeconds: 0.5, style);

        Assert.Empty(particles);
    }

    [Theory]
    [InlineData(ParticleStyle.Sparks)]
    [InlineData(ParticleStyle.Streaks)]
    [InlineData(ParticleStyle.Rays)]
    [InlineData(ParticleStyle.Embers)]
    public void GetParticles_JustAfterAHit_ProducesVisibleParticles(ParticleStyle style)
    {
        var particles = HitEffects.GetParticles(new[] { Note(start: 0.0) }, timeSeconds: 0.05, style).ToList();

        Assert.NotEmpty(particles);
        Assert.All(particles, p =>
        {
            Assert.Equal(60, p.NoteNumber);
            Assert.True(p.IsRightHand);
            Assert.True(p.Alpha > 0 && p.Alpha <= 1);
            Assert.True(p.Rise > 0);
            Assert.True(p.Size > 0);
            Assert.True(p.Length >= 0);
        });
    }

    [Theory]
    [InlineData(ParticleStyle.Sparks, 5, 9, 15)]
    [InlineData(ParticleStyle.Streaks, 6, 10, 17)]
    [InlineData(ParticleStyle.Rays, 3, 5, 9)]   // 5 * 1.7 = 8.5, rounded away from zero to 9
    [InlineData(ParticleStyle.Embers, 3, 6, 10)]
    public void ParticlesPerNote_FollowsStyleAndDensity(ParticleStyle style, int light, int normal, int dense)
    {
        Assert.Equal(light, HitEffects.ParticlesPerNote(style, ParticleDensity.Light));
        Assert.Equal(normal, HitEffects.ParticlesPerNote(style, ParticleDensity.Normal));
        Assert.Equal(dense, HitEffects.ParticlesPerNote(style, ParticleDensity.Dense));
    }

    [Theory]
    [InlineData(ParticleStyle.Sparks)]
    [InlineData(ParticleStyle.Streaks)]
    [InlineData(ParticleStyle.Rays)]
    [InlineData(ParticleStyle.Embers)]
    public void Density_ChangesHowManyParticlesANoteGivesOff(ParticleStyle style)
    {
        var note = new[] { Note(start: 0.0) };
        int light = HitEffects.GetParticles(note, 0.02, style, ParticleDensity.Light).Count();
        int normal = HitEffects.GetParticles(note, 0.02, style, ParticleDensity.Normal).Count();
        int dense = HitEffects.GetParticles(note, 0.02, style, ParticleDensity.Dense).Count();

        Assert.True(dense > normal, $"{style}: dense {dense} should exceed normal {normal}");
        Assert.True(normal > light, $"{style}: normal {normal} should exceed light {light}");
    }

    [Theory]
    [InlineData(ParticleStyle.Sparks)]
    [InlineData(ParticleStyle.Streaks)]
    [InlineData(ParticleStyle.Rays)]
    [InlineData(ParticleStyle.Embers)]
    public void GetParticles_SameFrameAlwaysLooksTheSame(ParticleStyle style)
    {
        var notes = new[] { Note(60, 0.0), Note(64, 0.1), Note(48, 0.2, velocity: 30) };

        var first = HitEffects.GetParticles(notes, 0.3, style).ToList();
        var second = HitEffects.GetParticles(notes, 0.3, style).ToList();

        Assert.Equal(first, second);
    }

    [Fact]
    public void Streaks_AndRays_HaveATrail_WhileSparksAndEmbersAreDots()
    {
        var note = new[] { Note(start: 0.0) };

        Assert.All(HitEffects.GetParticles(note, 0.1, ParticleStyle.Sparks), p => Assert.Equal(0, p.Length));
        Assert.All(HitEffects.GetParticles(note, 0.1, ParticleStyle.Embers), p => Assert.Equal(0, p.Length));
        Assert.All(HitEffects.GetParticles(note, 0.1, ParticleStyle.Streaks), p => Assert.True(p.Length > 0));
        Assert.All(HitEffects.GetParticles(note, 0.1, ParticleStyle.Rays), p => Assert.True(p.Length > 0));
    }

    [Fact]
    public void Trails_NeverReachBelowTheKeyboard()
    {
        var note = new[] { Note(start: 0.0) };
        foreach (var style in new[] { ParticleStyle.Streaks, ParticleStyle.Rays })
        {
            foreach (var p in HitEffects.GetParticles(note, 0.12, style))
                Assert.True(p.Length <= p.Rise + 1e-9, $"{style}: a trail would hang below the keyboard (length {p.Length}, rise {p.Rise})");
        }
    }

    [Fact]
    public void Trails_TrailDownFromTheHead()
    {
        // The head is above the keyboard by Rise; the trail hangs below it, so the foot is at Rise - Length.
        var note = new[] { Note(start: 0.0) };
        var particles = HitEffects.GetParticles(note, 0.08, ParticleStyle.Streaks).ToList();
        var streak = particles.MaxBy(p => p.Rise);

        Assert.NotEmpty(particles);
        Assert.True(streak.Rise - streak.Length >= 0);
        Assert.True(streak.Length > 0);
    }

    [Fact]
    public void Embers_OutlastTheOtherStyles()
    {
        var note = new[] { Note(start: 0.0) };
        const double later = 1.2; // past the 0.75 s spark life

        Assert.Empty(HitEffects.GetParticles(note, later, ParticleStyle.Sparks));
        Assert.Empty(HitEffects.GetParticles(note, later, ParticleStyle.Streaks));
        Assert.Empty(HitEffects.GetParticles(note, later, ParticleStyle.Rays));
        Assert.NotEmpty(HitEffects.GetParticles(note, later, ParticleStyle.Embers));
    }

    [Fact]
    public void LouderNotes_ThrowBrighterSparks()
    {
        var quiet = HitEffects.GetParticles(new[] { Note(start: 0.0, velocity: 10) }, 0.05).ToList();
        var loud = HitEffects.GetParticles(new[] { Note(start: 0.0, velocity: 127) }, 0.05).ToList();

        Assert.Equal(quiet.Count, loud.Count);
        Assert.True(loud[0].Alpha > quiet[0].Alpha);
    }

    [Fact]
    public void Styles_LookDifferentForTheSameHit()
    {
        var note = new[] { Note(start: 0.0) };
        var sparks = HitEffects.GetParticles(note, 0.08, ParticleStyle.Sparks).ToList();
        var streaks = HitEffects.GetParticles(note, 0.08, ParticleStyle.Streaks).ToList();

        Assert.NotEqual(sparks.Count, streaks.Count);
        Assert.True(HitEffects.ParticlesPerNote(ParticleStyle.Sparks, ParticleDensity.Normal) != HitEffects.ParticlesPerNote(ParticleStyle.Streaks, ParticleDensity.Normal));
    }
}
