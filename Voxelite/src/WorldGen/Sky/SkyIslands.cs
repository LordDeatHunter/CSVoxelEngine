using System;
using System.Collections.Generic;
using System.Threading;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// Where the sky islands are (<c>L-12</c>): the island zones, and the one list of islands everything else reads
/// (<see cref="CollectIslands(int, int, int, int, Span{SkyIsland}, int, int)"/>). A zone is one hashed candidate per
/// <see cref="SkyIslandConfig.ZoneCellBlocks"/> cell (<see cref="TerrainSites"/>), its size skewed small so big zones are
/// rare, kept <see cref="SkyIslandConfig.ZoneGapBlocks"/> clear of every lower-hash neighbor; its outline wobbles inward by
/// a noise and its weight eases from 1 in the core to 0 at the rim. The islands are the landmasses
/// (<see cref="SkyLandmasses"/>) and the ordinary ones: in a Dynamic world the organic islands that fill the sky's whole
/// volume (<see cref="SkyIslandSites"/>), in a Legacy one the frozen first band (<see cref="LegacySkyIslands"/>).
/// Everything is a pure function of position and <see cref="WorldGenerationConfig.Seed"/>, safe on any worker thread.
/// Each thread keeps its last few answers: one sky chunk's stamps ask the same boxes several times, and the far LOD's
/// scanner fills a column's whole sky band in a row.
/// </summary>
public static class SkyIslands
{
    /// <summary>The most landmasses of one set whose bounding discs reach a box no wider than the sky ruin box.</summary>
    private const int MaxLandmassesPerBox = 8;

    /// <summary>
    /// The most islands <see cref="CollectIslands(int, int, int, int, Span{SkyIsland}, int, int)"/> writes for a box no wider
    /// than the sky ruin box: at most 2 x 2 cells of a tier's row, or of a Legacy world's layers, reach it, plus the few
    /// landmass discs of either set. Every caller's buffer is this long (<see cref="SkyIslandBuffer"/>).
    /// </summary>
    public const int MaxIslandsPerBox = 4 * (4 + 6 + 9 + 14) + 2 * MaxLandmassesPerBox;

    private const int ZoneSalt = 0x534B595A; // "SKYZ"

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
        SkyIslandBuilder.Reseed();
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

    /// <summary>The lowest and the highest cell <paramref name="island"/> can write, its vines, plants, lake and flora
    /// headroom included: what a chunk asks before it reads the island's columns.</summary>
    public static void Reach(in SkyIsland island, out int low, out int high)
    {
        if (island.IsLandmass)
        {
            SkyLandmasses.Reach(island, out low, out high);
            return;
        }

        if (island.Plan is { } plan)
        {
            // The built land knows its own reach, far closer than the plan's bounds
            var body = plan.Body;
            low = Math.Min(body.LowY - SkyIslandConfig.SkyVineMaxLength, SkyGrowths.Of(plan).MinY);
            high = body.HighY + SkyIslandConfig.IslandFloraHeadroom;
            return;
        }

        low = island.Floor;
        high = island.Ceiling;
    }

    /// <summary>
    /// Writes into <paramref name="into"/> every island whose bounding disc can reach the box
    /// <paramref name="minX"/>..<paramref name="maxX"/>, <paramref name="minZ"/>..<paramref name="maxZ"/> (inclusive world
    /// columns), the landmasses first, and returns how many. Any two islands come in the same order whatever the box, so a
    /// column asks a chunk's list and its own alike. A box no wider than the sky ruin box never yields more than
    /// <see cref="MaxIslandsPerBox"/>. With a height window (<paramref name="minY"/>..<paramref name="maxY"/>) only what can
    /// write into those rows is visited, in the same order; an island that cannot may still be among them.
    /// </summary>
    public static int CollectIslands(int minX, int minZ, int maxX, int maxZ, Span<SkyIsland> into,
        int minY = int.MinValue, int maxY = int.MaxValue)
    {
        var memo = t_boxMemo ??= new BoxMemo();
        var generation = Generation;
        var parts = PartsMeeting(minY, maxY);
        (minY, maxY) = Window(minY, maxY);
        var box = new Box(minX, minZ, maxX, maxZ, minY, maxY);
        var hit = memo.Find(generation, box, parts);
        if (hit != null)
        {
            if (hit.Count > into.Length)
                throw new InvalidOperationException($"more than {into.Length} sky islands reach one box");
            hit.Islands.AsSpan(0, hit.Count).CopyTo(into);
            return hit.Count;
        }

        var sink = new SpanSink(into, 0);
        VisitSky(box, parts, ref sink);
        memo.Remember(generation, box, parts, into[..sink.Count]);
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
            internal Box Box;
            internal int Parts, Count;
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

        internal Entry? Find(int generation, in Box box, int parts)
        {
            foreach (var e in _entries)
                if (e.Generation == generation && e.Parts == parts && e.Box == box) return e;
            return null;
        }

        internal void Remember(int generation, in Box box, int parts, ReadOnlySpan<SkyIsland> islands)
        {
            // A box wider than the ruin box can hold more than an entry keeps; it is simply not remembered
            if (islands.Length > MaxIslandsPerBox) return;
            var e = _entries[_next];
            _next = (_next + 1) % Capacity;
            e.Generation = generation;
            (e.Box, e.Parts, e.Count) = (box, parts, islands.Length);
            islands.CopyTo(e.Islands);
        }
    }

