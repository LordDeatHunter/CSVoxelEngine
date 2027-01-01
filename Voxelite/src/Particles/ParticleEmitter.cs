using System.Numerics;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles;

/// <summary>Puffs a <see cref="ParticleLook"/> into the system that draws it. Main thread only.</summary>
internal sealed class ParticleEmitter(FireParticleSystem fire, SpriteParticleSystem sprites)
{
    /// <summary><paramref name="count"/> particles of <paramref name="look"/> scattered <paramref name="spread"/> blocks
    /// across round <paramref name="origin"/>.</summary>
    internal void Puff(ParticleLook look, Vector3 origin, int count, float spread)
    {
        if (look.Sprite is { } sprite) sprites.Puff(sprite, origin, count, spread);
        else fire.Puff(origin, count, spread, look.Fire);
    }
}
