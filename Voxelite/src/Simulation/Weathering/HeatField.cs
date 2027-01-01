using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// How much heat reaches a cell, 0..1, read where the world is authoritative: from every block whose JSON <c>warms</c>
/// names a radius (lava, torches, braziers, magma blocks) within that radius, and from every lit fire cell (campfires,
/// kilns, alloy furnaces and boilers, bloomeries: <see cref="WeatheringInputs.Fires"/>) within
/// <see cref="WeatheringConfig.FireMeltRadius"/>. Nearer is hotter: 1 next to a source, falling linearly to
/// 1/radius at its edge and 0 past it (<see cref="Falloff"/>); the hottest source counts. A solid full cube on the
/// straight line between a source and the cell blocks that source (<see cref="LineClear"/>), so a wall keeps a torch's
/// warmth on its own side. The melt reads it (<c>Melt</c>), and so does the snowfall, which never settles where heat
/// would take it again; a fire spreading by heat can read it the same way.
///
/// <para><b>Cost.</b> A chunk within reach is passed over with one vectorized search of its palette for a warming id,
/// the way the random tick skips chunks, so a cell with no warming block near it costs at most eight palette scans and
/// a walk of the (few) lit fire cells. An unloaded chunk counts as cold: nothing is judged blind.</para>
///
/// Main thread only (it reads live chunk data); built once the blocks are loaded.
/// </summary>
public sealed class HeatField
{
    // Every warming id as a char, the search set a chunk's palette is scanned with
    private readonly SearchValues<char> _warmingIds;

    // The farthest any warming block reaches
    private readonly int _reach;

    /// <summary>Collects the warming blocks from the loaded block table.</summary>
    public HeatField()
    {
        var ids = new List<char>();
        foreach (var type in BlockType.Types.Values)
        {
            if (type.WarmRadius <= 0) continue;
            ids.Add((char)type.Id);
            _reach = Math.Max(_reach, type.WarmRadius);
        }
        _warmingIds = SearchValues.Create(ids.ToArray());
    }

    /// <summary>The heat a source <paramref name="distance"/> blocks away (between cell centers) with
    /// <paramref name="radius"/> gives: 1 at a neighbor's distance or nearer, falling linearly to 1/radius at the
    /// radius, 0 past it.</summary>
    public static float Falloff(float distance, int radius) =>
        radius <= 0 || distance > radius ? 0f : MathUtils.Clamp01(1f - (distance - 1f) / radius);

    /// <summary>
    /// The heat reaching cell (x, y, z), 0..1: the hottest warming block or lit fire cell in reach whose line to the
    /// cell is clear. <paramref name="fires"/> are the lit fire cells (each list live, read and not kept).
    /// </summary>
    public float At(ChunkManager chunks, IReadOnlyList<IReadOnlyList<Vector3>> fires, int x, int y, int z)
    {
        var best = 0f;
        foreach (var cells in fires)
        {
            foreach (var fire in cells)
            {
                var fx = (int)MathF.Floor(fire.X);
                var fy = (int)MathF.Floor(fire.Y);
                var fz = (int)MathF.Floor(fire.Z);
                var heat = Falloff(Distance(fx - x, fy - y, fz - z), WeatheringConfig.FireMeltRadius);
                if (heat > best && LineClear(chunks, fx, fy, fz, x, y, z)) best = heat;
                if (best >= 1f) return 1f;
            }
        }

        if (_reach == 0) return best;
        for (var cx = (x - _reach) >> Chunk.SizeShift; cx <= (x + _reach) >> Chunk.SizeShift; cx++)
        for (var cy = (y - _reach) >> Chunk.SizeShift; cy <= (y + _reach) >> Chunk.SizeShift; cy++)
        for (var cz = (z - _reach) >> Chunk.SizeShift; cz <= (z + _reach) >> Chunk.SizeShift; cz++)
        {
            if (!chunks.Chunks.TryGetValue(new Vector3(cx, cy, cz), out var chunk) || !chunk.IsBlockDataReady) continue;
            if (MemoryMarshal.Cast<ushort, char>(chunk.Storage.IdSpan).IndexOfAny(_warmingIds) < 0) continue;
            best = MathF.Max(best, HottestIn(chunks, chunk, x, y, z));
            if (best >= 1f) return 1f;
        }
        return best;
    }

    // The hottest warming block of one chunk that reaches (x, y, z) over a clear line
    private float HottestIn(ChunkManager chunks, Chunk chunk, int x, int y, int z)
    {
        var baseX = (int)chunk.Position.X << Chunk.SizeShift;
        var baseY = (int)chunk.Position.Y << Chunk.SizeShift;
        var baseZ = (int)chunk.Position.Z << Chunk.SizeShift;
        var minX = Math.Max(x - _reach - baseX, 0);
        var maxX = Math.Min(x + _reach - baseX, Chunk.SizeMask);
        var minY = Math.Max(y - _reach - baseY, 0);
        var maxY = Math.Min(y + _reach - baseY, Chunk.SizeMask);
        var minZ = Math.Max(z - _reach - baseZ, 0);
        var maxZ = Math.Min(z + _reach - baseZ, Chunk.SizeMask);
        var best = 0f;
        for (var lx = minX; lx <= maxX; lx++)
        for (var ly = minY; ly <= maxY; ly++)
        for (var lz = minZ; lz <= maxZ; lz++)
        {
            var radius = BlockType.ById[chunk.GetLocalBlock(lx, ly, lz)]?.WarmRadius ?? 0;
            if (radius == 0) continue;
            var sx = baseX + lx;
            var sy = baseY + ly;
            var sz = baseZ + lz;
            var heat = Falloff(Distance(sx - x, sy - y, sz - z), radius);
            if (heat > best && LineClear(chunks, sx, sy, sz, x, y, z)) best = heat;
        }
        return best;
    }

    private static float Distance(int dx, int dy, int dz) => MathF.Sqrt(dx * dx + dy * dy + dz * dz);

    /// <summary>
    /// Whether no solid full cube (<see cref="BlockType.HoldsFullFace"/>) stands on the straight line between the
    /// centers of cells a and b, the two ends left out: the line is sampled once per block of its longest axis. An
    /// unloaded cell on the line blocks it.
    /// </summary>
    public static bool LineClear(ChunkManager chunks, int ax, int ay, int az, int bx, int by, int bz)
    {
        var steps = Math.Max(Math.Abs(bx - ax), Math.Max(Math.Abs(by - ay), Math.Abs(bz - az)));
        for (var i = 1; i < steps; i++)
        {
            var t = i / (float)steps;
            var cx = (int)MathF.Floor(ax + (bx - ax) * t + 0.5f);
            var cy = (int)MathF.Floor(ay + (by - ay) * t + 0.5f);
            var cz = (int)MathF.Floor(az + (bz - az) * t + 0.5f);
            if ((cx, cy, cz) == (ax, ay, az) || (cx, cy, cz) == (bx, by, bz)) continue;
            if (!chunks.TryGetCell(cx, cy, cz, out var id, out var state) || BlockType.HoldsFullFace(id, state))
                return false;
        }
        return true;
    }
}
