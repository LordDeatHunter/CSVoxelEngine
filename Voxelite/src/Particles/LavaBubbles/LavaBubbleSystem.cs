using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Particles.LavaBubbles;

/// <summary>
/// The bubbles that swell out of the open lava near the eye and pop, with the drops they fling (drawn by
/// <see cref="LavaBubbleRenderer"/>). Where the lava lies comes from what the mesher recorded
/// (<see cref="Chunk.HotFluidVents"/>), so nothing is searched and a lake costs what its few live bubbles do. One rises
/// only on level lava with air over all of it, never on a fall, a slope or at the rim of a drop. Cosmetic, each client
/// for itself and never on a server; main thread only.
/// </summary>
internal sealed class LavaBubbleSystem(ChunkManager chunks, WorldSounds sounds)
{
    private readonly List<LavaBubble> _bubbles = [];
    private readonly List<LavaDrop> _drops = [];
    private readonly List<Chunk> _ventChunks = [];
    private int _vents;
    // The open lava nearest the eye at the last scan: the one place the whole lake simmers from
    private Vector3? _nearest;
    private float _scanIn;
    private float _owed;
    private float _quietFor;

    internal IReadOnlyList<LavaBubble> Bubbles => _bubbles;

    internal IReadOnlyList<LavaDrop> Drops => _drops;

    public void Update(float deltaTime, Vector3 eye)
    {
        _quietFor -= deltaTime;
        MoveDrops(deltaTime);
        AgeBubbles(deltaTime, eye);

        _scanIn -= deltaTime;
        if (_scanIn <= 0f)
        {
            _scanIn = LavaBubbleConfig.ScanSeconds;
            FindVents(eye);
        }
        if (_nearest is { } simmer) sounds.Hold(SfxLibrary.LavaSimmerGroup, simmer, range: AudioConfig.LavaSimmerRangeBlocks);
        if (_vents == 0) return;
        var perSecond = MathF.Min(_vents * LavaBubbleConfig.PerCellPerSecond, LavaBubbleConfig.MostPerSecond);
        _owed = MathF.Min(_owed + deltaTime * perSecond, 2f);
        for (; _owed >= 1f; _owed--) TryRaise(eye);
        // The time to the next one is never the same
        if (_owed > 0f && Random.Shared.NextSingle() < deltaTime * 2f) _owed = Random.Shared.NextSingle();
    }

    private void FindVents(Vector3 eye)
    {
        _ventChunks.Clear();
        _vents = 0;
        _nearest = null;
        var least = AudioConfig.LavaSimmerRangeBlocks * AudioConfig.LavaSimmerRangeBlocks;
        const float reach = LavaBubbleConfig.Range + Chunk.Size;
        foreach (var chunk in chunks.EmitterChunks)
        {
            if (chunk.HotFluidVents is not { } vents) continue;
            var center = chunk.Position * Chunk.Size + new Vector3(Chunk.Size * 0.5f);
            if (Vector3.DistanceSquared(center, eye) > reach * reach) continue;
            _ventChunks.Add(chunk);
            _vents += vents.Length;
            const float simmers = AudioConfig.LavaSimmerRangeBlocks + Chunk.Size;
            if (Vector3.DistanceSquared(center, eye) > simmers * simmers) continue;
            foreach (var vent in vents)
            {
                var cell = chunk.Position * Chunk.Size + Chunk.LocalOfIdx(vent) + new Vector3(0.5f);
                var distance = Vector3.DistanceSquared(cell, eye);
                if (distance >= least) continue;
                least = distance;
                _nearest = cell;
            }
        }
    }

    // One of the open cells, the nearer of two picks, so a big lake bubbles mostly where it is seen
    private void TryRaise(Vector3 eye)
    {
        if (_bubbles.Count >= LavaBubbleConfig.MaxBubbles) return;
        if (PickCell() is not { } first || PickCell() is not { } second) return;
        var cell = Vector3.DistanceSquared(first, eye) < Vector3.DistanceSquared(second, eye) ? first : second;
        if (Vector3.DistanceSquared(cell, eye) > LavaBubbleConfig.Range * LavaBubbleConfig.Range) return;

        var random = Random.Shared;
        var share = random.NextSingle();
        var radius = MathUtils.Lerp(LavaBubbleConfig.LeastRadius, LavaBubbleConfig.MostRadius, share * share);
        var at = new Vector3(cell.X + random.NextSingle(), cell.Y + FluidState.SourceHeight, cell.Z + random.NextSingle());
        if (!Add(at, radius, delay: 0f) || random.NextSingle() > LavaBubbleConfig.ClusterChance) return;

        var others = random.Next(1, LavaBubbleConfig.ClusterMost + 1);
        for (var i = 0; i < others && _bubbles.Count < LavaBubbleConfig.MaxBubbles; i++)
        {
            var small = MathF.Max(radius * MathUtils.Lerp(0.3f, 0.6f, random.NextSingle()), LavaBubbleConfig.LeastRadius * 0.7f);
            var angle = random.NextSingle() * MathF.Tau;
            var away = (radius + small) * MathUtils.Lerp(1.05f, 1.5f, random.NextSingle());
            Add(at + new Vector3(MathF.Cos(angle) * away, 0f, MathF.Sin(angle) * away), small, random.NextSingle() * 1.6f);
        }
    }

    private Vector3? PickCell()
    {
        var pick = Random.Shared.Next(_vents);
        foreach (var chunk in _ventChunks)
        {
            // A chunk meshed again since the scan may hold fewer
            var vents = chunk.HotFluidVents;
            var count = vents?.Length ?? 0;
            if (pick < count) return chunk.Position * Chunk.Size + Chunk.LocalOfIdx(vents![pick]);
            pick -= count;
        }
        return null;
    }

