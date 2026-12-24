using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Outposts;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// Stamps the old underground railways into a chunk (stage <c>RailTunnels</c>), a pure function of the chunk position
/// and the seed: each chunk writes its own share of every line (<see cref="RailLinks.Near"/>) and station
/// (<see cref="StationStamp"/>) that reaches it, and the shares meet at the seams. First the clear lanes of every track
/// are marked, so no dressing closes a line; then every tunnel's shell turns fluid to cobblestone (nothing floods in)
/// and its five-by-four bore is dug; then the floor under the bed is made whole (a plank deck where the plan found open
/// cave, cobblestone ballast where a step of the climb cut it), a trestle's edges get fence rails, a timber frame stands
/// every <see cref="RailTunnelConfig.FrameStep"/> (two posts and a lintel, legs down to the ground under a deck, a
/// lantern now and then on a live line), cobwebs gather in the corners, and a collapsed span's bore is heaped with
/// rubble. The far LOD draws none.
/// </summary>
public static class RailTunnelStamp
{
    private const ulong WebSalt = 0x7A17UL;
    private const ulong RubbleSalt = 0x7A18UL;

    // Facing states (north, south, west, east): a beam's model runs along Z at north
    private const byte AlongZ = 0;
    private const byte AlongX = 2;
    private const byte Upright = Placement.UprightHollow;

    /// <summary>Blocks the stamp writes besides the outposts' timber; resolved once.</summary>
    internal static readonly ushort Cobblestone, Gravel, Stone;

    [ThreadStatic] private static bool[]? t_keep;

