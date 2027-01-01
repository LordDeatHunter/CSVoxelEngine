using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Hazards;

namespace VoxelEngine.Particles;

/// <summary>
/// The show of water hurting a mob (<see cref="MobWater.Scalds"/>: a magmaborn in a stream or soaked by a spell): steam
/// off its body and a hiss every so often. Read off the mob itself, its place in the cells and its effects, which a client
/// mirrors, so every side that draws shows the same with nothing of its own on the wire. Never on a headless server; main
/// thread only.
/// </summary>
internal sealed class WaterScaldEffects(World world, ChunkManager chunks, FireParticleSystem fire)
{
    private float _hissIn;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(float deltaTime, IReadOnlyList<Mob> mobs, Vector3 eye)
    {
        const float reach = ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
        _hissIn = MathF.Max(0f, _hissIn - deltaTime);
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            // The kinds water does nothing to, nearly all, end here
            if (!mob.Harm.Water || Vector3.DistanceSquared(mob.Position, eye) > reach || !MobWater.Scalds(mob, chunks)) continue;

            var top = mob.Position + new Vector3(0f, mob.BodyHalfHeight * 0.5f, 0f);
            if (Random.Shared.NextSingle() < JuiceConfig.ScaldSteamPerSecond * deltaTime)
                fire.Puff(top, 1, mob.BodyHalfExtent * 2f, FireParticleKind.Steam);
            if (_hissIn > 0f) continue;
            _hissIn = JuiceConfig.ScaldHissSeconds;
            world.Sounds.PlayAt(SfxLibrary.QuenchGroup, mob.Position);
            fire.Puff(top, JuiceConfig.SteamPuffSmoke, JuiceConfig.SteamPuffSpread, FireParticleKind.Steam);
        }
    }
}