    private bool Add(Vector3 at, float radius, float delay)
    {
        if (!HasRoom(at, radius)) return false;
        foreach (var other in _bubbles)
            if (Vector3.Distance(other.Base, at) < other.Radius + radius) return false;

        var random = Random.Shared;
        var size = MathUtils.Clamp01((radius - LavaBubbleConfig.LeastRadius) / (LavaBubbleConfig.MostRadius - LavaBubbleConfig.LeastRadius));
        var pace = 1f + (random.NextSingle() * 2f - 1f) * LavaBubbleConfig.PaceSpread;
        _bubbles.Add(new LavaBubble
        {
            Base = at,
            Radius = radius,
            Seed = random.NextSingle(),
            SwellSeconds = MathUtils.Lerp(LavaBubbleConfig.LeastSwellSeconds, LavaBubbleConfig.MostSwellSeconds, size) * pace,
            StrainSeconds = MathUtils.Lerp(LavaBubbleConfig.LeastStrainSeconds, LavaBubbleConfig.MostStrainSeconds, random.NextSingle()),
            Age = -delay,
        });
        return true;
    }

    // Open level lava under the whole dome, and nothing its ring could hang over
    private bool HasRoom(Vector3 at, float radius)
    {
        if (!IsOpenLava(at)) return false;
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.Tau / 8f);
            var way = new Vector3(cos, 0f, sin);
            if (!IsOpenLava(at + way * (radius * 1.3f)) || !HoldsRing(at + way * (radius * (LavaBubbleConfig.RingReach + 0.2f))))
                return false;
        }
        return true;
    }

    private bool IsOpenLava(Vector3 at)
    {
        var (x, y, z) = CellOf(at);
        return chunks.TryGetCell(x, y, z, out var id, out var state) && FluidState.IsSource(state)
               && Chunk.IsHotFluidVent(id, BlockType.Air) && chunks.GetBlockGlobal(x, y + 1, z) == BlockType.Air;
    }

    private bool HoldsRing(Vector3 at)
    {
        var (x, y, z) = CellOf(at);
        return chunks.TryGetCell(x, y, z, out var id, out var state)
               && (BlockType.IsFluid(id) ? FluidState.IsSource(state) : BlockType.IsSolid(id));
    }

    private static (int X, int Y, int Z) CellOf(Vector3 at) =>
        (MathUtils.FloorToInt(at.X), MathUtils.FloorToInt(at.Y), MathUtils.FloorToInt(at.Z));

    private void AgeBubbles(float deltaTime, Vector3 eye)
    {
        for (var i = _bubbles.Count - 1; i >= 0; i--)
        {
            var bubble = _bubbles[i];
            var before = bubble.Age;
            bubble.Age += deltaTime;
            // Gone with its lava, or under what was built over it
            if (bubble.IsOver || !IsOpenLava(bubble.Base))
            {
                _bubbles.RemoveAt(i);
                continue;
            }
            _bubbles[i] = bubble;
            if (before < bubble.BurstAt && bubble.Age >= bubble.BurstAt) Burst(bubble, eye);
        }
    }

    private void Burst(in LavaBubble bubble, Vector3 eye)
    {
        var size = MathUtils.Clamp01(bubble.Radius / LavaBubbleConfig.MostRadius);
        if (_quietFor <= 0f && Vector3.Distance(bubble.Base, eye) < LavaBubbleConfig.SoundRange)
        {
            _quietFor = LavaBubbleConfig.SoundGapSeconds;
            sounds.PlayAt(SfxLibrary.LavaBubbleGroup, bubble.Base,
                volume: MathUtils.Lerp(LavaBubbleConfig.LeastVolume, LavaBubbleConfig.MostVolume, size),
                pitch: MathUtils.Lerp(1.35f, 0.85f, size));
        }
        if (bubble.Radius < LavaBubbleConfig.DropLeastRadius) return;

        var random = Random.Shared;
        var drops = random.Next(1, 2 + (int)(LavaBubbleConfig.DropsMost * size));
        for (var i = 0; i < drops && _drops.Count < LavaBubbleConfig.MaxDrops; i++)
        {
            var (sin, cos) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            var way = new Vector3(cos, 0f, sin);
            _drops.Add(new LavaDrop
            {
                Position = bubble.Base + way * (bubble.Radius * 0.4f) + Vector3.UnitY * (bubble.Radius * 0.8f),
                Velocity = way * (LavaBubbleConfig.DropSpread * random.NextSingle())
                           + Vector3.UnitY * (LavaBubbleConfig.DropRise * MathUtils.Lerp(0.5f, 1f, random.NextSingle()) * MathF.Sqrt(size)),
                Size = MathUtils.Lerp(LavaBubbleConfig.DropLeastSize, LavaBubbleConfig.DropMostSize, random.NextSingle()),
                Seed = random.NextSingle(),
                FloorY = bubble.Base.Y - 0.15f,
            });
        }
    }

    private void MoveDrops(float deltaTime)
    {
        for (var i = _drops.Count - 1; i >= 0; i--)
        {
            var drop = _drops[i];
            drop.Velocity.Y -= LavaBubbleConfig.DropGravity * deltaTime;
            drop.Position += drop.Velocity * deltaTime;
            if (drop.Position.Y < drop.FloorY) _drops.RemoveAt(i);
            else _drops[i] = drop;
        }
    }
}