    static RailTunnelStamp()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Cobblestone = Block("cobblestone");
        Gravel = Block("gravel");
        Stone = Block("stone");
    }

    /// <summary>The world-y band the railways can write: over the barrier, under the tallest ground in reach.</summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(WorldGenerationConfig.BarrierTopY + 1, neighborhoodMaxHeight);

    /// <summary>Builds this chunk's share of every line and station that reaches it. Only a chunk holding a line's floor,
    /// fence or legs reads its plan, which lies inside the plan's band (<see cref="RailPlans.Band"/>).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!RailNodes.Active) return;
        var top = worldY0 + Chunk.Size - 1;
        List<RailLink>? links = null;
        foreach (var link in RailLinks.Near(worldX0, worldZ0, worldY0, top)) (links ??= []).Add(link);
        var stations = StationStamp.Near(worldX0, worldY0, worldZ0);
        if (links == null && stations == null) return;

        var chunk = new RailTarget(blocks, state, worldX0, worldY0, worldZ0, t_keep ??= new bool[Chunk.BlockCount]);
        if (links != null)
            foreach (var link in links)
            foreach (var sample in link.Samples)
                if (chunk.Near(sample.Point.X, sample.Point.Z, 2f))
                    chunk.KeepClear(sample.Point, sample.Normal);
        if (stations != null)
            foreach (var (node, mask) in stations)
            foreach (var span in StationLayout.Spans(node, mask))
                chunk.KeepClear(span);

        if (links != null)
        {
            foreach (var link in links) Shell(ref chunk, link);
            foreach (var link in links) Bore(ref chunk, link);
        }
        if (stations != null)
            foreach (var (node, mask) in stations)
                StationStamp.Carve(ref chunk, node, mask);
        if (links != null)
            foreach (var link in links)
                Dress(ref chunk, link);
        if (stations != null)
            foreach (var (node, mask) in stations)
                StationStamp.Dress(ref chunk, node, mask);
        state = chunk.State;
    }

    private const float Half = RailTunnelConfig.TunnelHalfWidth;
    private const float ShellHalf = Half + RailTunnelConfig.ShellExtra;
    private const float Step = 0.5f;

    // Fluid in the tunnel's shell turns to cobblestone, so a line through a lake or past lava stays dry
    private static void Shell(ref RailTarget chunk, RailLink link)
    {
        foreach (var sample in link.Samples)
        {
            if (!chunk.Near(sample.Point.X, sample.Point.Z, ShellHalf + 1f)) continue;
            var ground = sample.Ground;
            for (var across = -ShellHalf; across <= ShellHalf + 1e-3f; across += Step)
            {
                var (x, z) = sample.Column(across);
                for (var y = ground; y <= ground + RailTunnelConfig.TunnelHeight + 1; y++)
                    if (chunk.Holds(x, y, z) && BlockType.IsFluid(chunk.At(x, y, z)))
                        chunk.Set(x, y, z, Cobblestone);
            }
        }
    }

    // The bore: five wide, TunnelHeight rows over the cell under the bed
    private static void Bore(ref RailTarget chunk, RailLink link)
    {
        foreach (var sample in link.Samples)
        {
            if (!chunk.Near(sample.Point.X, sample.Point.Z, Half + 1f)) continue;
            var ground = sample.Ground;
            for (var across = -Half; across <= Half + 1e-3f; across += Step)
            {
                var (x, z) = sample.Column(across);
                for (var y = ground + 1; y <= ground + RailTunnelConfig.TunnelHeight; y++)
                    chunk.Set(x, y, z, BlockType.Air);
            }
        }
    }

    private static void Dress(ref RailTarget chunk, RailLink link)
    {
        RailPlan? plan = null;
        var samples = link.Samples;

        // The floor under the bed made whole (a deck over open cave, ballast where a step cut it), a trestle's rails
        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            if (!chunk.Near(sample.Point.X, sample.Point.Z, Half + 1f)) continue;
            var ground = sample.Ground;
            if (ground + 1 < chunk.Y0 || ground > chunk.Y0 + Chunk.Size - 1) continue;
            plan ??= RailPlans.Of(link);
            var open = plan.Open.Length > i && plan.Open[i];
            for (var across = -Half; across <= Half + 1e-3f; across += Step)
            {
                var (x, z) = sample.Column(across);
                if (chunk.Holds(x, ground, z) && !chunk.Kept(x, ground, z) && !BlockType.IsSolid(chunk.At(x, ground, z)))
                    chunk.Set(x, ground, z, open ? OutpostStamp.Planks : Cobblestone);
            }
            if (!open || link.Collapsed[sample.Span]) continue;
            foreach (var side in Sides)
            {
                var (x, z) = sample.Column(side * 2f);
                if (chunk.Holds(x, ground + 1, z) && chunk.At(x, ground + 1, z) == BlockType.Air)
                    chunk.Dress(x, ground + 1, z, OutpostStamp.Fence);
            }
        }

        // Cobwebs in the bore's upper corners, thick on a dead line
        var webChance = link.Dead ? RailTunnelConfig.DeadWebChance : RailTunnelConfig.WebChance;
        foreach (var sample in samples)
        {
            if (!chunk.Near(sample.Point.X, sample.Point.Z, Half + 1f) || link.Collapsed[sample.Span]) continue;
            var ground = sample.Ground;
            foreach (var side in Sides)
            {
                var (x, z) = sample.Column(side * 2f);
                for (var y = ground + RailTunnelConfig.TunnelHeight - 1; y <= ground + RailTunnelConfig.TunnelHeight; y++)
                    if (chunk.Holds(x, y, z) && chunk.At(x, y, z) == BlockType.Air
                                             && SplitMix64.Unit(HellBiomes.Hash(x, y, z, WebSalt), 0) < webChance)
                        chunk.Dress(x, y, z, OutpostStamp.Cobweb);
            }
        }

        // The frames, their legs under a deck, and a lantern under some lintels
        for (var i = 0; i < samples.Length; i++)
        {
            var sample = samples[i];
            if (!chunk.Near(sample.Point.X, sample.Point.Z, Half + 1f)) continue;
            var frame = RailPlans.FrameAt(link, i);
            if (frame < 0 || link.Collapsed[sample.Span]) continue;
            Frame(ref chunk, link, sample, frame, ref plan);
        }

        // A collapse heaps its span's bore with rubble, the top row only in places, short of its joints so the spans
        // either side keep their room
        foreach (var sample in samples)
        {
            if (!link.Collapsed[sample.Span] || !chunk.Near(sample.Point.X, sample.Point.Z, Half + 1f)) continue;
            if (sample.Distance < link.Joints[sample.Span] + RubbleMargin
                || sample.Distance > link.Joints[sample.Span + 1] - RubbleMargin)
                continue;
            var ground = sample.Ground;
            for (var across = -Half; across <= Half + 1e-3f; across += Step)
            {
                var (x, z) = sample.Column(across);
                for (var y = ground + 1; y <= ground + RailTunnelConfig.TunnelHeight; y++)
                {
                    if (!chunk.Holds(x, y, z)) continue;
                    var roll = SplitMix64.Unit(HellBiomes.Hash(x, y, z, RubbleSalt), 0);
                    if (y == ground + RailTunnelConfig.TunnelHeight && roll < 0.5f) continue;
                    chunk.Set(x, y, z, roll < 0.3f ? Gravel : roll < 0.7f ? Cobblestone : Stone);
                }
            }
        }
    }

    private static readonly float[] Sides = [-1f, 1f];

    // How far short of a collapsed span's joints its rubble stops, blocks: past a bore's half width and a cart's length
    private const float RubbleMargin = Half + 1f;

    private static void Frame(ref RailTarget chunk, RailLink link, RailSample sample, int frame, ref RailPlan? plan)
    {
        var ground = sample.Ground;
        var lintel = ground + RailTunnelConfig.TunnelHeight;
        // The lintel runs across the track: along whichever axis the track's normal is nearer
        var across = MathF.Abs(sample.Normal.X) >= MathF.Abs(sample.Normal.Y) ? AlongX : AlongZ;
        foreach (var side in Sides)
        {
            var (x, z) = sample.Column(side * 2f);
            for (var y = ground + 1; y < lintel; y++) chunk.Dress(x, y, z, OutpostStamp.Beam, Upright);
        }
        for (var offset = -2f; offset <= 2f + 1e-3f; offset += Step)
        {
            var (x, z) = sample.Column(offset);
            chunk.Dress(x, lintel, z, OutpostStamp.Beam, across);
        }

        if (!link.Dead && frame % RailTunnelConfig.LanternEveryFrames == 0)
        {
            var offset = frame / RailTunnelConfig.LanternEveryFrames % 2 == 0 ? 1.4f : -1.4f;
            var (x, z) = sample.Column(offset);
            if (chunk.Holds(x, lintel - 1, z) && chunk.At(x, lintel - 1, z) == BlockType.Air && !chunk.Kept(x, lintel - 1, z))
            {
                chunk.Set(x, lintel, z, OutpostStamp.Beam, across);
                chunk.Set(x, lintel - 1, z, OutpostStamp.Lantern);
            }
        }

        // Legs under a trestle's deck, down to the ground the plan found
        foreach (var side in Sides)
        {
            var (x, z) = sample.Column(side * 2f);
            var reaches = false;
            for (var y = ground - 1; y >= ground - 1 - RailTunnelConfig.MaxPropDrop; y--)
                if (chunk.Holds(x, y, z)) reaches = true;
            if (!reaches) continue;
            plan ??= RailPlans.Of(link);
            var legs = side > 0 ? plan.LegLeft : plan.LegRight;
            var drop = frame < legs.Length ? legs[frame] : -1;
            for (var k = 0; k < drop; k++)
                if (chunk.Holds(x, ground - 1 - k, z) && !BlockType.IsSolid(chunk.At(x, ground - 1 - k, z)))
                    chunk.Set(x, ground - 1 - k, z, OutpostStamp.Beam, Upright);
        }
    }
}
