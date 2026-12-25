using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.RailTunnels;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// Stamps the abandoned outposts (<see cref="OutpostSites"/>) into a chunk, a pure function of the chunk position and
/// the world seed: each chunk writes its own share of every outpost that reaches it and the shares meet at the seams.
/// The hall is cleared and propped (timber posts on a grid from its floor to its roof, a beam at each post's head, a
/// standing lantern at some feet, cobwebs under the shell, planks wherever its floor lies over open cave); the
/// galleries are dug three wide and <see cref="OutpostConfig.GalleryHeight"/> high with a post-beam-post frame every few blocks, a lantern under some, and
/// where their floor is open cave a plank deck with fence rails, props down to the ground under the frames, and ropes
/// off a bridge's side and past an open end; the huts are template stamps on the hall's floor; worm cracks wander off the
/// hall's wall between the galleries into the caves round it. The far LOD draws none.
/// </summary>
public static class OutpostStamp
{
    private const ulong WebSalt = 0x0B53UL;
    private const ulong LanternSalt = 0x0B54UL;
    private const ulong ShrineSalt = 0x0B55UL;

    // Facing states (the engine's north, south, west, east order): a beam's model runs along Z at north
    private const byte AlongZ = 0;
    private const byte AlongX = 2;
    // A beam stood on end (a post): Placement.UprightHollow
    private const byte Upright = Placement.UprightHollow;
    // A lantern's state bit 0: standing on the floor instead of hanging
    private const byte Standing = 1;

    /// <summary>Blocks the stamp writes; resolved once in the static constructor.</summary>
    public static readonly ushort Beam, Planks, Fence, Rope, Lantern, Cobweb, Chest;

