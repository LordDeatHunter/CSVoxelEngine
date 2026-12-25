using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Garden.Restoration;

namespace VoxelEngine.Particles.Garden;

/// <summary>
/// What a petrified thing in restoring water looks like while it turns back: it shakes harder and harder, chips of stone fly
/// off it, and it breaks open in a burst of them with a warm glow. Read off the drops this side holds (a client's mirror
/// included), so nothing of it is sent. Never on a server. Main thread only.
/// </summary>
internal sealed class PetrifiedEffects(World world, ChunkManager chunks, FireParticleSystem particles, BlockDebrisSystem debris)
{
    private const float FirstChipsPerSecond = 5f;
    private const float LastChipsPerSecond = 26f;
    private const float StarsPerSecond = 5f;
    private const int BurstChips = 16;
    private const float ChipSize = 0.05f;
    // A client's server is a little ahead or behind: a thing gone after this share of its soak broke open
    private const float BrokenShare = 0.6f;

    private static readonly Vector3 PaleStone = new(0.70f, 0.75f, 0.73f);
    private static readonly Vector3 DarkStone = new(0.42f, 0.48f, 0.47f);
    private static readonly (byte R, byte G, byte B) Jade = (140, 236, 200);
    private static readonly (byte R, byte G, byte B) Gold = (255, 214, 130);

    private readonly record struct Soak(float Seconds, int Count, Vector3 At);

    private Dictionary<ItemDrop, Soak> _soaking = [];
    private Dictionary<ItemDrop, Soak> _next = [];

    internal void Update(float deltaTime)
    {
        _next.Clear();
        foreach (var drop in world.Drops)
        {
            drop.Tremble = 0f;
            if (!IsNear(drop.Position) || !PetrifiedSoak.TryFind(drop, chunks, world.Puzzles, out _, out _)) continue;
            var soak = _soaking.GetValueOrDefault(drop, new Soak(0f, drop.Count, drop.Position));
            // One of the pile is done and the next begins
            if (drop.Count < soak.Count)
            {
                Break(drop.Position);
                soak = new Soak(0f, drop.Count, drop.Position);
            }
            var seconds = soak.Seconds + deltaTime;
            Shake(drop, MathUtils.Clamp01(seconds / GardenPlayConfig.RestoreSeconds), deltaTime);
            _next[drop] = new Soak(seconds, drop.Count, drop.Position);
        }
        foreach (var (drop, soak) in _soaking)
            if (soak.Seconds >= GardenPlayConfig.RestoreSeconds * BrokenShare && !world.Drops.Contains(drop)) Break(soak.At);
        (_soaking, _next) = (_next, _soaking);
    }

    private void Shake(ItemDrop drop, float share, float deltaTime)
    {
        drop.Tremble = share;
        if (Random.Shared.NextSingle() < MathUtils.Lerp(FirstChipsPerSecond, LastChipsPerSecond, share) * deltaTime)
            debris.Spark(drop.Position, Random.Shared.Next(2) == 0 ? PaleStone : DarkStone, 0.2f, 1, 1.4f + share, ChipSize);
        if (Random.Shared.NextSingle() < StarsPerSecond * share * deltaTime)
            particles.Glints(drop.Position, Gold, 1, 0.5f, 0f);
    }

    private void Break(Vector3 at)
    {
        debris.Spark(at, PaleStone, 0.25f, BurstChips / 2, 2.6f, ChipSize * 1.3f);
        debris.Spark(at, DarkStone, 0.25f, BurstChips / 2, 2.2f, ChipSize);
        particles.Glints(at, Gold, 6, 0.9f, 0.05f);
        particles.Glints(at, Jade, 5, 1.4f, 0.08f);
        world.GardenEffects?.Glow(at);
    }

    private bool IsNear(Vector3 at) =>
        Vector3.DistanceSquared(at, world.Camera.Position) < GardenPlayConfig.WaterfallEffectBlocks * GardenPlayConfig.WaterfallEffectBlocks;
}
