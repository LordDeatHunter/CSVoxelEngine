using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Garden.Restoration;

namespace VoxelEngine.Particles.Garden;

/// <summary>
/// What a petrified thing in restoring water looks like while it turns back: it shakes harder and harder, chips of stone fly
/// off it, and it breaks open in a burst of them with a warm glow. A flyer that comes out of it trails lights while it climbs
/// and hangs there. Read off the drops and mobs this side holds (a client's mirrors included), so nothing of it is sent.
/// Never on a server. Main thread only.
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
    // The lights off a flyer just let out, which is looked for this near the last place it was seen
    private const float TrailSeconds = GardenPlayConfig.RestoredRiseSeconds + GardenPlayConfig.RestoredHoverSeconds + 0.5f;
    private const float TrailPerSecond = 16f;
    private const float TrailReach = 2f;

    private static readonly Vector3 PaleStone = new(0.70f, 0.75f, 0.73f);
    private static readonly Vector3 DarkStone = new(0.42f, 0.48f, 0.47f);
    private static readonly (byte R, byte G, byte B) Jade = (140, 236, 200);
    private static readonly (byte R, byte G, byte B) Gold = (255, 214, 130);

    private readonly record struct Soak(float Seconds, int Count, Vector3 At);

    // A flyer of the named kind let out at a point, or last seen there
    private readonly record struct Released(string Name, Vector3 At, float Left);

    private Dictionary<ItemDrop, Soak> _soaking = [];
    private Dictionary<ItemDrop, Soak> _next = [];
    private readonly List<Released> _released = [];

    internal void Update(float deltaTime)
    {
        _next.Clear();
        foreach (var drop in world.Drops)
        {
            drop.Tremble = 0f;
            if (!IsNear(drop.Position) || !PetrifiedSoak.TryFind(drop, chunks, world.Landmarks.Puzzles, out _, out _)) continue;
            var soak = _soaking.GetValueOrDefault(drop, new Soak(0f, drop.Count, drop.Position));
            // One of the pile is done and the next begins
            if (drop.Count < soak.Count)
            {
                Break(drop, drop.Position);
                soak = new Soak(0f, drop.Count, drop.Position);
            }
            var seconds = soak.Seconds + deltaTime;
            Shake(drop, MathUtils.Clamp01(seconds / GardenPlayConfig.RestoreSeconds), deltaTime);
            _next[drop] = new Soak(seconds, drop.Count, drop.Position);
        }
        foreach (var (drop, soak) in _soaking)
            if (soak.Seconds >= GardenPlayConfig.RestoreSeconds * BrokenShare && !world.Drops.Contains(drop)) Break(drop, soak.At);
        (_soaking, _next) = (_next, _soaking);
        for (var i = _released.Count - 1; i >= 0; i--)
        {
            var released = Trail(_released[i], deltaTime);
            if (released.Left > 0f) _released[i] = released;
            else _released.RemoveAt(i);
        }
    }

    // One frame of a flyer's lights, thinning out toward their end; a client may see it a moment after its stone broke
    private Released Trail(Released released, float deltaTime)
    {
        var left = released.Left - deltaTime;
        Mob? flyer = null;
        var nearest = TrailReach * TrailReach;
        foreach (var mob in world.Mobs)
        {
            if (mob.IsDying || mob.Type.Name != released.Name) continue;
            var distance = Vector3.DistanceSquared(mob.Position, released.At);
            if (distance >= nearest) continue;
            nearest = distance;
            flyer = mob;
        }
        if (flyer == null) return released with { Left = left };
        if (Random.Shared.NextSingle() < TrailPerSecond * MathUtils.Clamp01(left / TrailSeconds) * deltaTime)
            particles.Glints(flyer.Position, Random.Shared.Next(3) == 0 ? Gold : Jade, 1, 0.5f, 0f);
        return released with { At = flyer.Position, Left = left };
    }

    private void Shake(ItemDrop drop, float share, float deltaTime)
    {
        drop.Tremble = share;
        if (Random.Shared.NextSingle() < MathUtils.Lerp(FirstChipsPerSecond, LastChipsPerSecond, share) * deltaTime)
            debris.Spark(drop.Position, Random.Shared.Next(2) == 0 ? PaleStone : DarkStone, 0.2f, 1, 1.4f + share, ChipSize);
        if (Random.Shared.NextSingle() < StarsPerSecond * share * deltaTime)
            particles.Glints(drop.Position, Gold, 1, 0.5f, 0f);
    }

    private void Break(ItemDrop drop, Vector3 at)
    {
        if (ItemRegistry.TryGet(drop.BlockId)?.Petrified?.EntityName is { } name && WildlifeSpecies.Flies(name))
            _released.Add(new Released(name, at, TrailSeconds));
        debris.Spark(at, PaleStone, 0.25f, BurstChips / 2, 2.6f, ChipSize * 1.3f);
        debris.Spark(at, DarkStone, 0.25f, BurstChips / 2, 2.2f, ChipSize);
        particles.Glints(at, Gold, 6, 0.9f, 0.05f);
        particles.Glints(at, Jade, 5, 1.4f, 0.08f);
        world.Shows?.GardenEffects.Glow(at);
    }

    private bool IsNear(Vector3 at) =>
        Vector3.DistanceSquared(at, world.Camera.Position) < GardenPlayConfig.WaterfallEffectBlocks * GardenPlayConfig.WaterfallEffectBlocks;
}
