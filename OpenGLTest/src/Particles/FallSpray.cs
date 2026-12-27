using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;

namespace VoxelEngine.Particles;

/// <summary>
/// The mist of the falls that fray into spray (<see cref="Chunk.SprayVents"/>): pale puffs where such a fall leaves the land
/// and where it ends in the air, and its murmur at the nearest of them. Read off the drawn chunks, so it is the same on a
/// client. Never on a server. Main thread only.
/// </summary>
internal sealed class FallSpray(ChunkManager chunks, FireParticleSystem particles, WorldSounds sounds)
{
    private readonly List<Vector3> _vents = [];
    private float _debt, _untilMurmur;

    internal void Update(float deltaTime, Vector3 eye)
    {
        _untilMurmur -= deltaTime;
        if (Gather(eye) is not { } nearest)
        {
            _debt = 0f;
            return;
        }

        if (_untilMurmur <= 0f)
        {
            _untilMurmur = ParticleConfig.FallMurmurSeconds;
            sounds.PlayAt("garden_falls_murmur", nearest, volume: ParticleConfig.FallMurmurVolume);
        }

        _debt += deltaTime * ParticleConfig.FallSprayPerSecond * _vents.Count;
        var puffs = (int)_debt;
        _debt -= puffs;
        for (var i = 0; i < Math.Min(puffs, ParticleConfig.FallSprayMaxPuffsPerFrame); i++)
            particles.Puff(_vents[Random.Shared.Next(_vents.Count)], 1, ParticleConfig.FallSpraySpread, FireParticleKind.Steam);
    }

    // The cells of the falls in reach that mist hangs at; the nearest of them, or null when there are none
    private Vector3? Gather(Vector3 eye)
    {
        _vents.Clear();
        Vector3? nearest = null;
        var least = ParticleConfig.FallSprayRadius * ParticleConfig.FallSprayRadius;
        const float chunkReach = ParticleConfig.FallSprayRadius + Chunk.Size;
        foreach (var chunk in chunks.EmitterChunks)
        {
            if (chunk.SprayVents is not { } cells) continue;
            var origin = chunk.Position * Chunk.Size;
            if (Vector3.DistanceSquared(origin + new Vector3(Chunk.Size * 0.5f), eye) > chunkReach * chunkReach) continue;
            foreach (var idx in cells)
            {
                var at = origin + Chunk.LocalOfIdx(idx) + new Vector3(0.5f);
                var d2 = Vector3.DistanceSquared(at, eye);
                if (d2 > ParticleConfig.FallSprayRadius * ParticleConfig.FallSprayRadius) continue;
                if (d2 < least) (nearest, least) = (at, d2);
                if (_vents.Count < ParticleConfig.FallSprayMaxVents) _vents.Add(at);
            }
        }

        return nearest;
    }
}
