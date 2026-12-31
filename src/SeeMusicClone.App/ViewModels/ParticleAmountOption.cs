using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.App.ViewModels;

/// <summary>Entry in the particle amount picker: how many particles each struck key gives off.</summary>
public sealed record ParticleAmountOption(string DisplayName, ParticleDensity Amount)
{
    public override string ToString() => DisplayName;
}
