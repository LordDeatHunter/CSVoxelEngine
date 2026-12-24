using System;
using System.Collections.Generic;
using System.Threading;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// Where the sky islands are (<c>L-12</c>): the island zones and the island sites. A zone is
/// one hashed candidate per <see cref="SkyIslandConfig.ZoneCellBlocks"/> cell (<see cref="TerrainSites"/>),
/// its size skewed small so big zones are rare, kept <see cref="SkyIslandConfig.ZoneGapBlocks"/> clear of
/// every lower-hash neighbor; its outline wobbles inward by a noise and its weight eases from 1 in the core to
/// 0 at the rim. An island is one hashed candidate per <see cref="SkyIslandConfig.IslandCellBlocks"/> cell
/// anywhere in the band, accepted where max(<see cref="SkyIslandConfig.IslandOpenSkyWeight"/>, its center's
/// zone weight) beats a roll, so islands stand everywhere and a zone is a denser cluster on top; in the open
/// sky it is a large island of one of several shapes (<see cref="SkyIslandShapes"/>) and over and around a
/// landmass a small crumb (<see cref="RadiusOf"/>); <see cref="SkyIslandConfig.IslandCrumbLayers"/> more layers roll only
/// crumbs, and only round a landmass, so they are sprinkled over, under and between its plates. Each is kept <see cref="SkyIslandConfig.IslandGapBlocks"/>
/// clear of its lower-hash neighbors unless one hangs clear over the other, and clear over or under every
/// landmass plate beneath it (<see cref="SkyLandmasses.TryFindPlates"/>), so islands stack. Every storey of the sky
/// (<see cref="SkyStoreys"/>) rolls its own layers of candidates per cell with its own salts, in its own band; an
/// upper storey's island also gives way to every candidate of a lower upper storey whose band it shares and whose reach
/// meets its own (the lower storey wins whatever the hashes), so islands of neighboring storeys hang clear of one another
/// as islands of one storey do, and the first band never sees the storeys over it. Everything is a pure
/// function of position and <see cref="WorldGenerationConfig.Seed"/>, safe on any worker thread. The only cache is
/// each thread's last few <see cref="CollectIslands(int, int, int, int, Span{SkyIsland})"/> answers: one sky chunk's
/// stamps ask the same boxes several times, and the far LOD's scanner fills a column's whole sky band in a row.
/// </summary>
public static class SkyIslands
{
    /// <summary>
    /// The most islands <see cref="CollectIslands"/> writes for a box no wider than the sky ruin box: at most
    /// 2 x 2 island cells reach it (see <see cref="SkyIslandConfig.IslandCellBlocks"/>), each of
    /// <see cref="SkyStoreys.TotalLayers"/> layers over every storey, plus the few landmass discs of either set whose
    /// bounds reach it (landmass discs keep <see cref="SkyIslandConfig.LandmassGapBlocks"/> apart); every caller's stack
    /// buffer is this long.
    /// </summary>
    public const int MaxIslandsPerBox = 4 * SkyStoreys.TotalLayers + 2 * MaxLandmassesPerBox;

    /// <summary>The most landmasses of one set whose bounding discs reach a box no wider than the sky ruin box.</summary>
    private const int MaxLandmassesPerBox = 8;

    /// <summary>Every island layer of a cell of the first band: the ordinary ones, then the crumb layers that roll only
    /// round a landmass (<see cref="SkyStoreys.Layers"/> for every storey).</summary>
    public const int Layers = SkyIslandConfig.IslandLayers + SkyIslandConfig.IslandCrumbLayers;

    private const int ZoneSalt = 0x534B595A; // "SKYZ"
    private const int IslandSalt = 0x534B5949; // "SKYI"; each island layer of the first band adds its index
    private const int UpperIslandSalt = 0x534B5955; // "SKYU"; storey s layer l adds 16 s + l

    // The salt of a storey's layer: the first band's unchanged, an upper storey's clear of them and of each other
    private static int SaltOf(int storey, int layer) => storey == 0 ? IslandSalt + layer : UpperIslandSalt + 16 * storey + layer;

    private static FastNoiseLite ZoneNoise;

