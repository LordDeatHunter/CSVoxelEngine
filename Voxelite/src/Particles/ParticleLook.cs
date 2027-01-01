using System.Linq;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles;

/// <summary>
/// The one name for "which particle" that content and the ambient effects use: a <see cref="FireParticleKind"/> (soft
/// billboards: flame, ember, smoke, dust) or a sprite particle by its file name (<see cref="SpriteParticleRegistry"/>). A
/// status effect's <c>particle</c>, an item's <c>flightTrail</c> and a biome's motes are looks;
/// <see cref="ParticleEmitter"/> puffs one. GL-free.
/// </summary>
public readonly record struct ParticleLook
{
    /// <summary>The fire particle kind, when <see cref="Sprite"/> is null.</summary>
    public FireParticleKind Fire { get; private init; }

    /// <summary>The sprite particle's name, or null for a fire particle.</summary>
    public string? Sprite { get; private init; }

    /// <summary>The share of the usual trail and burst a projectile sheds of it (<see cref="SpriteParticleKind.Trail"/>).</summary>
    public float TrailShare => Sprite == null ? 1f : SpriteParticleRegistry.Require(Sprite).Trail;

    public static implicit operator ParticleLook(FireParticleKind kind) => new() { Fire = kind };

    /// <summary>The sprite particle named <paramref name="name"/>; looked up when it is puffed.</summary>
    public static ParticleLook OfSprite(string name) => new() { Sprite = name };

    /// <summary>The look <paramref name="name"/> names in content, ignoring case; false for a name neither system knows.</summary>
    public static bool TryParse(string? name, out ParticleLook look)
    {
        look = default;
        if (FireParticleKinds.TryParse(name, out var kind))
        {
            look = kind;
            return true;
        }
        if (SpriteParticleRegistry.TryGet(name) is not { } sprite) return false;
        look = OfSprite(sprite.Name);
        return true;
    }

    /// <summary>Every name content may use, for an error message.</summary>
    internal static string KnownNames =>
        string.Join(", ", FireParticleKinds.Names.Concat(SpriteParticleRegistry.All.Select(kind => kind.Name)));
}
