using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>Which lights draw a species (<see cref="LightLure"/>): none, only the man-made ones (a torch, a lamp, a
/// burning station), or anything that glows (lava and fire too).</summary>
public enum LightDraw : byte
{
    None = 0,
    ManMade = 1,
    Any = 2,
}

/// <summary>
/// What draws a flyer to a light: every <see cref="WildlifeConfig.LightLureScanSeconds"/> it looks for the nearest
/// glowing block it can see within <see cref="WildlifeConfig.LightLureRangeBlocks"/> (<see cref="Nearest"/>), and
/// while it has one it circles it (<see cref="Tick"/> hands out the point of the circle to fly to). The reusable
/// part of every light-drawn species (the moths); authoritative side only, a client just sees the flight.
/// Main thread only.
/// </summary>
public sealed class LightLure(LightDraw draw)
{
    private (int X, int Y, int Z)? _light;
    private float _scanTimer;
    private float _angle = Random.Shared.NextSingle() * MathF.Tau;

    // Each circles its own way round, a little nearer or wider than the next
    private readonly float _turn = Random.Shared.Next(2) == 0 ? 1f : -1f;
    private readonly float _radius = MathUtils.Lerp(WildlifeConfig.LightLureOrbitMinBlocks,
        WildlifeConfig.LightLureOrbitMaxBlocks, Random.Shared.NextSingle());

    /// <summary>The cell of the light it circles, or null while it has found none.</summary>
    public (int X, int Y, int Z)? Light => _light;

    /// <summary>Where a body at <paramref name="position"/> flies to this frame: a point on its circle about the
    /// light it found, or null with no light in sight (it wanders).</summary>
    public Vector3? Tick(Vector3 position, float deltaTime, ChunkManager chunks)
    {
        if (draw == LightDraw.None) return null;

        _scanTimer -= deltaTime;
        if (_scanTimer <= 0f)
        {
            _scanTimer = WildlifeConfig.LightLureScanSeconds * (0.75f + 0.5f * Random.Shared.NextSingle());
            _light = Nearest(chunks, position, draw);
        }

        if (_light is not { } light) return null;
        _angle += _turn * WildlifeConfig.LightLureOrbitRadiansPerSecond * deltaTime;
        return new Vector3(
            light.X + 0.5f + MathF.Cos(_angle) * _radius,
            light.Y + 0.5f + WildlifeConfig.LightLureOrbitLiftBlocks
                + MathF.Sin(_angle * 2f) * WildlifeConfig.LightLureOrbitBobBlocks,
            light.Z + 0.5f + MathF.Sin(_angle) * _radius);
    }

    /// <summary>
    /// The nearest light of the <paramref name="draw"/> kind within <see cref="WildlifeConfig.LightLureRangeBlocks"/>
    /// (and <see cref="WildlifeConfig.LightLureRangeUpBlocks"/> up or down) of <paramref name="from"/> that nothing
    /// solid hides from it: a block whose emission reaches <see cref="WildlifeConfig.LightLureMinEmission"/>
    /// (<see cref="BlockType.ManMadeEmission"/>, or <see cref="BlockType.Emission"/> for <see cref="LightDraw.Any"/>)
    /// or a burning station or lantern (<see cref="ChunkManager.ManMadePointLights"/>). Null when there is none.
    /// </summary>
    public static (int X, int Y, int Z)? Nearest(ChunkManager chunks, Vector3 from, LightDraw draw)
    {
        if (draw == LightDraw.None) return null;
        var emission = draw == LightDraw.ManMade ? BlockType.ManMadeEmission : BlockType.Emission;
        var range = (int)MathF.Ceiling(WildlifeConfig.LightLureRangeBlocks);
        var rangeUp = (int)MathF.Ceiling(WildlifeConfig.LightLureRangeUpBlocks);
        var (cx, cy, cz) = from.BlockCell();

        (int X, int Y, int Z)? best = null;
        var bestSquared = WildlifeConfig.LightLureRangeBlocks * WildlifeConfig.LightLureRangeBlocks;
        for (var y = cy - rangeUp; y <= cy + rangeUp; y++)
        for (var z = cz - range; z <= cz + range; z++)
        for (var x = cx - range; x <= cx + range; x++)
            if (chunks.TryGetCell(x, y, z, out var id, out _) && emission[id] >= WildlifeConfig.LightLureMinEmission)
                TakeIfNearer(chunks, from, (x, y, z), ref best, ref bestSquared);

        if (chunks.ManMadePointLights is not { } pointLights) return best;
        var lit = _lit ??= [];
        lit.Clear();
        pointLights.AppendLitCells(lit);
        foreach (var cell in lit)
            if (Math.Abs(cell.X - cx) <= range && Math.Abs(cell.Z - cz) <= range && Math.Abs(cell.Y - cy) <= rangeUp)
                TakeIfNearer(chunks, from, cell, ref best, ref bestSquared);
        return best;
    }

    // A light nearer than the best so far, and in sight, becomes the best
    private static void TakeIfNearer(ChunkManager chunks, Vector3 from, (int X, int Y, int Z) cell,
        ref (int X, int Y, int Z)? best, ref float bestSquared)
    {
        var squared = Vector3.DistanceSquared(from, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));
        if (squared >= bestSquared || !Sees(chunks, from, cell)) return;
        bestSquared = squared;
        best = cell;
    }

    // Whether nothing solid stands on the straight line from a point to a light's cell (the light's own cell apart)
    private static bool Sees(ChunkManager chunks, Vector3 from, (int X, int Y, int Z) light)
    {
        var to = new Vector3(light.X + 0.5f, light.Y + 0.5f, light.Z + 0.5f);
        var steps = (int)MathF.Ceiling(Vector3.Distance(from, to) * 2f);
        for (var i = 1; i < steps; i++)
        {
            var cell = Vector3.Lerp(from, to, i / (float)steps).BlockCell();
            if (cell == light) return true;
            if (BlockType.IsSolid(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z))) return false;
        }
        return true;
    }

    // Point light scratch, per thread: the tests run several worlds side by side
    [ThreadStatic] private static List<(int X, int Y, int Z)>? _lit;
}