    /// <summary>
    /// <see cref="CollectIslands(int, int, int, int, Span{SkyIsland})"/> for a box of any size (a far LOD region), in the
    /// same order and with the same height window, appended to <paramref name="into"/>.
    /// </summary>
    public static void CollectIslands(int minX, int minZ, int maxX, int maxZ, List<SkyIsland> into,
        int minY = int.MinValue, int maxY = int.MaxValue)
    {
        var sink = new ListSink(into);
        var parts = PartsMeeting(minY, maxY);
        (minY, maxY) = Window(minY, maxY);
        VisitSky(new Box(minX, minZ, maxX, maxZ, minY, maxY), parts, ref sink);
    }

    // A box of columns and the rows asked for
    private readonly record struct Box(int MinX, int MinZ, int MaxX, int MaxZ, int MinY, int MaxY);

    // The rows a walk asks for: a Dynamic world's islands are found by height; a Legacy world has one band, so every
    // window that meets it asks the same
    private static (int MinY, int MaxY) Window(int minY, int maxY) => Organic
        ? (Math.Max(minY, WorldGenerationConfig.SkyIslandBottomY), Math.Min(maxY, WorldGenerationConfig.SkyIslandTopY))
        : (SkyStoreys.Bottom(0), SkyStoreys.Top(0));

    /// <summary>Whether this world's ordinary islands are the organic ones: a Dynamic world's.</summary>
    internal static bool Organic => WorldSeed.Profile == WorldGenProfile.Dynamic;

    private const int IslandsPart = 1;
    private const int LandmassPart = 2;

    // The parts of the sky whose band meets the window minY..maxY, as bits: the islands, then each landmass set
    private static int PartsMeeting(int minY, int maxY)
    {
        var top = Organic ? WorldGenerationConfig.SkyIslandTopY : SkyStoreys.Top(0);
        var parts = top >= minY && WorldGenerationConfig.SkyIslandBottomY <= maxY ? IslandsPart : 0;
        for (var set = SkyStoreys.FirstLandmasses; set <= (Organic ? SkyStoreys.HighLandmasses : SkyStoreys.FirstLandmasses); set++)
            if (SkyStoreys.LandmassTop(set) >= minY && SkyStoreys.LandmassBottom(set) <= maxY)
                parts |= LandmassPart << set;
        return parts;
    }

    // Hands the box's sky to the sink: the landmasses of either set, then the ordinary islands; only the parts named
    private static void VisitSky<TSink>(in Box box, int parts, ref TSink sink)
        where TSink : ISkyIslandSink, allows ref struct
    {
        for (var set = SkyStoreys.FirstLandmasses; set <= SkyStoreys.HighLandmasses; set++)
            if ((parts & (LandmassPart << set)) != 0)
                VisitLandmasses(box.MinX, box.MinZ, box.MaxX, box.MaxZ, set, ref sink);
        if ((parts & IslandsPart) == 0) return;
        if (Organic) VisitOrganic(box, ref sink);
        else LegacySkyIslands.Visit(box.MinX, box.MinZ, box.MaxX, box.MaxZ, ref sink);
    }

    // Hands every organic island that can write into the box to the sink, tier by tier in cell order
    private static void VisitOrganic<TSink>(in Box box, ref TSink sink)
        where TSink : ISkyIslandSink, allows ref struct
    {
        for (var tier = 0; tier < SkyIslandBodyConfig.Tiers; tier++)
        {
            var cells = SkyIslandSites.CellsReaching(tier, box.MinX, box.MinY, box.MinZ, box.MaxX, box.MaxY, box.MaxZ);
            for (var x = cells.MinX; x <= cells.MaxX; x++)
            for (var z = cells.MinZ; z <= cells.MaxZ; z++)
            for (var y = cells.MinY; y <= cells.MaxY; y++)
            {
                if (SkyIslandSites.At(x, y, z, tier) is not { } plan) continue;
                if (plan.X + plan.Radius < box.MinX || plan.X - plan.Radius > box.MaxX || plan.Z + plan.Radius < box.MinZ
                    || plan.Z - plan.Radius > box.MaxZ || plan.Y + plan.Rise + SkyIslandConfig.IslandFloraHeadroom < box.MinY
                    || plan.Y - plan.Drop - plan.Hang - SkyIslandConfig.SkyVineMaxLength > box.MaxY)
                    continue;
                sink.Add(SkyIsland.Of(plan));
            }
        }
    }

    // Hands every landmass of the set whose bounding disc can reach the box to the sink
    private static void VisitLandmasses<TSink>(int minX, int minZ, int maxX, int maxZ, int set, ref TSink sink)
        where TSink : ISkyIslandSink, allows ref struct
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> landmasses = buffer;
        var count = SkyLandmasses.Collect(minX, minZ, maxX, maxZ, landmasses, 0, set);
        for (var k = 0; k < count; k++) sink.Add(landmasses[k]);
    }

    // A caller's fixed buffer: more islands than it holds is a broken invariant (MaxIslandsPerBox)
    private ref struct SpanSink(Span<SkyIsland> into, int count) : ISkyIslandSink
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

    private readonly struct ListSink(List<SkyIsland> into) : ISkyIslandSink
    {
        public void Add(in SkyIsland island) => into.Add(island);
    }
}
