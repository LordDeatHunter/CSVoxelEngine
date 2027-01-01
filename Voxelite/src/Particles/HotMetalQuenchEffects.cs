using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;

namespace VoxelEngine.Particles;

/// <summary>
/// The show of hot metal cooling in water: a burst of steam, hissing droplets and a few sparks that die out, then steam that
/// thins out over the spot while it boils. Read off the drops this side holds, a client's mirrors included: one that was hot
/// and now is its cold item went into water, whatever cooled it. Never on a headless server; main thread only.
/// </summary>
internal sealed class HotMetalQuenchEffects(World world, ChunkManager chunks, FireParticleSystem fire, BlockDebrisSystem debris)
{
    private readonly record struct Boil(Vector3 At, float Left);

    private HashSet<ItemDrop> _hot = [];
    private HashSet<ItemDrop> _next = [];
    private readonly List<Boil> _boils = [];

    internal void Update(float deltaTime, Vector3 eye)
    {
        _next.Clear();
        foreach (var drop in world.Drops)
        {
            if (HotMetals.IsHot(drop.BlockId)) _next.Add(drop);
            else if (_hot.Contains(drop) && IsNear(drop.Position, eye)) Burst(Surface(drop.Position));
        }
        (_hot, _next) = (_next, _hot);

        for (var i = _boils.Count - 1; i >= 0; i--)
        {
            var boil = _boils[i] with { Left = _boils[i].Left - deltaTime };
            if (boil.Left <= 0f)
            {
                _boils.RemoveAt(i);
                continue;
            }
            _boils[i] = boil;
            var share = boil.Left / JuiceConfig.QuenchBoilSeconds;
            if (Random.Shared.NextSingle() < JuiceConfig.QuenchSteamPerSecond * share * deltaTime)
                fire.Puff(boil.At, 1, JuiceConfig.QuenchSpread, FireParticleKind.Steam);
            if (Random.Shared.NextSingle() < JuiceConfig.QuenchSpitsPerSecond * share * deltaTime) Spit(boil.At, 2);
        }
    }

    private void Burst(Vector3 at)
    {
        fire.Puff(at, JuiceConfig.QuenchSteamPuffs, JuiceConfig.QuenchSpread, FireParticleKind.Steam);
        fire.Puff(at, JuiceConfig.QuenchSparks, JuiceConfig.QuenchSpread * 0.6f, FireParticleKind.Ember);
        Spit(at, JuiceConfig.QuenchDroplets);
        _boils.Add(new Boil(at, JuiceConfig.QuenchBoilSeconds));
    }

    private void Spit(Vector3 at, int count) =>
        debris.Splash(at, JuiceConfig.WaterSplashColor, JuiceConfig.QuenchSpread * 0.4f, count, JuiceConfig.QuenchSpitSpeed,
            JuiceConfig.WaterSplashSize * 0.7f);

    // The steam comes off the top of the water, however deep the metal already is
    private Vector3 Surface(Vector3 at)
    {
        var (x, y, z) = (at - new Vector3(0f, ItemDrop.HalfExtent, 0f)).BlockCell();
        var top = chunks.GetFluidColumnTopGlobal(x, y, z);
        return float.IsFinite(top) ? at with { Y = MathF.Max(top, at.Y) } : at;
    }

    private static bool IsNear(Vector3 at, Vector3 eye) =>
        Vector3.DistanceSquared(at, eye) <= ParticleConfig.FireParticleRadius * ParticleConfig.FireParticleRadius;
}