    /// <summary>The island outline noise.</summary>
    internal static FastNoiseLite OutlineNoise;

    /// <summary>The noise that roughens an island's top.</summary>
    internal static FastNoiseLite TopNoise;

    /// <summary>The noise whose high values hang stalactites under an island.</summary>
    internal static FastNoiseLite StalactiteNoise;

    static SkyIslands() => Reseed();

    // Bumped by every reseed, so a thread's remembered boxes from the previous seed are never answered again
    private static int _generation;

    /// <summary>Moves on every reseed, so a per-thread memo of anything seeded (<see cref="SkyColumnShapes"/>) can tell
    /// its entries stale.</summary>
    internal static int Generation => Volatile.Read(ref _generation);

    // Per thread: the last few boxes CollectIslands answered and their islands (BoxMemo)
    [ThreadStatic] private static BoxMemo? t_boxMemo;

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        Interlocked.Increment(ref _generation);
        ZoneNoise = TerrainGenerator.MakeNoise(168, SkyIslandConfig.ZoneWobbleFrequency);
        OutlineNoise = TerrainGenerator.MakeNoise(169, SkyIslandConfig.IslandWobbleFrequency);
        TopNoise = TerrainGenerator.MakeNoise(170, SkyIslandConfig.IslandTopDetailFrequency);
        StalactiteNoise = TerrainGenerator.MakeNoise(171, SkyIslandConfig.IslandStalactiteFrequency);
        SkyLandmasses.Reseed();
        SkyIslandShapes.Reseed();
    }

    /// <summary>
    /// The zone at (x, z) in the first band: the deepest zone over every cell that can reach it, or the default (weight
    /// 0) in open sky. Pure; the query <c>L-15</c>'s sky spawner scales its mobs by (<see cref="SkyZone.Tier"/>).
    /// </summary>
    public static SkyZone ZoneAt(float x, float z) => ZoneAt(x, z, 0);

    /// <summary>The zone at (x, z) for a body at height <paramref name="y"/>: the zones of its storey
    /// (<see cref="SkyStoreys.OfHeight"/>), whose landmasses are the set at its heights.</summary>
    public static SkyZone ZoneAt(float x, float y, float z) => ZoneAt(x, z, SkyStoreys.OfHeight(y));

    /// <summary>
    /// The zone at (x, z) for the islands of <paramref name="storey"/>: the island zones are columns through every
    /// storey, and a landmass of the storey's set at its heights is a zone of its own
    /// (<see cref="SkyLandmasses.TryFindInfluence(float, float, int, out SkyIsland, out float)"/>).
    /// </summary>
    internal static SkyZone ZoneAt(float x, float z, int storey)
    {
        var best = default(SkyZone);
        TerrainSites.CellRange(x, SkyIslandConfig.ZoneCellBlocks, SkyIslandConfig.ZoneMaxRadius, out var minX, out var maxX);
        TerrainSites.CellRange(z, SkyIslandConfig.ZoneCellBlocks, SkyIslandConfig.ZoneMaxRadius, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryGetZone(gx, gz, out var centerX, out var centerZ, out var radius, out var tier)) continue;

            var weight = ZoneWeight(centerX, centerZ, radius, x, z);
            if (weight > best.Weight) best = new SkyZone(weight, tier, radius, centerX, centerZ);
        }

        // A landmass is its own zone: full weight over its bounding disc, easing out across its fringe, where
        // the broken-off islands drift
        if (best.Weight < 1f && SkyLandmasses.TryFindInfluence(x, z, storey, out var landmass, out var landWeight)
            && landWeight > best.Weight)
            best = new SkyZone(landWeight, SkyLandmasses.TierOf(landmass), landmass.Radius, landmass.CenterX, landmass.CenterZ);
        return best;
    }

    /// <summary>The size class of a zone of rolled size <paramref name="size"/> (0..1): 0 small, 1 medium, 2 big.</summary>
    public static int TierOf(float size) =>
        size >= SkyIslandConfig.ZoneLargeSize ? SkyZone.BigTier : size >= SkyIslandConfig.ZoneMediumSize ? 1 : 0;

    /// <summary>The zone of cell (<paramref name="gx"/>, <paramref name="gz"/>): false when the cell rolls none
    /// or its roll gives way to a crowding neighbor.</summary>
    internal static bool TryGetZone(int gx, int gz, out float centerX, out float centerZ, out float radius, out int tier)
    {
        radius = 0f;
        tier = 0;
        if (!TerrainSites.TryRoll(gx, gz, SkyIslandConfig.ZoneCellBlocks, ZoneSalt, SkyIslandConfig.ZoneChance,
                SkyIslandConfig.ZoneSizeSkew, out var hash, out centerX, out centerZ, out var size))
            return false;

        radius = MathUtils.Lerp(SkyIslandConfig.ZoneMinRadius, SkyIslandConfig.ZoneMaxRadius, size);
        tier = TierOf(size);
        return !TerrainSites.YieldsToSizedNeighbor(gx, gz, hash, centerX, centerZ, radius,
            SkyIslandConfig.ZoneMinRadius, SkyIslandConfig.ZoneMaxRadius, SkyIslandConfig.ZoneGapBlocks,
            SkyIslandConfig.ZoneCellBlocks, ZoneSalt, SkyIslandConfig.ZoneChance, SkyIslandConfig.ZoneSizeSkew);
    }

    /// <summary>0..1 how deep (x, z) lies in the zone: 1 inside the core share of its wobbled outline, easing
    /// to 0 at the outline, 0 outside it.</summary>
    private static float ZoneWeight(float centerX, float centerZ, float radius, float x, float z)
    {
        var dx = x - centerX;
        var dz = z - centerZ;
        var d2 = dx * dx + dz * dz;
        if (d2 >= radius * radius) return 0f;

        var outline = TerrainSites.InwardWobble(radius, SkyIslandConfig.ZoneWobble, ZoneNoise, x, z);
        var d = MathF.Sqrt(d2);
        if (d >= outline) return 0f;
        return 1f - MathUtils.SmoothStep(SkyIslandConfig.ZoneCoreShare, 1f, d / outline);
    }

    /// <summary>
    /// The island of cell (<paramref name="gx"/>, <paramref name="gz"/>) in one of the
    /// <see cref="SkyStoreys.Layers"/> layers of <paramref name="storey"/>, each an independent roll: false when it has no
    /// candidate (<see cref="TryGetCandidate"/>) or its candidate gives way to a crowding neighbor's
    /// (<see cref="YieldsToNeighbor"/>).
    /// </summary>
    public static bool TryGetIsland(int gx, int gz, out SkyIsland island, int layer = 0, int storey = 0) =>
        TryGetCandidate(gx, gz, storey, layer, out var hash, out island) && !YieldsToNeighbor(gx, gz, storey, layer, hash, island);

    /// <summary>
    /// The island cell (<paramref name="gx"/>, <paramref name="gz"/>) would hold with no neighbor to crowd it:
    /// false when the cell rolls none, the greater of the open-sky floor and its center's zone weight loses the
    /// roll, or it stands over a landmass's plates with no room left above or below them. Its base height is
    /// rolled so its whole body (top, top detail, underside, stalactites, vines and flora headroom) stays inside
    /// the storey's band, and over a landmass's plates only from the heights that hang clear over their ceiling or
    /// under their floor (<see cref="SkyLandmasses.TryFindPlates"/>).
    /// </summary>
    private static bool TryGetCandidate(int gx, int gz, int storey, int layer, out ulong hash, out SkyIsland island)
    {
        island = default;
        if (!TerrainSites.TryRoll(gx, gz, SkyIslandConfig.IslandCellBlocks, SaltOf(storey, layer), SkyIslandConfig.IslandChance,
                SkyIslandConfig.IslandSizeSkew, out hash, out var centerX, out var centerZ, out var size))
            return false;

        // Accepted when max(open-sky floor, zone weight) beats the roll; the zone is only asked above the floor. A
        // crumb layer's candidate stands only where a landmass's weight beats the roll
        var roll = SplitMix64.Unit(hash, 4);
        if (IsCrumbLayer(storey, layer))
        {
            if (!SkyLandmasses.TryFindInfluence(centerX, centerZ, storey, out _, out var landWeight) || landWeight <= roll)
                return false;
        }
        else if (roll >= SkyIslandConfig.IslandOpenSkyWeight
                 && ZoneAt(centerX, centerZ, storey).Weight * SkyIslandConfig.IslandZoneWeightShare <= roll) return false;

        var radius = RadiusOf(hash, centerX, centerZ, size, storey, layer);
        var shape = SkyIslandShapes.Pick(radius, SplitMix64.Unit(hash, 7));
        SkyIslandShapes.Size(shape, radius, SplitMix64.Unit(hash, 9), SplitMix64.Unit(hash, 5), out var dome, out var depth);
        island = new SkyIsland(centerX, centerZ, radius, 0, dome, depth, Shape: shape, Variant: SplitMix64.Unit(hash, 8),
            Storey: storey);

        // The base heights that keep the body in the band: with the base at 0, Floor and Ceiling are its reach. An upper
        // storey's band is tall enough for every island, but a candidate with no room is refused all the same
        var baseMin = SkyStoreys.Bottom(storey) - island.Floor;
        var baseMax = SkyStoreys.Top(storey) - island.Ceiling;
        if (storey > 0 && baseMax < baseMin) return false;
        var heightRoll = SplitMix64.Unit(hash, 6);
        if (!SkyLandmasses.TryFindPlates(centerX, centerZ, radius + SkyIslandConfig.IslandPlateGapBlocks, out var floor, out var ceiling,
                storey))
        {
            island = island with { BaseY = baseMin + (int)(heightRoll * (baseMax - baseMin + 1)) };
            return true;
        }

        // Over a landmass: a height from the room under its plates' floor, then from the room over their ceiling
        var underMax = Math.Min(baseMax, floor - 1 - island.Ceiling);
        var overMin = Math.Max(baseMin, ceiling + 1 - island.Floor);
        var under = Math.Max(0, underMax - baseMin + 1);
        var over = Math.Max(0, baseMax - overMin + 1);
        if (under + over == 0) return false;

        var pick = (int)(heightRoll * (under + over));
        island = island with { BaseY = pick < under ? baseMin + pick : overMin + pick - under };
        return true;
    }

    /// <summary>
    /// The radius of the candidate rolled at (<paramref name="centerX"/>, <paramref name="centerZ"/>) with size
    /// <paramref name="size"/> (0..1): a large island (<see cref="SkyIslandConfig.IslandShapeMinRadius"/>..
    /// <see cref="SkyIslandConfig.IslandMaxRadius"/>) in the open sky, and a crumb
    /// (<see cref="SkyIslandConfig.IslandMinRadius"/>..<see cref="SkyIslandConfig.IslandShapeMinRadius"/>) where a
    /// landmass's weight there beats a roll, so the crumbs gather over a landmass and thin out across its fringe;
    /// a crumb layer's candidate is always a crumb.
    /// </summary>
    private static float RadiusOf(ulong hash, float centerX, float centerZ, float size, int storey, int layer)
    {
        var crumb = IsCrumbLayer(storey, layer)
                    || (SkyLandmasses.TryFindInfluence(centerX, centerZ, storey, out _, out var weight)
                        && SplitMix64.Unit(hash, 10) < weight);
        return crumb
            ? MathUtils.Lerp(SkyIslandConfig.IslandMinRadius, SkyIslandConfig.IslandShapeMinRadius, size)
            : MathUtils.Lerp(SkyIslandConfig.IslandShapeMinRadius, SkyIslandConfig.IslandMaxRadius, size);
    }

    private static bool IsCrumbLayer(int storey, int layer) => layer >= SkyStoreys.OrdinaryLayers(storey);

    /// <summary>
    /// Whether the candidate <paramref name="island"/> of cell (<paramref name="gx"/>, <paramref name="gz"/>)
    /// gives way: true when another cell's candidate has a lower hash, a nominal disc closer than
    /// <see cref="SkyIslandConfig.IslandGapBlocks"/> and a reach in height (<see cref="SkyIsland.Floor"/>..
    /// <see cref="SkyIsland.Ceiling"/>) that meets this one's. Symmetric, so of two crowding candidates exactly
    /// one survives, and two survivors either keep the gap or hang clear of one another, flora headroom and
    /// vines included. The raw roll is asked first; the neighbor's own candidate only when its disc crowds. An upper
    /// storey's island also gives way to any crowding candidate of a lower upper storey whose band it shares, whatever
    /// the hashes, so the lower storey never reads the upper (and the first band, which shares no height with the
    /// storeys over it, reads none of them).
    /// </summary>
    private static bool YieldsToNeighbor(int gx, int gz, int storey, int layer, ulong hash, in SkyIsland island)
    {
        if (Crowded(gx, gz, storey, layer, hash, island, storey)) return true;
        for (var lower = 1; lower < storey; lower++)
            if (SkyStoreys.Overlap(lower, storey) && Crowded(gx, gz, storey, layer, ulong.MaxValue, island, lower))
                return true;
        return false;
    }

    /// <summary>Whether a candidate of <paramref name="otherStorey"/> with a hash under <paramref name="hash"/> crowds
    /// <paramref name="island"/> (layer <paramref name="layer"/> of <paramref name="storey"/> in its cell): its disc
    /// within the gap and its reach in height meeting this one's.</summary>
    private static bool Crowded(int gx, int gz, int storey, int layer, ulong hash, in SkyIsland island, int otherStorey)
    {
        var reach = island.Radius + SkyIslandConfig.IslandMaxRadius + SkyIslandConfig.IslandGapBlocks;
        TerrainSites.CellRange(island.CenterX, SkyIslandConfig.IslandCellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(island.CenterZ, SkyIslandConfig.IslandCellBlocks, reach, out var minZ, out var maxZ);
        var layers = SkyStoreys.Layers(otherStorey);
        for (var ox = minX; ox <= maxX; ox++)
        for (var oz = minZ; oz <= maxZ; oz++)
        for (var otherLayer = 0; otherLayer < layers; otherLayer++)
        {
            if (ox == gx && oz == gz && otherLayer == layer && otherStorey == storey) continue;
            if (!TerrainSites.TryRoll(ox, oz, SkyIslandConfig.IslandCellBlocks, SaltOf(otherStorey, otherLayer),
                    SkyIslandConfig.IslandChance, SkyIslandConfig.IslandSizeSkew, out var otherHash, out var otherX, out var otherZ,
                    out var otherSize))
                continue;
            if (otherHash >= hash) continue;

            // The widest the neighbor can be first: its real radius asks for the landmasses round it
            var dx = otherX - island.CenterX;
            var dz = otherZ - island.CenterZ;
            var d2 = dx * dx + dz * dz;
            if (d2 >= reach * reach) continue;

            var spacing = island.Radius + SkyIslandConfig.IslandGapBlocks
                          + RadiusOf(otherHash, otherX, otherZ, otherSize, otherStorey, otherLayer);
            if (d2 >= spacing * spacing) continue;
            if (!TryGetCandidate(ox, oz, otherStorey, otherLayer, out _, out var other)) continue;
            if (other.Floor <= island.Ceiling && island.Floor <= other.Ceiling) return true;
        }

        return false;
    }

    /// <summary>The lowest and the highest cell <paramref name="island"/> can write, its vines, plants, lake and flora
    /// headroom included: what a chunk asks before it reads the island's columns.</summary>
    public static void Reach(in SkyIsland island, out int low, out int high)
    {
        if (island.IsLandmass)
        {
            SkyLandmasses.Reach(island, out low, out high);
            return;
        }

        low = island.Floor;
        high = island.Ceiling;
    }

    /// <summary>
    /// Writes into <paramref name="into"/>, storey by storey (its landmasses first, then its islands in cell order), every island whose nominal
    /// disc can reach the box <paramref name="minX"/>..<paramref name="maxX"/>,
    /// <paramref name="minZ"/>..<paramref name="maxZ"/> (inclusive world columns), and returns how many. The
    /// same order for any box, so a column asks a chunk's list and its own alike. A box no wider than the sky
    /// ruin box never yields more than <see cref="MaxIslandsPerBox"/>. With a height window
    /// (<paramref name="minY"/>..<paramref name="maxY"/>) only the storeys and landmass sets whose band meets it are
    /// visited, in the same order: a sky chunk asks only for what can write into its rows.
    /// </summary>
    public static int CollectIslands(int minX, int minZ, int maxX, int maxZ, Span<SkyIsland> into,
        int minY = int.MinValue, int maxY = int.MaxValue)
    {
        var memo = t_boxMemo ??= new BoxMemo();
        var generation = Generation;
        var parts = PartsMeeting(minY, maxY);
        var hit = memo.Find(generation, minX, minZ, maxX, maxZ, parts);
        if (hit != null)
        {
            if (hit.Count > into.Length)
                throw new InvalidOperationException($"more than {into.Length} sky islands reach one box");
            hit.Islands.AsSpan(0, hit.Count).CopyTo(into);
            return hit.Count;
        }

        var sink = new SpanSink(into, 0);
        VisitSky(minX, minZ, maxX, maxZ, parts, ref sink);
        memo.Remember(generation, minX, minZ, maxX, maxZ, parts, into[..sink.Count]);
        return sink.Count;
    }

    /// <summary>
    /// One thread's last <see cref="Capacity"/> answers of <see cref="CollectIslands(int, int, int, int, Span{SkyIsland})"/>,
    /// replaced round robin. Exact: the islands are a pure function of the box and the seed, and an entry from before
    /// the last <see cref="Reseed"/> never matches. A sky chunk asks the ruin box twice (ruins, then waystones) and the
    /// chunk box twice (islands, then trees), and the far LOD's scanner fills the 13 chunks of a column's sky band one
    /// after another, so most asks repeat a recent one.
    /// </summary>
    private sealed class BoxMemo
    {
        private const int Capacity = 12;

        internal sealed class Entry
        {
            internal int Generation = -1;
            internal int MinX, MinZ, MaxX, MaxZ, Parts, Count;
            internal readonly SkyIsland[] Islands = new SkyIsland[MaxIslandsPerBox];
        }

        private readonly Entry[] _entries = CreateEntries();
        private int _next;

        private static Entry[] CreateEntries()
        {
            var entries = new Entry[Capacity];
            for (var i = 0; i < Capacity; i++) entries[i] = new Entry();
            return entries;
        }

        internal Entry? Find(int generation, int minX, int minZ, int maxX, int maxZ, int parts)
        {
            foreach (var e in _entries)
                if (e.Generation == generation && e.MinX == minX && e.MinZ == minZ && e.MaxX == maxX && e.MaxZ == maxZ
                    && e.Parts == parts)
                    return e;
            return null;
        }

        internal void Remember(int generation, int minX, int minZ, int maxX, int maxZ, int parts,
            ReadOnlySpan<SkyIsland> islands)
        {
            // A box wider than the ruin box can hold more than an entry keeps; it is simply not remembered
            if (islands.Length > MaxIslandsPerBox) return;
            var e = _entries[_next];
            _next = (_next + 1) % Capacity;
            e.Generation = generation;
            (e.MinX, e.MinZ, e.MaxX, e.MaxZ, e.Parts, e.Count) = (minX, minZ, maxX, maxZ, parts, islands.Length);
            islands.CopyTo(e.Islands);
        }
    }

    /// <summary>The most landmasses of one set whose bounding discs reach a box as wide as the far LOD's widest region:
    /// they keep <see cref="SkyIslandConfig.LandmassGapBlocks"/> apart and are hundreds of blocks across.</summary>
    private const int MaxLandmassesPerRegion = 16;

    /// <summary>
    /// <see cref="CollectIslands(int, int, int, int, Span{SkyIsland})"/> for a box of any size (a far LOD region), in the
    /// same order and with the same height window, appended to <paramref name="into"/>.
    /// </summary>
    public static void CollectIslands(int minX, int minZ, int maxX, int maxZ, List<SkyIsland> into,
        int minY = int.MinValue, int maxY = int.MaxValue)
    {
        var sink = new ListSink(into);
        VisitSky(minX, minZ, maxX, maxZ, PartsMeeting(minY, maxY), ref sink);
    }

    // The parts of the sky whose band meets the window minY..maxY, as bits: storey s at bit s, landmass set n at bit
    // SkyStoreys.Count + n
    private static int PartsMeeting(int minY, int maxY)
    {
        var parts = 0;
        for (var storey = 0; storey < SkyStoreys.Count; storey++)
            if (SkyStoreys.Top(storey) >= minY && SkyStoreys.Bottom(storey) <= maxY)
                parts |= 1 << storey;
        for (var set = SkyStoreys.FirstLandmasses; set <= SkyStoreys.HighLandmasses; set++)
            if (SkyStoreys.LandmassTop(set) >= minY && SkyStoreys.LandmassBottom(set) <= maxY)
                parts |= 1 << (SkyStoreys.Count + set);
        return parts;
    }

    // Hands the box's sky to the sink storey by storey: the first band's landmasses and islands, then, in a world that
    // builds them, the high landmasses and every upper storey's islands; only the parts named (PartsMeeting)
    private static void VisitSky<TSink>(int minX, int minZ, int maxX, int maxZ, int parts, ref TSink sink)
        where TSink : IIslandSink, allows ref struct
    {
        var live = SkyStoreys.Live;
        for (var storey = 0; storey < live; storey++)
        {
            var set = SkyStoreys.LandmassSetOf(storey);
            if (storey <= 1 && (parts & (1 << (SkyStoreys.Count + set))) != 0)
                VisitLandmasses(minX, minZ, maxX, maxZ, set, ref sink);
            if ((parts & (1 << storey)) != 0)
                VisitIslands(minX, minZ, maxX, maxZ, storey, ref sink);
        }
    }

    // Hands every landmass of the set whose bounding disc can reach the box to the sink
    private static void VisitLandmasses<TSink>(int minX, int minZ, int maxX, int maxZ, int set, ref TSink sink)
        where TSink : IIslandSink, allows ref struct
    {
        Span<SkyIsland> landmasses = stackalloc SkyIsland[MaxLandmassesPerRegion];
        var count = SkyLandmasses.Collect(minX, minZ, maxX, maxZ, landmasses, 0, set);
        for (var k = 0; k < count; k++) sink.Add(landmasses[k]);
    }

    // Hands every ordinary island of the storey whose disc can reach the box to the sink, in cell order
    private static void VisitIslands<TSink>(int minX, int minZ, int maxX, int maxZ, int storey, ref TSink sink)
        where TSink : IIslandSink, allows ref struct
    {
        var reach = SkyIslandConfig.IslandMaxRadius;
        TerrainSites.CellRange(minX, SkyIslandConfig.IslandCellBlocks, reach, out var cellMinX, out _);
        TerrainSites.CellRange(maxX, SkyIslandConfig.IslandCellBlocks, reach, out _, out var cellMaxX);
        TerrainSites.CellRange(minZ, SkyIslandConfig.IslandCellBlocks, reach, out var cellMinZ, out _);
        TerrainSites.CellRange(maxZ, SkyIslandConfig.IslandCellBlocks, reach, out _, out var cellMaxZ);

        var layers = SkyStoreys.Layers(storey);
        for (var gx = cellMinX; gx <= cellMaxX; gx++)
        for (var gz = cellMinZ; gz <= cellMaxZ; gz++)
        for (var layer = 0; layer < layers; layer++)
        {
            if (!TryGetIsland(gx, gz, out var island, layer, storey)) continue;
            if (island.CenterX + island.Radius < minX || island.CenterX - island.Radius > maxX + 1
                || island.CenterZ + island.Radius < minZ || island.CenterZ - island.Radius > maxZ + 1)
                continue;
            sink.Add(island);
        }
    }

    private interface IIslandSink
    {
        void Add(in SkyIsland island);
    }

    // A caller's fixed buffer: more islands than it holds is a broken invariant (MaxIslandsPerBox)
    private ref struct SpanSink(Span<SkyIsland> into, int count) : IIslandSink
    {
        private readonly Span<SkyIsland> _into = into;
        public int Count { get; private set; } = count;

        public void Add(in SkyIsland island)
        {
            if (Count == _into.Length)
                throw new InvalidOperationException($"more than {_into.Length} sky islands reach one box");
            _into[Count++] = island;
        }
    }

    private readonly struct ListSink(List<SkyIsland> into) : IIslandSink
    {
        public void Add(in SkyIsland island) => into.Add(island);
    }
}
