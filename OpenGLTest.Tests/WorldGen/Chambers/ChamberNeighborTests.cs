using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Chambers;

/// <summary>
/// The rules the chamber caves keep with everything round them, over several seeds and every depth band: a chunk's
/// carve equals the point query cell for cell across every seam, and a chunk generates the same whatever order its
/// neighbors came in; every chamber joins another and its air reaches the other's; its floor holds ground to stand on;
/// it keeps a floor of rock over the barrier; no sealed room meets its air; and the sea never stands against it. Written
/// against rules, not against today's rooms: which chambers exist and how they are shaped may change freely. In the
/// "Worldgen seed" collection because it reseeds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChamberNeighborTests
{
    private static readonly int[] Seeds = [1337, 424242, 9001];
    private static readonly (int Top, int Bottom)[] Bands = [(0, -150), (-150, -300), (-300, -520)];
    private const int CellReach = 4;

    public ChamberNeighborTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AChunksCarveEqualsThePointQueryAcrossEverySeam()
    {
        ForEachSeed(seed =>
        {
            foreach (var (top, bottom) in Bands)
            {
                var site = Sites(top, bottom).FirstOrDefault();
                if (site is null) continue;
                // The chunks round the main floor center, which a room's walls and a passage's mouth cross
                var cx = (int)MathF.Floor(site.Main.X) >> Chunk.SizeShift;
                var cy = (int)MathF.Floor(site.Main.FloorY) >> Chunk.SizeShift;
                var cz = (int)MathF.Floor(site.Main.Z) >> Chunk.SizeShift;
                for (var dx = -1; dx <= 0; dx++)
                for (var dz = -1; dz <= 0; dz++)
                {
                    var column = ColumnCache.Get(cx + dx, cz + dz);
                    var blocks = new ushort[Chunk.BlockCount];
                    Array.Fill(blocks, ContentRegistry.RequireBlock("stone").Id);
                    var keep = new ulong[Chunk.BlockCount / 64];
                    int x0 = (cx + dx) * Chunk.Size, y0 = cy * Chunk.Size, z0 = (cz + dz) * Chunk.Size;
                    ChamberCaves.Carve(blocks, column, x0, y0, z0, keep);
                    // Every cell on the chunk's faces (the seams) and a lattice through its inside
                    for (var x = 0; x < Chunk.Size; x++)
                    for (var y = 0; y < Chunk.Size; y++)
                    for (var z = 0; z < Chunk.Size; z++)
                    {
                        var face = x == 0 || x == Chunk.Size - 1 || y == 0 || y == Chunk.Size - 1 || z == 0 || z == Chunk.Size - 1;
                        if (!face && (x + y + z) % 5 != 0) continue;
                        var idx = Chunk.Idx(x, y, z);
                        var stamped = ChamberCaves.IsKept(keep, idx) ? ChamberCell.Kept
                            : blocks[idx] == BlockType.Air ? ChamberCell.Open : ChamberCell.Rock;
                        var point = ChamberCaves.CellAt(x0 + x, y0 + y, z0 + z, column, (x << Chunk.SizeShift) | z);
                        Assert.True(stamped == point,
                            $"seed {seed}: the chunk made {stamped} of ({x0 + x}, {y0 + y}, {z0 + z}), the point query {point}");
                    }
                }
            }
        });
    }

    [Fact]
    public void AChunkGeneratesTheSameWhateverOrderItsNeighborsCameIn()
    {
        ForEachSeed(seed =>
        {
            var site = Sites(-150, -520).FirstOrDefault();
            Assert.NotNull(site);
            var cx = (int)MathF.Floor(site.Main.X) >> Chunk.SizeShift;
            var cy = (int)MathF.Floor(site.Main.FloorY) >> Chunk.SizeShift;
            var cz = (int)MathF.Floor(site.Main.Z) >> Chunk.SizeShift;
            var keys = new List<(int, int, int)>();
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
                keys.Add((cx + dx, cy, cz + dz));

            var forward = keys.ToDictionary(k => k, Generate);
            // A fresh cache, and the other order: the middle chunk last
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            keys.Reverse();
            foreach (var key in keys)
                Assert.True(forward[key].SequenceEqual(Generate(key)), $"seed {seed}: chunk {key} changed with the order");
        });
    }

    [Fact]
    public void EveryChamberJoinsAnotherFromBothEnds()
    {
        ForEachSeed(seed =>
        {
            foreach (var site in Sites(0, -520))
            {
                Assert.True(site.Links > 0, $"seed {seed}: chamber {site.Cell} joins nothing");
                var joined = ChamberSites.Neighbors(site.Cell).Where(n => ChamberSites.Joined(site.Cell, n)).ToList();
                Assert.Equal(site.Links, joined.Count);
                foreach (var n in joined)
                {
                    Assert.True(ChamberSites.TryGetSite(n.X, n.Y, n.Z, out _), $"seed {seed}: {site.Cell} joins the empty cell {n}");
                    Assert.True(ChamberSites.Joined(n, site.Cell), $"seed {seed}: {n} does not join {site.Cell} back");
                }
            }
        });
    }

    [Fact]
    public void ACellsRollsNeverHideASiteThatReachesABox()
    {
        ForEachSeed(seed =>
        {
            foreach (var site in Sites(0, -520))
            {
                // One cell at each corner of what the site can touch: the last cells a query may miss it by
                var r = site.Reach;
                foreach (var x in new[] { r.MinX, r.MaxX })
                foreach (var y in new[] { r.MinY, r.MaxY })
                foreach (var z in new[] { r.MinZ, r.MaxZ })
                    Assert.True(ChamberSites.MayReach(site.Cell, new ChamberBox(x, y, z, x, y, z)),
                        $"seed {seed}: the rolls of {site.Cell} deny it reaches its own corner ({x}, {y}, {z})");
            }
        });
    }

    [Fact]
    public void AChambersAirReachesTheChamberItJoins()
    {
        ForEachSeed(seed =>
        {
            // The smallest joined pair near the origin, so the flood stays cheap
            var pair = Sites(0, -520)
                .SelectMany(s => ChamberSites.Neighbors(s.Cell)
                    .Where(n => ChamberSites.Ordered(s.Cell, n).Lo == s.Cell && ChamberSites.Joined(s.Cell, n)
                                && ChamberSites.TryGetSite(n.X, n.Y, n.Z, out _))
                    .Select(n => (A: s, B: Site(n))))
                .OrderBy(p => p.A.Reach.Union(p.B.Reach) is var b ? (long)(b.MaxX - b.MinX) * (b.MaxY - b.MinY) * (b.MaxZ - b.MinZ) : 0)
                .First();
            var box = pair.A.Reach.Union(pair.B.Reach);
            var region = new ChamberRegion((box.MinX >> Chunk.SizeShift, box.MinY >> Chunk.SizeShift, box.MinZ >> Chunk.SizeShift),
                (box.MaxX >> Chunk.SizeShift, box.MaxY >> Chunk.SizeShift, box.MaxZ >> Chunk.SizeShift));
            var from = FloorCell(region, pair.A);
            var to = FloorCell(region, pair.B);
            Assert.True(from.HasValue && to.HasValue, $"seed {seed}: no open floor in {pair.A.Cell} or {pair.B.Cell}");

            // Flood the chamber air from one room's floor
            var reached = new HashSet<(int, int, int)> { from.Value };
            var pending = new Queue<(int X, int Y, int Z)>(reached);
            while (pending.TryDequeue(out var p) && !reached.Contains(to.Value))
                foreach (var (dx, dy, dz) in Six)
                {
                    var q = (p.X + dx, p.Y + dy, p.Z + dz);
                    if (region.IsChamberAir(q.Item1, q.Item2, q.Item3) && reached.Add(q)) pending.Enqueue(q);
                }
            Assert.True(reached.Contains(to.Value), $"seed {seed}: the air of {pair.A.Cell} does not reach {pair.B.Cell}");
        });
    }

    [Fact]
    public void EveryChamberHasGroundToStandOn()
    {
        ForEachSeed(seed =>
        {
            foreach (var site in Sites(0, -520))
                Assert.True(StandingCell(site).HasValue, $"seed {seed}: chamber {site.Cell} at ({site.Main.X:F0}, {site.Main.FloorY:F0}, {site.Main.Z:F0}) has no floor to stand on");
        });
    }

    [Fact]
    public void NoChamberReachesTheBarrier()
    {
        ForEachSeed(seed =>
        {
            foreach (var site in Sites(-300, -520))
            {
                // No cell of the barrier band under anything the chamber reaches is opened
                var r = site.Reach;
                for (var x = r.MinX; x <= r.MaxX; x += 4)
                for (var z = r.MinZ; z <= r.MaxZ; z += 4)
                for (var y = WorldGenerationConfig.BarrierFullTopY; y <= WorldGenerationConfig.BarrierTopY; y += 2)
                    Assert.True(CellAt(x, y, z) != ChamberCell.Open, $"seed {seed}: chamber {site.Cell} opens ({x}, {y}, {z})");
            }
        });
    }

    [Fact]
    public void NoSealedRoomMeetsAChambersAir()
    {
        ForEachSeed(seed =>
        {
            const int half = 1024;
            var shift = WorldFeatureConfig.RuinCellShift;
            var checkedRooms = 0;
            for (var cx = -half >> shift; cx < half >> shift; cx++)
            for (var cz = -half >> shift; cz < half >> shift; cz++)
            {
                if (!RuinPlacement.TryRollRuin(StructureKind.Underground, cx, cz, 0, out var hash, out var x, out var z)
                    || !RuinPlacement.TryFindUndergroundSite(x, z, hash, out var t, out var oy))
                    continue;
                checkedRooms++;
                // The room's shell and the cells round it
                for (var px = x - t.Half - 1; px <= x + t.Half + 1; px++)
                for (var pz = z - t.Half - 1; pz <= z + t.Half + 1; pz++)
                for (var py = oy - 1; py <= oy + t.Height; py++)
                {
                    var shell = px <= x - t.Half || px >= x + t.Half || pz <= z - t.Half || pz >= z + t.Half
                                || py <= oy || py >= oy + t.Height - 1;
                    if (shell) Assert.NotEqual(ChamberCell.Open, CellAt(px, py, pz));
                }
            }
            Assert.True(checkedRooms > 0, $"seed {seed}: no underground room was checked");
        });
    }

    [Fact]
    public void TheSeaNeverStandsAgainstAChamber()
    {
        var found = 0;
        ForEachSeed(seed =>
        {
            foreach (var site in UnderTheSea())
            {
                found++;
                var region = ChamberRegion.Around(site, 5);
                foreach (var (key, chunk) in region.Chunks())
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                {
                    if (!BlockType.IsFluid(chunk.GetLocalBlock(lx, ly, lz))) continue;
                    int x = key.X * Chunk.Size + lx, y = key.Y * Chunk.Size + ly, z = key.Z * Chunk.Size + lz;
                    foreach (var (dx, dy, dz) in Below)
                    {
                        if (!region.Holds(x + dx, y + dy, z + dz)) continue;
                        Assert.False(region.IsChamberAir(x + dx, y + dy, z + dz) && region.At(x + dx, y + dy, z + dz) == BlockType.Air,
                            $"seed {seed}: fluid at ({x}, {y}, {z}) stands against chamber air");
                    }
                }
                break;
            }
        });
        Assert.True(found > 0, "no chamber under the sea was found to check");
    }

    private static readonly (int X, int Y, int Z)[] Six =
        [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
    private static readonly (int X, int Y, int Z)[] Below = [(1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -1, 0)];

    private static void ForEachSeed(Action<int> check)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                check(seed);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static IEnumerable<ChamberSite> Sites(int top, int bottom) => ChamberRegion.SitesIn(top, bottom, CellReach);

    private static ChamberSite Site((int X, int Y, int Z) cell) =>
        ChamberSites.TryGetSite(cell.X, cell.Y, cell.Z, out var s) ? s : throw new InvalidOperationException();

    // The chambers whose main floor center lies under the sea, nearest the origin first
    private static IEnumerable<ChamberSite> UnderTheSea()
    {
        const int reach = 24;
        for (var ring = 0; ring <= reach; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            for (var cy = -8; cy <= 0; cy++)
            {
                if (!ChamberSites.TryGetSite(cx, cy, cz, out var site)) continue;
                int x = (int)MathF.Floor(site.Main.X), z = (int)MathF.Floor(site.Main.Z);
                var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
                var li = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
                if (column.Bed[li] < column.WaterLevel[li] && column.WaterLevel[li] <= WorldGenerationConfig.SeaLevel)
                    yield return site;
            }
        }
    }

    private static ChamberCell CellAt(int x, int y, int z) => ChamberCaves.CellAt(x, y, z,
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift), ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));

    // An open cell over ground (a cell the chambers leave or keep as rock) with two more open over it, near the main
    // floor center: where a player stands
    private static (int X, int Y, int Z)? StandingCell(ChamberSite site)
    {
        var m = site.Main;
        for (var ring = 0; ring <= (int)(m.Radius * 0.7f); ring += 2)
        for (var a = 0; a < 8; a++)
        {
            var x = (int)MathF.Floor(m.X + MathF.Cos(a * MathF.PI / 4f) * ring);
            var z = (int)MathF.Floor(m.Z + MathF.Sin(a * MathF.PI / 4f) * ring);
            for (var y = (int)m.FloorY - (int)ChamberConfig.MaxScree - 3; y < (int)m.FloorY + 8; y++)
                if (CellAt(x, y - 1, z) != ChamberCell.Open && CellAt(x, y, z) == ChamberCell.Open
                    && CellAt(x, y + 1, z) == ChamberCell.Open && CellAt(x, y + 2, z) == ChamberCell.Open)
                    return (x, y, z);
        }
        return null;
    }

    private static (int X, int Y, int Z)? FloorCell(ChamberRegion region, ChamberSite site) =>
        StandingCell(site) is { } c && region.IsChamberAir(c.X, c.Y, c.Z) ? c : null;

    private static ushort[] Generate((int X, int Y, int Z) key)
    {
        var chunk = new Chunk(null!, new Vector3(key.X, key.Y, key.Z), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        var blocks = new ushort[Chunk.BlockCount];
        for (var i = 0; i < blocks.Length; i++) blocks[i] = chunk.Storage.Get(i);
        return blocks;
    }
}
