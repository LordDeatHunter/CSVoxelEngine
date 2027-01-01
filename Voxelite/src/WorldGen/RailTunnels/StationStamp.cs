using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Outposts;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// A station room's share of a chunk (<see cref="StationLayout"/> for its shape): the room dug with its shell kept dry
/// and its floor whole, the platform raised along its near side, timber posts down both walls under beams across the
/// roof, hanging and standing lanterns, crates and ore crates of the station's depth along the platform's back
/// with one station chest, a buffer stop at the end of any track no line leaves from, and at a terminus a rich ore face
/// in the walls past its buffer. A pure function of the station and the cell.
/// </summary>
internal static class StationStamp
{
    private const ulong CrateSalt = 0x7A19UL;
    private const ulong VeinSalt = 0x7A1AUL;

    private const byte AlongZ = 0;
    private const byte AlongX = 2;
    private const byte Upright = Placement.UprightHollow;
    private const byte Standing = 1;

    // The posts and roof beams stand every this many cells along, the middle one left out (an outpost's gallery comes in
    // there)
    private const int PostStep = 6;

    private static readonly ushort Buffer, WoodenCrate, ToolCrate, ProvisionCrate;

    // Each metal's ore crate and the ore block a vein of it shows
    private static readonly Dictionary<ushort, ushort> OreOfCrate;
    private static readonly ushort CoalOre;

