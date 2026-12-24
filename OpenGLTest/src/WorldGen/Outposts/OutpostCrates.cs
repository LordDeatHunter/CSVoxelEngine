using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// The raw ore crates of an abandoned outpost (tuning <see cref="CrateConfig"/>), every answer a pure function of
/// the site, the cell and the seed: which ore the miners worked (<see cref="SiteOre"/>, an ore whose veins lie at the
/// hall's depth, <see cref="OresAt"/>), what the crate in a cell holds (<see cref="CrateAt"/>: mostly that ore, else
/// coal or another ore of the depth, heaped or filled to the rim), and where they stand: round the feet of the
/// hall's inner props (<see cref="HallHolds"/>), in a gallery's bays against a wall (<see cref="GallerySide"/>), and
/// wherever a hut's template stands one (<see cref="MatchOres"/> turns it into the site's).
/// </summary>
public static class OutpostCrates
{
    private const ulong SiteSalt = 0x0C2A7E01UL;
    private const ulong PickSalt = 0x0C2A7E02UL;
    private const ulong HallSalt = 0x0C2A7E03UL;
    private const ulong GallerySalt = 0x0C2A7E04UL;

    // An ore crate's state byte is its stage: heaped, or filled to the rim
    private const byte Heaped = 0;
    private const byte ToTheRim = 1;

    // Each ore's crate, the world-y band its veins lie in (the generators' own bounds) and its weight among the
    // ores of a depth: the commoner metals fill more crates
    private static readonly (ushort Crate, int MinY, int MaxY, int Weight)[] Ores;

    /// <summary>The coal crate: coal lies at every depth, so it is also what a template names for "an ore crate".</summary>
    public static readonly ushort Coal;

