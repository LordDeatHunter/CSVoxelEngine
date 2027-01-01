using System;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// The bridge plan of each outpost: per gallery, where its floor is open cave, how far under a bridge's frames the
/// ground lies, where a rope can hang off its side, and whether its end opens into a cave. Read once per site from the
/// finished terrain through a <see cref="CaveTerrainProbe"/>, which generates chunks without the outposts (so a plan
/// never reads itself), and cached per cell: a pure function of the cell and the seed. Costly (it generates the chunks
/// the galleries cross), so only the stamp asks for it, never a search for sites.
/// </summary>
public static class OutpostPlans
{
    private static readonly GenerationalCache<(int X, int Z), OutpostBridge[]> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), OutpostBridge[]> BuildFor = static key =>
        OutpostSites.TryGetSite(key.X, key.Z, out var site) ? Build(site) : [];

    /// <summary>Drops every cached plan; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>
    /// The world y range the galleries of <paramref name="site"/> write, whatever their plan: the deck one under the
    /// floor, the lane up to its roof row, a prop at most <see cref="OutpostConfig.MaxPillarDrop"/> cells under the
    /// deck and a rope at most <see cref="OutpostConfig.MaxRopeDrop"/> under the roof row. Only a chunk it reaches
    /// reads the plan.
    /// </summary>
    internal static StampBand GalleryBand(OutpostSite site) =>
        new(site.FloorY - 1 - Math.Max(OutpostConfig.MaxPillarDrop, OutpostConfig.MaxRopeDrop),
            site.FloorY + OutpostConfig.GalleryHeight - 1);

    /// <summary>The bridges of <paramref name="site"/>, one per gallery in the galleries' order.</summary>
    public static OutpostBridge[] Of(OutpostSite site) => Cache.GetOrAdd((site.CellX, site.CellZ), BuildFor);

    private static OutpostBridge[] Build(OutpostSite site)
    {
        var terrain = new CaveTerrainProbe();
        var bridges = new OutpostBridge[site.Galleries.Length];
        for (var i = 0; i < bridges.Length; i++) bridges[i] = Plan(terrain, site, site.Galleries[i]);
        return bridges;
    }

    private static OutpostBridge Plan(CaveTerrainProbe terrain, OutpostSite site, OutpostGallery gallery)
    {
        var floor = site.FloorY;
        bool SolidAt(int t, int side, int h)
        {
            var (x, z) = gallery.Column(site.CenterX, site.CenterZ, t, side);
            return BlockType.IsSolid(terrain.At(x, floor + h, z));
        }

        // The air cells from the gallery's roof row down a column to the first other cell: a rope's length there
        int RopeDrop(int t, int side)
        {
            var (x, z) = gallery.Column(site.CenterX, site.CenterZ, t, side);
            var length = 0;
            while (length <= OutpostConfig.MaxRopeDrop && terrain.At(x, floor + OutpostConfig.GalleryHeight - 2 - length, z) == BlockType.Air) length++;
            return length >= OutpostConfig.MinRopeDrop && length <= OutpostConfig.MaxRopeDrop ? length : 0;
        }

        var open = new byte[gallery.End + 1];
        var dropLeft = new sbyte[gallery.End + 1];
        var dropRight = new sbyte[gallery.End + 1];
        Array.Fill(dropLeft, (sbyte)-1);
        Array.Fill(dropRight, (sbyte)-1);

        // How many cells a prop runs down under the deck of lane side at step t; -1 over solid floor or too deep a gap
        sbyte PropDrop(int t, int side)
        {
            if ((open[t] & (1 << (side + 1))) == 0) return -1;
            var drop = 0;
            while (drop <= OutpostConfig.MaxPillarDrop && !SolidAt(t, side, -2 - drop)) drop++;
            return drop <= OutpostConfig.MaxPillarDrop ? (sbyte)drop : (sbyte)-1;
        }

        var ropeStep = -1;
        var ropeLength = 0;
        for (var t = gallery.Start; t <= gallery.End; t++)
        {
            for (var side = -1; side <= 1; side++)
                if (!SolidAt(t, side, -1)) open[t] |= (byte)(1 << (side + 1));
            if (t % OutpostConfig.FrameStep != 0) continue;

            dropLeft[t] = PropDrop(t, -1);
            dropRight[t] = PropDrop(t, 1);
            if (ropeStep >= 0 || gallery.RopeSide == 0 || (open[t] & (1 << (gallery.RopeSide + 1))) == 0) continue;
            var length = RopeDrop(t, gallery.RopeSide * 2);
            if (length == 0) continue;
            ropeStep = t;
            ropeLength = length;
        }

        // Past the end: open cave takes a rope where the ground lies below, solid rock a chest at the face
        var endOpen = !SolidAt(gallery.End + 1, 0, 0) && !SolidAt(gallery.End + 1, 0, 1);
        return new OutpostBridge(open, dropLeft, dropRight, ropeStep, ropeLength,
            endOpen ? RopeDrop(gallery.End + 1, 0) : 0, !endOpen && gallery.Chest);
    }
}
