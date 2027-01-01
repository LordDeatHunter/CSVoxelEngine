using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// Reads one player's <see cref="ClimateConditions"/> off the world, where the world is authoritative (singleplayer
/// and the server, one per player, main thread; a client has no seed and only mirrors the gauges). Every tick it reads
/// the column under the eye (its biome and terrain top, <see cref="ClimateZones"/>; a generated column also its
/// volcano footprint and snowy-peak altitude); every <see cref="ClimateConfig.ProbeSeconds"/> it scans the cells around
/// the eye for warmth: a lit fire cell (a campfire, kiln or bloomery, given as <c>fires</c>) within
/// <see cref="ClimateConfig.CampfireWarmRadius"/>, or a block whose JSON <c>warms</c> it within that block's own radius
/// (a <c>sheltered</c> one, a torch, only under a roof), whether a roof covers the eye (which keeps falling snow and
/// storms off it, as being deep underground does, where the night does not reach either), and whether the body is in hot
/// water (<see cref="PlayerBodyProbe.InHotWater"/>, water a hot spring's sulfur
/// keeps hot), which warms it like a fire with no worn warmth at all, and keeps it warm for
/// <see cref="ClimateConfig.HotWaterAfterglowSeconds"/> after it climbs out.
/// </summary>
public sealed class ClimateProbe
{
    private float _scanTimer;
    private bool _warmed;
    private bool _roofed;
    private bool _deep;
    private float _afterglow;

    /// <summary>Whether the last scan found the body warmed by a fire (for tests and the debug overlay).</summary>
    public bool Warmed => _warmed;

    /// <summary>Whether the body is still warm from hot water: in it at the last scan, or out of it for less than
    /// <see cref="ClimateConfig.HotWaterAfterglowSeconds"/>.</summary>
    public bool HotWaterWarmed => _afterglow > 0f;

    /// <summary>
    /// The conditions at <paramref name="eye"/>: <paramref name="inWater"/> is the body's water test,
    /// <paramref name="sky"/> the night, precipitation and storm of the world's clock and weather,
    /// <paramref name="fires"/> the lit fire cells to warm by. An eye over a chunk that is not loaded is mild (nothing is judged blind).
    /// </summary>
    public ClimateConditions Sample(float deltaTime, ChunkManager chunks, Vector3 eye, bool inWater, ClimateSky sky,
        IReadOnlyList<IReadOnlyList<Vector3>> fires)
    {
        var x = MathUtils.FloorToInt(eye.X);
        var y = MathUtils.FloorToInt(eye.Y);
        var z = MathUtils.FloorToInt(eye.Z);
        if (chunks.ChunkAt(x, y, z) == null)
            return ClimateConditions.Mild;

        var dt = Math.Max(0f, deltaTime);
        _scanTimer -= dt;
        _afterglow = Math.Max(0f, _afterglow - dt);
        if (_scanTimer <= 0f)
        {
            _scanTimer = ClimateConfig.ProbeSeconds;
            _deep = ClimateZones.IsDeep(y, SurfaceHeightAt(chunks, x, z));
            _roofed = _deep || RoofOver(chunks, x, y, z);
            _warmed = NearFire(eye, fires) || NearWarmingBlock(chunks, eye, x, y, z, _roofed);
            if (inWater && PlayerBodyProbe.InHotWater(eye, chunks))
                _afterglow = ClimateConfig.HotWaterAfterglowSeconds;
        }

        var (heat, cold) = ZoneAt(chunks, x, y, z);
        return new ClimateConditions(heat, cold, inWater, _warmed || HotWaterWarmed, sky.Night && !_deep,
            _roofed ? 0f : sky.Precipitation, _roofed ? 0f : sky.Storm);
    }

    /// <summary>The heat and cold of the cell (x, y, z) over <paramref name="chunks"/>' world source.</summary>
    public static (HeatLevel Heat, ColdLevel Cold) ZoneAt(ChunkManager chunks, int x, int y, int z)
    {
        var source = chunks.WorldSource;
        var chunkX = x >> Chunk.SizeShift;
        var chunkZ = z >> Chunk.SizeShift;
        var column = source.GetColumn(chunkX, chunkZ);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        var biome = column.Biomes[i];
        var height = column.Heights[i];
        // A supplied map carries no volcanoes and no altitude snow of its own
        var generated = !source.Supplies(chunkX, chunkZ);
        var volcano = generated && VolcanoSites.InGuard(x + 0.5f, z + 0.5f);
        var snowyPeak = generated && biome is not (Biome.Charred or Biome.Frozen or Biome.Taiga)
                        && SnowGenerator.ColdWeightAt(x, z, height) >= WorldGenerationConfig.SnowFullColdThreshold;
        return ClimateZones.At(y, biome, height, volcano, snowyPeak);
    }

    // The terrain top of the column at (x, z)
    private static int SurfaceHeightAt(ChunkManager chunks, int x, int z) =>
        chunks.WorldSource.GetColumn(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            .Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];

    // A solid block in the RoofScanBlocks cells over the eye
    private static bool RoofOver(ChunkManager chunks, int x, int y, int z)
    {
        for (var dy = 1; dy <= ClimateConfig.RoofScanBlocks; dy++)
            if (BlockType.IsSolid(chunks.GetBlockGlobal(x, y + dy, z)))
                return true;
        return false;
    }

    // A lit fire cell within the campfire reach of the eye (cell centers, straight-line distance)
    private static bool NearFire(Vector3 eye, IReadOnlyList<IReadOnlyList<Vector3>> fires)
    {
        const float reach = ClimateConfig.CampfireWarmRadius;
        foreach (var cells in fires)
            foreach (var cell in cells)
                if (Vector3.DistanceSquared(cell + new Vector3(0.5f), eye) <= reach * reach)
                    return true;
        return false;
    }

    // A warming block within its own reach of the eye; a sheltered one (a torch) counts only under a roof
    private static bool NearWarmingBlock(ChunkManager chunks, Vector3 eye, int x, int y, int z, bool roofed)
    {
        const int scan = ClimateConfig.MaxWarmRadius;
        for (var dx = -scan; dx <= scan; dx++)
        for (var dy = -scan; dy <= scan; dy++)
        for (var dz = -scan; dz <= scan; dz++)
        {
            var type = BlockType.ById[chunks.GetBlockGlobal(x + dx, y + dy, z + dz)];
            if (type is not { WarmRadius: > 0 } || (type.WarmsSheltered && !roofed)) continue;
            var center = new Vector3(x + dx + 0.5f, y + dy + 0.5f, z + dz + 0.5f);
            if (Vector3.DistanceSquared(center, eye) <= type.WarmRadius * type.WarmRadius)
                return true;
        }
        return false;
    }
}
