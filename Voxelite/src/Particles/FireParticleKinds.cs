using System;

namespace VoxelEngine.Particles;

/// <summary>The JSON names of the <see cref="FireParticleKind"/>s: a status effect's <c>particle</c> and an item's
/// <c>flightTrail</c> name a kind through <see cref="ParticleLook"/>, which asks here first. GL-free.</summary>
public static class FireParticleKinds
{
    /// <summary>Every kind's name, in enum order.</summary>
    public static readonly string[] Names = Enum.GetNames<FireParticleKind>();

    /// <summary>The kind <paramref name="name"/> names, ignoring case. Matched by name, never
    /// <c>Enum.TryParse</c>, which accepts numbers.</summary>
    public static bool TryParse(string? name, out FireParticleKind kind)
    {
        var match = Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        kind = match < 0 ? default : Enum.Parse<FireParticleKind>(Names[match]);
        return match >= 0;
    }
}
