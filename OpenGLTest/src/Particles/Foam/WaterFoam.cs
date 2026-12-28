using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Particles.Sprites;

namespace VoxelEngine.Particles.Foam;

/// <summary>
/// The white water where a fall or a stream comes down onto flat water (<see cref="Chunk.FoamFeet"/>): round puffs that churn
/// along the foot, billow out over the pool and shrink away, more of them, larger and thrown farther the higher the drop.
/// They live in a system of their own, so a waterfall never crowds out the other effects' sprites. Read off the drawn
/// chunks, so it is the same on a client. Never on a server. Main thread only. A puff is white water with a share of
/// the color of the fluid it stands on, lit as <c>brightnessAt</c> says; <c>waterGlow</c> is the color (sRGB) the water round the
/// eye glows in by itself, or null.
/// </summary>
internal sealed class WaterFoam(ChunkManager chunks, Func<Vector3, float> brightnessAt, Func<Vector3?> waterGlow)
{
    /// <summary>One block of a foot's edge: the middle of it on the pool's surface, the way out over the pool, how hard the
    /// water comes down there (0..1), the tint of the pool's foam and the puffs a second of this edge and all before it.</summary>
    private readonly record struct Edge(Vector3 At, Vector3 Out, float Force, Vector3 Tint, float Distance, float RateUpTo);

    private readonly SpriteParticleSystem _puffs = new(WaterFoamConfig.MaxPuffs);
    private readonly List<(float Dist2, Chunk Chunk)> _near = [];
    private readonly List<Edge> _edges = [];
    private float _untilGather, _debt;

    /// <summary>The puffs to draw this frame.</summary>
    internal IReadOnlyList<Magic.Sprites.SpellSprite> Sprites() => _puffs.Sprites();

    internal void Update(float deltaTime, Vector2 wind, Vector3 eye)
    {
        using var _ = TraceRecorder.Zone("water.foam");
        _puffs.Update(deltaTime, wind);
        _untilGather -= deltaTime;
        if (_untilGather <= 0f)
        {
            _untilGather = WaterFoamConfig.GatherSeconds;
            Gather(eye);
        }

        if (_edges.Count == 0)
        {
            _debt = 0f;
            return;
        }

        var wanted = _edges[^1].RateUpTo;
        // A hitch owes no more than one gather's worth
        _debt += MathF.Min(deltaTime, WaterFoamConfig.GatherSeconds) * MathF.Min(wanted, WaterFoamConfig.MaxPerSecond);
        for (; _debt >= 1f; _debt--) Throw(_edges[Pick(Random.Shared.NextSingle() * wanted)]);
    }

