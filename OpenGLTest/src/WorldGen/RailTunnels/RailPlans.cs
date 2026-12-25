using System;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The trestle plan of each dug line (<see cref="RailPlan"/>), read once from the finished terrain through a
/// <see cref="CaveTerrainProbe"/> (which generates chunks without the railways, so a plan never reads itself) and cached
/// per link: a pure function of the link and the seed. Costly (it generates the chunks under the line's bed), so only
/// a chunk inside a line's <see cref="Band"/> asks for it, and <see cref="ChunkTerrainFill"/> builds the plans in reach
/// before the chunk's own fill starts (<see cref="Prepare"/>), never from inside a stage.
/// </summary>
public static class RailPlans
{
    private static readonly GenerationalCache<(int X, int Z, int Dir), RailPlan> Cache = new(512, 4);

    private static readonly Func<(int X, int Z, int Dir), RailPlan> BuildFor = static key =>
        RailLinks.Of(key) is { } link ? Build(link) : new RailPlan([], [], []);

    /// <summary>Drops every cached plan; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The world y range whose cells read the plan of <paramref name="link"/>: from its deepest leg up to the
    /// row over its highest deck (a trestle's fence). A chunk outside it never reads the plan.</summary>
    internal static StampBand Band(RailLink link) => new(link.MinY, link.MaxY - RailTunnelConfig.TunnelHeight);

    /// <summary>The plan of <paramref name="link"/>.</summary>
    public static RailPlan Of(RailLink link) => Cache.GetOrAdd(link.Key, BuildFor);

    /// <summary>The frame a sample stands under, or -1 when it is not a frame's sample: the first sample past each
    /// <see cref="RailTunnelConfig.FrameStep"/> along the line.</summary>
    public static int FrameAt(RailLink link, int index)
    {
        if (index == 0) return -1;
        var frame = (int)(link.Samples[index].Distance / RailTunnelConfig.FrameStep);
        return frame != (int)(link.Samples[index - 1].Distance / RailTunnelConfig.FrameStep) ? frame : -1;
    }

    /// <summary>Builds the plans of the lines whose plan band the chunk at (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>) lies in, before its fill starts.</summary>
    internal static void Prepare(int worldX0, int worldY0, int worldZ0)
    {
        RailNodes.Warm(worldX0, worldZ0);
        foreach (var link in RailLinks.Near(worldX0, worldZ0, worldY0, worldY0 + Chunks.Chunk.Size - 1))
            if (Band(link).Reaches(worldY0))
                Of(link);
    }

    private static RailPlan Build(RailLink link)
    {
        var terrain = new CaveTerrainProbe();
        var samples = link.Samples;
        var open = new bool[samples.Length];
        var frames = (int)(link.Length / RailTunnelConfig.FrameStep) + 2;
        var left = new sbyte[frames];
        var right = new sbyte[frames];
        Array.Fill(left, (sbyte)-1);
        Array.Fill(right, (sbyte)-1);
        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            var (x, z) = sample.Column(0f);
            open[i] = !BlockType.IsSolid(terrain.At(x, sample.Ground, z));
            var frame = FrameAt(link, i);
            if (frame < 0) continue;
            left[frame] = Leg(terrain, sample, 2f);
            right[frame] = Leg(terrain, sample, -2f);
        }
        return new RailPlan(open, left, right);
    }

    // The cells a leg runs down under the deck at a side, to the first solid cell: -1 over solid ground or a deeper gap
    private static sbyte Leg(CaveTerrainProbe terrain, RailSample sample, float across)
    {
        var (x, z) = sample.Column(across);
        var deck = sample.Ground;
        if (BlockType.IsSolid(terrain.At(x, deck, z))) return -1;
        var drop = 0;
        while (drop <= RailTunnelConfig.MaxPropDrop && !BlockType.IsSolid(terrain.At(x, deck - 1 - drop, z))) drop++;
        return drop <= RailTunnelConfig.MaxPropDrop ? (sbyte)drop : (sbyte)-1;
    }
}