    static OutpostStamp()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Beam = Block("oak_support_beam");
        Planks = Block("oak_planks");
        Fence = Block("oak_fence");
        Rope = Block("rope");
        Lantern = BlockType.LitId(Block("lantern"));
        Cobweb = Block("cobweb");
        Chest = Block("outpost_chest");
    }

    /// <summary>The world-y band an outpost can write: above the barrier, below the tallest ground in reach (the hall
    /// keeps its cover, and a gallery runs at the hall's floor).</summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(WorldGenerationConfig.BarrierTopY + 1, neighborhoodMaxHeight);

    /// <summary>Builds this chunk's share of every outpost that reaches it. A chunk outside a site's <see
    /// cref="OutpostPlans.GalleryBand"/> skips its galleries, which write nothing there, so it never reads the plan;
    /// <paramref name="stampGates"/> false (the ungated test path) digs them in every chunk.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0,
        bool stampGates = true)
    {
        var chunkMin = new Vector3(worldX0, worldY0, worldZ0);
        var chunkMax = chunkMin + new Vector3(Chunk.Size);
        foreach (var (cellX, cellZ) in OutpostSites.CellsReaching(worldX0, worldZ0))
        {
            if (!OutpostSites.TryGetSite(cellX, cellZ, out var site) || !OutpostSites.Reaches(site, worldX0, worldZ0))
                continue;
            // The cracks first, so the hall's own dressing (its webs, its planks over open cave) wins where they meet
            foreach (var crack in site.Cracks)
            {
                if (!crack.Intersects(chunkMin, chunkMax)) continue;
                foreach (var node in crack.Nodes)
                    WormCarver.CarveNode(blocks, column, worldX0, worldY0, worldZ0, node);
            }
            var chunk = new Target(blocks, state, worldX0, worldY0, worldZ0);
            DigHall(ref chunk, site);
            var lead = RailNodes.LeadOf(site);
            if (!stampGates || OutpostPlans.GalleryBand(site).Reaches(worldY0))
            {
                // The gallery that opens into the outpost's railway station ends on its platform, bare
                var stationGallery = lead == OutpostLead.Station ? RailNodes.Spot(site.CellX, site.CellZ)!.Gallery : -1;
                var bridges = OutpostPlans.Of(site);
                for (var i = 0; i < bridges.Length; i++)
                    DigGallery(ref chunk, site, site.Galleries[i], bridges[i], i == stationGallery);
            }
            state = chunk.State;
            for (var h = 0; h < site.Huts.Length; h++)
            {
                var hut = site.Huts[h];
                // An outpost that leads to a waystone keeps it where its first hut would stand
                if (h == 0 && lead == OutpostLead.Waystone && ShrineOf(site) is { } shrine) hut = shrine;
                if (!StructureStamper.Stamp(blocks, ref state, worldX0, worldY0, worldZ0, hut.Template, hut.Turns,
                        hut.OriginX, hut.OriginY, hut.OriginZ, int.MinValue, int.MaxValue))
                    continue;
                // A template's ore crates become the ore this outpost's depth holds
                OutpostCrates.MatchOres(blocks, ref state, site, hut, worldX0, worldY0, worldZ0);
            }
        }
    }

    /// <summary>
    /// The waystone shrine of an outpost that leads to one (<see cref="RailNodes.LeadOf"/>): an outpost satellite
    /// template stood where its first hut would, on the hall's floor, turned and picked by the site's hash. Null only
    /// when no hut spot or no outpost satellite exists.
    /// </summary>
    public static OutpostHut? ShrineOf(OutpostSite site)
    {
        if (site.Huts.Length == 0) return null;
        var roll = SplitMix64.Unit(site.Hash ^ ShrineSalt, 0);
        if (!StructureRegistry.TryPick(StructureKind.Outpost, null, roll, out var template, satellite: true)) return null;
        var hut = site.Huts[0];
        var centerX = hut.OriginX + hut.Template.Size / 2;
        var centerZ = hut.OriginZ + hut.Template.Size / 2;
        return new OutpostHut(template, (int)((site.Hash >> 13) & 3), StructureStamper.OriginOf(centerX, template),
            site.FloorY - template.GroundLayer, StructureStamper.OriginOf(centerZ, template));
    }

    // The chunk being written: world cells in, clipped to the chunk
    private struct Target(ushort[] blocks, byte[]? state, int x0, int y0, int z0)
    {
        public byte[]? State = state;
        public readonly int X0 = x0, Y0 = y0, Z0 = z0;

        public readonly bool Holds(int x, int y, int z) =>
            (uint)(x - X0) < Chunk.Size && (uint)(y - Y0) < Chunk.Size && (uint)(z - Z0) < Chunk.Size;

        public readonly ushort At(int x, int y, int z) => blocks[Chunk.Idx(x - X0, y - Y0, z - Z0)];

        public void Set(int x, int y, int z, ushort id, byte cellState = 0)
        {
            if (!Holds(x, y, z)) return;
            var index = Chunk.Idx(x - X0, y - Y0, z - Z0);
            blocks[index] = id;
            // Assign, never keep: the block id decides what the state byte means
            if (State != null || cellState != 0) (State ??= new byte[Chunk.BlockCount])[index] = cellState;
        }
    }

    private static void DigHall(ref Target chunk, OutpostSite site)
    {
        const float grow = 1f + OutpostConfig.WarpAmplitude;
        var xMin = Math.Max(chunk.X0, (int)MathF.Floor(site.Center.X - site.RadiusX * grow) - 1);
        var xMax = Math.Min(chunk.X0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.X + site.RadiusX * grow) + 1);
        var zMin = Math.Max(chunk.Z0, (int)MathF.Floor(site.Center.Z - site.RadiusZ * grow) - 1);
        var zMax = Math.Min(chunk.Z0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.Z + site.RadiusZ * grow) + 1);
        var yMin = Math.Max(chunk.Y0, site.FloorY);
        var yMax = Math.Min(chunk.Y0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.Y + site.RadiusUp * grow) + 1);
        var under = site.FloorY - 1;
        var holdsUnder = under >= chunk.Y0 && under < chunk.Y0 + Chunk.Size;
        if (xMin > xMax || zMin > zMax || (yMin > yMax && !holdsUnder)) return;

        for (var x = xMin; x <= xMax; x++)
        for (var z = zMin; z <= zMax; z++)
        {
            // The floor under the hall: planks wherever it lies over open cave
            if (holdsUnder && site.Holds(x, site.FloorY, z) && !BlockType.IsSolid(chunk.At(x, under, z)))
                chunk.Set(x, under, z, Planks);

            for (var y = yMin; y <= yMax; y++)
            {
                if (!site.Holds(x, y, z)) continue;
                var (id, cellState) = HallCell(site, x, y, z);
                chunk.Set(x, y, z, id, cellState);
            }
        }
    }

    /// <summary>
    /// What a hall cell holds: a timber post in a prop's column, a beam beside a post's head, a standing lantern at
    /// some props' feet, a cobweb now and then under the shell, else air.
    /// </summary>
    internal static (ushort Id, byte State) HallCell(OutpostSite site, int x, int y, int z)
    {
        if (IsPropColumn(site, x, z)) return (Beam, Upright);
        // A beam either side of a post's head: the cell under the roof beside the post's top cell
        if (!site.Holds(x, y + 1, z)
            && ((IsPropColumn(site, x - 1, z) && site.Holds(x - 1, y, z)) || (IsPropColumn(site, x + 1, z) && site.Holds(x + 1, y, z))))
            return (Beam, AlongX);
        if (y == site.FloorY && IsPropColumn(site, x, z - 1) && site.Holds(x, y + 1, z)
            && SplitMix64.Unit(HellBiomes.Hash(x, y, z, LanternSalt), 0) < OutpostConfig.HallLanternChance)
            return (Lantern, Standing);
        if (CrateConfig.Enabled && OutpostCrates.HallHolds(site, x, y, z)) return OutpostCrates.CrateAt(site, x, y, z);
        if (y > site.FloorY + 1 && site.ShellDistance(x, y, z) > 0.8f
                                && SplitMix64.Unit(HellBiomes.Hash(x, y, z, WebSalt), 0) < OutpostConfig.HallWebChance)
            return (Cobweb, 0);
        return (BlockType.Air, 0);
    }

    /// <summary>Whether a timber prop stands in the hall's column (x, z): a point of the prop grid (which keeps off
    /// the gallery lanes through the center) whose foot is on the hall's own floor, so no prop starts in mid-air where
    /// the shell bulges out over a cave.</summary>
    internal static bool IsPropColumn(OutpostSite site, int x, int z)
    {
        const int grid = OutpostConfig.PostGrid;
        return Mod(x - site.CenterX, grid) == grid / 2 && Mod(z - site.CenterZ, grid) == grid / 2
                                                       && site.Holds(x, site.FloorY, z);
    }

    private static int Mod(int value, int by) => ((value % by) + by) % by;

    private static void DigGallery(ref Target chunk, OutpostSite site, OutpostGallery gallery, OutpostBridge bridge,
        bool opensOnStation)
    {
        var floor = site.FloorY;
        // A frame's beam runs across the gallery
        var across = gallery.DirX != 0 ? AlongZ : AlongX;
        for (var t = gallery.Start; t <= gallery.End; t++)
        {
            var frame = t % OutpostConfig.FrameStep == 0;
            var ropeHere = t == bridge.SideRopeStep;
            var crateSide = CrateConfig.Enabled ? OutpostCrates.GallerySide(site, gallery, bridge, t) : 0;
            for (var side = -1; side <= 1; side++)
            {
                var (x, z) = gallery.Column(site.CenterX, site.CenterZ, t, side);
                var decked = (bridge.Open[t] & (1 << (side + 1))) != 0;
                // The deck: planks wherever the floor under the lane is open cave (the cell's own content decides)
                if (chunk.Holds(x, floor - 1, z) && !site.Holds(x, floor, z) && !BlockType.IsSolid(chunk.At(x, floor - 1, z)))
                    chunk.Set(x, floor - 1, z, Planks);

                for (var h = 0; h < OutpostConfig.GalleryHeight; h++)
                {
                    if (site.Holds(x, floor + h, z)) continue;
                    // An ore crate against the wall of a bay, on the lane's solid floor
                    var (id, cellState) = h == 0 && side != 0 && side == crateSide
                        ? OutpostCrates.CrateAt(site, x, floor, z)
                        : GalleryCell(gallery, t, side, h, frame, decked, ropeHere, across, x, floor + h, z);
                    chunk.Set(x, floor + h, z, id, cellState);
                }

                // A prop under a bridge's frame, down to the ground the plan found
                var drop = side == 0 || !frame ? -1 : side < 0 ? bridge.DropLeft[t] : bridge.DropRight[t];
                for (var k = 0; k < drop; k++)
                    if (chunk.Holds(x, floor - 2 - k, z) && !BlockType.IsSolid(chunk.At(x, floor - 2 - k, z)))
                        chunk.Set(x, floor - 2 - k, z, Beam, Upright);
            }

            if (ropeHere)
                HangRope(ref chunk, gallery.Column(site.CenterX, site.CenterZ, t, gallery.RopeSide * 2), floor,
                    bridge.SideRopeLength, across);
        }

        var (endX, endZ) = gallery.Column(site.CenterX, site.CenterZ, gallery.End, 0);
        if (opensOnStation) return;
        if (bridge.EndChest) chunk.Set(endX, floor, endZ, Chest, (byte)((site.Hash >> 9) & 3));
        if (bridge.EndRopeLength > 0)
            HangRope(ref chunk, gallery.Column(site.CenterX, site.CenterZ, gallery.End + 1, 0), floor, bridge.EndRopeLength,
                gallery.DirX != 0 ? AlongX : AlongZ);
    }

    // What a gallery cell holds at step t, lane side, h cells over the floor
    private static (ushort Id, byte State) GalleryCell(OutpostGallery gallery, int t, int side, int h, bool frame,
        bool decked, bool ropeHere, byte across, int x, int y, int z)
    {
        if (frame)
        {
            if (h == OutpostConfig.GalleryHeight - 1) return (Beam, across);
            // The post on the side a rope hangs off is left out, so the deck opens onto the rope
            if (side != 0) return ropeHere && side == gallery.RopeSide ? (BlockType.Air, (byte)0) : (Beam, Upright);
            if (h == OutpostConfig.GalleryHeight - 2 && t / OutpostConfig.FrameStep % OutpostConfig.LanternEveryFrames == 0) return (Lantern, 0);
            return (BlockType.Air, 0);
        }

        // A bridge's edges are railed
        if (h == 0 && side != 0 && decked) return (Fence, 0);
        if (h == OutpostConfig.GalleryHeight - 1 && SplitMix64.Unit(HellBiomes.Hash(x, y, z, WebSalt), 0) < OutpostConfig.GalleryWebChance)
            return (Cobweb, 0);
        return (BlockType.Air, 0);
    }

    // A rope down a column from under a beam stub at the gallery's roof row: every cell hangs from the one over it
    private static void HangRope(ref Target chunk, (int X, int Z) column, int floor, int length, byte beamAxis)
    {
        chunk.Set(column.X, floor + OutpostConfig.GalleryHeight - 1, column.Z, Beam, beamAxis);
        for (var k = 0; k < length; k++)
            chunk.Set(column.X, floor + OutpostConfig.GalleryHeight - 2 - k, column.Z, Rope);
    }
}