    static OutpostCrates()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Coal = Block("ore_crate_coal");
        Ores =
        [
            (Block("ore_crate_copper"), int.MinValue, int.MaxValue, 5),
            (Block("ore_crate_tin"), WorldGenerationConfig.TinMinY, WorldGenerationConfig.TinMaxY, 5),
            (Block("ore_crate_lead"), WorldGenerationConfig.LeadMinY, WorldGenerationConfig.LeadMaxY, 4),
            (Block("ore_crate_iron"), int.MinValue, WorldGenerationConfig.HematiteMaxY, 3),
            (Block("ore_crate_silver"), WorldGenerationConfig.SilverMinY, WorldGenerationConfig.SilverMaxY, 2),
            (Block("ore_crate_gold"), WorldGenerationConfig.GoldMinY, WorldGenerationConfig.GoldMaxY, 1),
        ];
    }

    /// <summary>Whether <paramref name="id"/> is one of the ore crates (the coal crate included).</summary>
    public static bool IsOreCrate(ushort id)
    {
        if (id == Coal) return true;
        foreach (var ore in Ores)
            if (ore.Crate == id) return true;
        return false;
    }

    /// <summary>Whether the metal ore crate <paramref name="crate"/> is found at world row <paramref name="y"/>: its
    /// ore's veins lie there. False for anything else (coal has no band: it is found everywhere).</summary>
    public static bool FoundAt(ushort crate, int y)
    {
        foreach (var ore in Ores)
            if (ore.Crate == crate) return y >= ore.MinY && y <= ore.MaxY;
        return false;
    }

    /// <summary>The metal ore crate at world row <paramref name="y"/> for a 0..1 <paramref name="roll"/>: one whose
    /// veins lie at that row, by weight (copper lies everywhere, so there always is one).</summary>
    public static ushort OresAt(int y, float roll)
    {
        var total = 0;
        foreach (var ore in Ores)
            if (y >= ore.MinY && y <= ore.MaxY) total += ore.Weight;
        var pick = (int)(MathUtils.Clamp01(roll) * total);
        foreach (var ore in Ores)
        {
            if (y < ore.MinY || y > ore.MaxY) continue;
            pick -= ore.Weight;
            if (pick < 0) return ore.Crate;
        }
        return Ores[0].Crate;
    }

    /// <summary>The ore the miners of <paramref name="site"/> worked: most of its crates hold it.</summary>
    public static ushort SiteOre(OutpostSite site) =>
        OresAt(site.FloorY, SplitMix64.Unit(site.Hash ^ SiteSalt, 0));

    /// <summary>The ore crate of <paramref name="site"/> in world cell (x, y, z) and its state byte.</summary>
    public static (ushort Id, byte State) CrateAt(OutpostSite site, int x, int y, int z)
    {
        var hash = HellBiomes.Hash(x, y, z, PickSalt);
        var id = SplitMix64.Unit(hash, 0) < CrateConfig.SiteOreShare ? SiteOre(site)
            : SplitMix64.Unit(hash, 1) < CrateConfig.CoalShare ? Coal
            : OresAt(site.FloorY, SplitMix64.Unit(hash, 2));
        return (id, SplitMix64.Unit(hash, 3) < CrateConfig.LowHeapShare ? ToTheRim : Heaped);
    }

    /// <summary>
    /// Whether the hall cell (x, y, z) of <paramref name="site"/> holds an ore crate: a floor cell beside one of the
    /// props nearest the center (within <see cref="CrateConfig.HallPropReach"/> of it), off the gallery lanes that
    /// cross the center along the axes, with the hall open over it.
    /// </summary>
    public static bool HallHolds(OutpostSite site, int x, int y, int z)
    {
        if (y != site.FloorY) return false;
        // The lanes are three wide through the center
        if (Math.Abs(x - site.CenterX) < 2 || Math.Abs(z - site.CenterZ) < 2) return false;
        if (!BesideInnerProp(site, x, z) || !site.Holds(x, y + 1, z)) return false;
        return SplitMix64.Unit(HellBiomes.Hash(x, y, z, HallSalt), 0) < CrateConfig.HallOreChance;
    }

    private static bool BesideInnerProp(OutpostSite site, int x, int z)
    {
        const int reach = CrateConfig.HallPropReach;
        for (var px = x - 1; px <= x + 1; px++)
        for (var pz = z - 1; pz <= z + 1; pz++)
        {
            if (px == x && pz == z) continue;
            if (Math.Abs(px - site.CenterX) <= reach && Math.Abs(pz - site.CenterZ) <= reach
                                                     && OutpostStamp.IsPropColumn(site, px, pz))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The lane side (-1 left, 1 right) of <paramref name="gallery"/> that holds an ore crate at step
    /// <paramref name="t"/>, or 0 for none: only in the bay right after a timber frame, against a wall, and only on
    /// solid floor (never on a bridge's deck, where the plan found open cave under the lane). The middle lane and
    /// the far one stay clear, so a crate never closes a gallery.
    /// </summary>
    public static int GallerySide(OutpostSite site, OutpostGallery gallery, OutpostBridge bridge, int t)
    {
        if (t % OutpostConfig.FrameStep != 1) return 0;
        var hash = SplitMix64.Mix(site.Hash ^ GallerySalt ^ SplitMix64.Hash(gallery.DirX * 3 + gallery.DirZ, t, 0));
        if (SplitMix64.Unit(hash, 0) >= CrateConfig.GalleryOreChance) return 0;
        var side = (hash & 1) == 0 ? -1 : 1;
        return (bridge.Open[t] & (1 << (side + 1))) == 0 ? side : 0;
    }

    /// <summary>
    /// Turns every ore crate the template of <paramref name="hut"/> stood in this chunk into one of the site's
    /// (<see cref="CrateAt"/>): a template names the coal crate for "an ore crate here", and which ore it is follows
    /// the outpost's depth. A hall crate inside the hut's box is rewritten to what it already is.
    /// </summary>
    internal static void MatchOres(ushort[] blocks, ref byte[]? state, OutpostSite site, OutpostHut hut, int worldX0,
        int worldY0, int worldZ0)
    {
        var size = hut.Template.Size;
        var xLo = Math.Max(worldX0, hut.OriginX);
        var xHi = Math.Min(worldX0 + Chunk.Size - 1, hut.OriginX + size - 1);
        var zLo = Math.Max(worldZ0, hut.OriginZ);
        var zHi = Math.Min(worldZ0 + Chunk.Size - 1, hut.OriginZ + size - 1);
        var yLo = Math.Max(worldY0, hut.OriginY);
        var yHi = Math.Min(worldY0 + Chunk.Size - 1, hut.OriginY + hut.Template.Height - 1);
        for (var y = yLo; y <= yHi; y++)
        for (var z = zLo; z <= zHi; z++)
        for (var x = xLo; x <= xHi; x++)
        {
            var index = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
            if (!IsOreCrate(blocks[index])) continue;
            var (id, cellState) = CrateAt(site, x, y, z);
            StructureStamper.WriteCell(blocks, ref state, index, id, cellState);
        }
    }
}
