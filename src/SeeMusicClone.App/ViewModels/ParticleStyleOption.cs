using SeeMusicClone.Core.Rendering;

namespace SeeMusicClone.App.ViewModels;

/// <summary>Entry in the particle style picker: how the particles thrown up from struck keys look.</summary>
public sealed record ParticleStyleOption(string DisplayName, ParticleStyle Style)
{
    public override string ToString() => DisplayName;
}