    // The edge a point of the summed rates falls in
    private int Pick(float rate)
    {
        int low = 0, high = _edges.Count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_edges[middle].RateUpTo > rate) high = middle;
            else low = middle + 1;
        }

        return low;
    }

    private void Throw(in Edge edge)
    {
        var random = Random.Shared;
        var along = new Vector3(-edge.Out.Z, 0f, edge.Out.X);
        var at = edge.At + along * (random.NextSingle() - 0.5f) + edge.Out * (random.NextSingle() * WaterFoamConfig.StartOut)
                 + Vector3.UnitY * WaterFoamConfig.StartHeight;
        // Most puffs stay at the foot and few reach far, so the skirt is thick at the fall and ragged at its rim
        var reach = random.NextSingle();
        var speed = MathUtils.Lerp(WaterFoamConfig.LeastSpeed, WaterFoamConfig.MostSpeed, edge.Force) * (0.12f + 0.88f * reach * reach);
        var lift = MathUtils.Lerp(WaterFoamConfig.LeastLift, WaterFoamConfig.MostLift, edge.Force) * random.NextSingle();
        var velocity = edge.Out * speed + along * ((random.NextSingle() * 2f - 1f) * speed * 0.6f) + Vector3.UnitY * lift;
        var size = MathUtils.Lerp(WaterFoamConfig.LeastSize, WaterFoamConfig.MostSize, edge.Force) * (0.7f + 0.5f * random.NextSingle())
                   * MathUtils.Lerp(1f, WaterFoamConfig.FarSize, FarShare(edge.Distance));
        _puffs.Throw(random.NextSingle() < WaterFoamConfig.ClusterShare ? "foam_cluster" : "foam_puff", at, velocity,
            LookOf(edge, at), size: size);
    }

    // Foam on water that glows shines in the glow's color, any other in the pool's by the light there
    private Vector3 LookOf(in Edge edge, Vector3 at)
    {
        var brightness = brightnessAt(at);
        return waterGlow() is { } glow ? TintOf(glow) * MathF.Max(brightness, WaterFoamConfig.GlowBrightness) : edge.Tint * brightness;
    }

    /// <summary>The color (sRGB) the world shader draws a water's body in: its scatter, under the veil of one that restores.
    /// Of its tile water shows only a faint skin, so the tile's color would not match.</summary>
    private static Vector3 DrawnColor(ushort water) =>
        BlockType.Restores(water) ? SurfaceShadingConfig.RestoringColor : WaterRenderConfig.WaterScatter;

    /// <summary>White with a share of a fluid's color (sRGB), at that color's fullest so a dark fluid does not gray it.</summary>
    private static Vector3 TintOf(Vector3 color) =>
        Vector3.Lerp(Vector3.One, color / MathF.Max(MathF.Max(color.X, MathF.Max(color.Y, color.Z)), 0.01f), WaterFoamConfig.FluidTint);

    // The edges in reach, of the nearest chunks first, with their rates summed up
    private void Gather(Vector3 eye)
    {
        _edges.Clear();
        _near.Clear();
        const float chunkReach = WaterFoamConfig.Radius + Chunk.Size;
        foreach (var chunk in chunks.EmitterChunks)
        {
            if (chunk.FoamFeet is null) continue;
            var d2 = Vector3.DistanceSquared(chunk.Position * Chunk.Size + new Vector3(Chunk.Size * 0.5f), eye);
            if (d2 <= chunkReach * chunkReach) _near.Add((d2, chunk));
        }

        _near.Sort(static (a, b) => a.Dist2.CompareTo(b.Dist2));
        var rate = 0f;
        foreach (var (_, chunk) in _near)
        foreach (var foot in chunk.FoamFeet!)
        {
            if (_edges.Count >= WaterFoamConfig.MaxEdges) return;
            var cell = chunk.Position * Chunk.Size + Chunk.LocalOfIdx(FoamFeet.CellOf(foot));
            var distance = Vector3.Distance(cell, eye);
            if (distance > WaterFoamConfig.Radius) continue;
            AddEdges(foot, cell, distance, ref rate);
        }
    }

    private void AddEdges(ushort foot, Vector3 cell, float distance, ref float rate)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        var force = ForceOf(DropOver(x, y, z));
        var perSecond = MathUtils.Lerp(WaterFoamConfig.LeastPerSecond, WaterFoamConfig.MostPerSecond, force)
                        * MathUtils.Lerp(1f, WaterFoamConfig.FarRate, FarShare(distance));
        for (var side = 0; side < FoamFeet.Sides.Length; side++)
        {
            if (!FoamFeet.HasSide(foot, side)) continue;
            var (dx, dz) = FoamFeet.Sides[side];
            var row = y;
            var surface = chunks.GetFluidSurfaceGlobal(x + dx, row, z + dz);
            if (float.IsNegativeInfinity(surface)) surface = chunks.GetFluidSurfaceGlobal(x + dx, --row, z + dz);
            // The pool was taken away since the chunk was meshed
            if (float.IsNegativeInfinity(surface)) continue;
            rate += perSecond;
            var tint = TintOf(DrawnColor(chunks.GetBlockGlobal(x + dx, row, z + dz)));
            _edges.Add(new Edge(new Vector3(x + 0.5f + dx * 0.5f, surface, z + 0.5f + dz * 0.5f), new Vector3(dx, 0f, dz), force,
                tint, distance, rate));
        }
    }

    // How many blocks of moving water stand on a foot, its own included; 0 for a stream that only runs out onto the pool
    private int DropOver(int x, int y, int z)
    {
        var drop = 0;
        while (drop < WaterFoamConfig.FullDrop && chunks.TryGetCell(x, y + drop + 1, z, out var id, out var state)
                                               && FoamFeet.IsMoving(id, state))
            drop++;
        return drop == 0 ? 0 : drop + 1;
    }

    /// <summary>How hard water comes down after a drop of <paramref name="blocks"/>, 0..1.</summary>
    private static float ForceOf(int blocks) => MathF.Pow(MathUtils.Clamp01(blocks / (float)WaterFoamConfig.FullDrop), WaterFoamConfig.ForceCurve);

    private static float FarShare(float distance) =>
        MathUtils.SmoothStep(WaterFoamConfig.NearDistance, WaterFoamConfig.Radius, distance);
}
