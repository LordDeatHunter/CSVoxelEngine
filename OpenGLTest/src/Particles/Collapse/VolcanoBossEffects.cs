using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Juice;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Particles.Collapse;

/// <summary>
/// The cosmetic show of a Magma Elemental's smash: where its fists strike (<see cref="MagmaElemental.TryTakeSmashLanded"/>,
/// on the authoritative world or a client's mirror) molten sparks fly and the camera jolts by its distance
/// (<see cref="ShakeFalloff"/>), and every boulder the smash shook loose (<see cref="VolcanoRockfall"/>, a projectile in
/// the world's draw list on both sides) bursts into chips of its stone where it ends, struck or sunk, with a jolt for a
/// camera close by. A boulder is seen to end when it leaves the draw list, so a client plays the same show from what it
/// mirrors with no wire of its own. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class VolcanoBossEffects(World world, BlockDebrisSystem debris, ChunkManager chunks,
    IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly ushort _boulderId = ContentRegistry.RequireItem(VolcanoRockfall.BoulderItem).Id;
    private List<ThrownProjectile> _falling = [];
    private List<ThrownProjectile> _stillFalling = [];

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(Vector3 eye)
    {
        var mobs = world.CaveMobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaElemental elemental || !elemental.TryTakeSmashLanded(out var at)) continue;
            debris.Spark(at + new Vector3(0f, 0.3f, 0f), JuiceConfig.MagmaSmashSparkColor, 1.5f,
                JuiceConfig.MagmaSmashSparks, 7f, 0.14f);
            world.Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.MagmaSmashShakeStrength, JuiceConfig.MagmaSmashShakeNearBlocks,
                JuiceConfig.MagmaSmashShakeRangeBlocks, Vector3.Distance(at, eye)));
        }

        _stillFalling.Clear();
        for (var i = 0; i < projectiles.Count; i++)
            if (projectiles[i].ItemId == _boulderId) _stillFalling.Add(projectiles[i]);
        for (var i = 0; i < _falling.Count; i++)
            if (!_stillFalling.Contains(_falling[i])) Burst(_falling[i], eye);
        (_falling, _stillFalling) = (_stillFalling, _falling);
    }

    // A boulder at its end: chips of its stone where it lies, and a jolt for a camera close by
    private void Burst(ThrownProjectile boulder, Vector3 eye)
    {
        var at = boulder.Position;
        var (x, y, z) = at.BlockCell();
        debris.Puff(at, new Vector3(x, y, z), boulder.RenderId, JuiceConfig.BoulderBurstChips, JuiceConfig.BoulderBurstSpeed,
            JuiceConfig.BoulderBurstChipSize, Random.Shared, chunks.ColumnSource);
        world.Camera.AddShake(ShakeFalloff.Trauma(JuiceConfig.BoulderBurstShake, JuiceConfig.BoulderBurstShakeNearBlocks,
            JuiceConfig.BoulderBurstShakeRangeBlocks, Vector3.Distance(at, eye)));
    }
}