    static StationStamp()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Buffer = Block("buffer_stop");
        WoodenCrate = Block("wooden_crate");
        ToolCrate = Block("tool_crate");
        ProvisionCrate = Block("provision_crate");
        CoalOre = Block("coal_ore");
        OreOfCrate = new Dictionary<ushort, ushort>
        {
            [Block("ore_crate_copper")] = Block("malachite_ore"),
            [Block("ore_crate_tin")] = Block("cassiterite_ore"),
            [Block("ore_crate_lead")] = Block("galena_ore"),
            [Block("ore_crate_iron")] = Block("hematite_ore"),
            [Block("ore_crate_silver")] = Block("argentite_ore"),
            [Block("ore_crate_gold")] = Block("gold_ore"),
        };
    }

    /// <summary>The built stations whose room (shell and ore face included) reaches the chunk, with their link masks;
    /// null when none does.</summary>
    public static List<(RailNode Node, int Links)>? Near(int worldX0, int worldY0, int worldZ0)
    {
        List<(RailNode, int)>? found = null;
        foreach (var (cx, cz) in RailNodes.CellsNear(worldX0, worldZ0))
        {
            if (!RailNodes.TryGetStation(cx, cz, out var node, out var links)) continue;
            if (node.BedY - 2 > worldY0 + Chunk.Size - 1 || node.BedY + StationLayout.Height + 1 < worldY0) continue;
            var (minX, minZ, maxX, maxZ) = StationLayout.Footprint(node);
            if (RailNodes.ChunkMeets(worldX0, worldZ0, minX - 2, minZ - 2, maxX + 2, maxZ + 2)) (found ??= []).Add((node, links));
        }
        return found;
    }

    /// <summary>Digs the room: its shell's fluid turned to cobblestone, its air, and planks wherever its floor is open.</summary>
    public static void Carve(ref RailTarget chunk, RailNode node, int links)
    {
        const int halfLength = StationLayout.HalfLength, halfDepth = StationLayout.HalfDepth;
        var bed = node.BedY;
        for (var u = -halfLength - 1; u <= halfLength + 1; u++)
        for (var v = -halfDepth - 1; v <= halfDepth + 1; v++)
        {
            var (x, z) = node.Column(u, v);
            if (!chunk.Near(x, z, 0f)) continue;
            var inner = Math.Abs(u) <= halfLength && Math.Abs(v) <= halfDepth;
            for (var y = bed - 1; y <= bed + StationLayout.Height; y++)
            {
                if (!chunk.Holds(x, y, z)) continue;
                var id = chunk.At(x, y, z);
                if (!inner || y == bed - 1 || y == bed + StationLayout.Height)
                {
                    if (BlockType.IsFluid(id)) chunk.Set(x, y, z, RailTunnelStamp.Cobblestone);
                    else if (inner && y == bed - 1 && !BlockType.IsSolid(id)) chunk.Set(x, y, z, OutpostStamp.Planks);
                    continue;
                }
                chunk.Set(x, y, z, BlockType.Air);
            }
        }
    }

    /// <summary>Dresses the room: platform, timber, lanterns, crates and chest, buffer stops and a terminus's ore face.</summary>
    public static void Dress(ref RailTarget chunk, RailNode node, int links)
    {
        const int halfLength = StationLayout.HalfLength, halfDepth = StationLayout.HalfDepth;
        var bed = node.BedY;
        var beam = node.AlongX ? AlongZ : AlongX;

        for (var u = -halfLength; u <= halfLength; u++)
        for (var v = -halfDepth; v <= StationLayout.PlatformEdge; v++)
        {
            var (x, z) = node.Column(u, v);
            chunk.Dress(x, bed, z, OutpostStamp.Planks);
        }

        for (var u = -halfLength + 2; u <= halfLength - 2; u += PostStep)
        {
            if (u == 0) continue;
            for (var v = -halfDepth; v <= halfDepth; v++)
            {
                var (x, z) = node.Column(u, v);
                chunk.Dress(x, bed + StationLayout.Height - 1, z, OutpostStamp.Beam, beam);
            }
            foreach (var v in (ReadOnlySpan<int>)[-halfDepth, halfDepth])
            {
                var (x, z) = node.Column(u, v);
                for (var y = v < 0 ? bed + 1 : bed; y < bed + StationLayout.Height - 1; y++)
                    chunk.Dress(x, y, z, OutpostStamp.Beam, Upright);
            }
            // A lantern hangs from every other beam over the platform
            if ((u + halfLength) / PostStep % 2 == 1)
            {
                var (x, z) = node.Column(u, -3);
                chunk.Dress(x, bed + StationLayout.Height - 2, z, OutpostStamp.Lantern);
            }
        }
        foreach (var u in (ReadOnlySpan<int>)[-9, 9])
        {
            var (x, z) = node.Column(u, -4);
            chunk.Dress(x, bed + 1, z, OutpostStamp.Lantern, Standing);
        }

        Goods(ref chunk, node);

        var terminus = StationLayout.IsTerminus(node, links);
        if (terminus)
        {
            var dead = StationLayout.DeadEndSign(node, links);
            var (bx, bz) = node.Column(dead * (StationLayout.TerminusEnd + 1), 0);
            chunk.Dress(bx, bed, bz, Buffer);
            Vein(ref chunk, node, dead);
            return;
        }
        var (plus, minus) = StationLayout.PortsUsed(node, links);
        foreach (var sign in (ReadOnlySpan<int>)[1, -1])
        {
            if (sign > 0 ? plus : minus) continue;
            var (x, z) = node.Column(sign * (RailTunnelConfig.PortReach + 1), 0);
            chunk.Dress(x, bed, z, Buffer);
        }
    }

    // Crates and ore crates along the platform's back, and one station chest
    private static void Goods(ref RailTarget chunk, RailNode node)
    {
        var bed = node.BedY;
        var chestAt = -16 + (int)(SplitMix64.Unit(node.Hash ^ CrateSalt, 0) * 32);
        if (chestAt % PostStep == 2 || Math.Abs(chestAt) <= 2) chestAt++;
        for (var u = -StationLayout.HalfLength + 3; u <= StationLayout.HalfLength - 3; u++)
        {
            // Off the posts' columns, and clear of where an outpost's gallery comes out on the platform
            if ((u + StationLayout.HalfLength) % PostStep == 2 || Math.Abs(u) <= 2) continue;
            var (x, z) = node.Column(u, -StationLayout.HalfDepth);
            if (!chunk.Holds(x, bed + 1, z)) continue;
            if (u == chestAt)
            {
                chunk.Dress(x, bed + 1, z, OutpostStamp.Chest, (byte)((node.Hash >> 11) & 3));
                continue;
            }
            var hash = HellBiomes.Hash(x, bed + 1, z, CrateSalt);
            if (SplitMix64.Unit(hash, 0) >= 0.35f) continue;
            var roll = SplitMix64.Unit(hash, 1);
            var facing = (byte)((hash >> 20) & 3);
            var (id, state) = roll < 0.45f ? (OutpostCrates.OresAt(bed, SplitMix64.Unit(hash, 2)), (byte)((hash >> 24) & 1))
                : roll < 0.6f ? (OutpostCrates.Coal, (byte)0)
                : roll < 0.8f ? (WoodenCrate, facing)
                : roll < 0.92f ? (ProvisionCrate, facing)
                : (ToolCrate, facing);
            chunk.Dress(x, bed + 1, z, id, state);
        }
    }

    // A terminus ends at a rich vein: past its buffer, the walls and the end face are thick with the ore of its depth
    private static void Vein(ref RailTarget chunk, RailNode node, int dead)
    {
        const int halfLength = StationLayout.HalfLength, halfDepth = StationLayout.HalfDepth;
        var bed = node.BedY;
        var veinCrate = OutpostCrates.OresAt(bed, SplitMix64.Unit(node.Hash ^ VeinSalt, 0));
        var ore = OreOfCrate.GetValueOrDefault(veinCrate, CoalOre);
        for (var u = StationLayout.TerminusEnd - 4; u <= halfLength + 1; u++)
        for (var v = -halfDepth - 1; v <= halfDepth + 1; v++)
        {
            var wall = Math.Abs(v) == halfDepth + 1 || u == halfLength + 1;
            if (!wall) continue;
            var (x, z) = node.Column(dead * u, v);
            for (var y = bed; y < bed + StationLayout.Height; y++)
            {
                if (!chunk.Holds(x, y, z) || !BlockType.IsSolid(chunk.At(x, y, z))) continue;
                var hash = HellBiomes.Hash(x, y, z, VeinSalt);
                if (SplitMix64.Unit(hash, 0) >= RailTunnelConfig.VeinShare) continue;
                chunk.Set(x, y, z, SplitMix64.Unit(hash, 1) < 0.2f ? CoalOre : ore);
            }
        }
        // What the last miners dug, waiting at the face
        foreach (var v in (ReadOnlySpan<int>)[1, 2, 4])
        {
            var (x, z) = node.Column(dead * halfLength, v);
            chunk.Dress(x, bed, z, veinCrate, (byte)(v & 1));
        }
    }
}
