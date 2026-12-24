using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The chamber landforms' rules, on the largest chambers round the origin of the default Dynamic seed: a form keeps
/// inside its box, its rock rests on or hangs from rock, no form cuts a room off from its passages, the chunk stamp and
/// the point query agree on every kept cell, a big room holds forms in every quarter, and neighbors rarely lead with the
/// same theme.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChamberLandformTests : IDisposable
{
    private const int Rooms = 3;

    public ChamberLandformTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static List<ChamberSite> SitesNearOrigin(int range = 3) =>
        Enumerable.Range(-range, 2 * range + 1)
            .SelectMany(cx => Enumerable.Range(-8, 9).SelectMany(cy => Enumerable.Range(-range, 2 * range + 1).Select(cz => (cx, cy, cz))))
            .Select(c => ChamberSites.TryGetSite(c.cx, c.cy, c.cz, out var s) ? s : null)
            .Where(s => s is not null).Select(s => s!).ToList();

    private static List<ChamberSite> LargestRooms() =>
        SitesNearOrigin().Where(s => s.Forms.Length > 0).OrderByDescending(s => s.Main.Radius).Take(Rooms).ToList();

    [Fact]
    public void AFormHoldsNoCellOutsideItsBox()
    {
        foreach (var site in LargestRooms())
        foreach (var form in site.Forms)
        {
            var b = form.Bounds;
            // The shell one cell outside the box, wherever the chamber could keep the cell (near its domes)
            for (var x = b.MinX - 1; x <= b.MaxX + 1; x++)
            for (var y = Math.Max(b.MinY, site.Box.MinY) - 1; y <= Math.Min(b.MaxY, site.Box.MaxY) + 1; y++)
            for (var z = b.MinZ - 1; z <= b.MaxZ + 1; z++)
            {
                if (b.Contains(x, y, z)) continue;
                var near = site.Domes.Min(d => d.Distance(x + 0.5f, y + 0.5f, z + 0.5f, 0f, out _));
                if (near >= 2f) continue;
                Assert.False(form.Contains(x, y, z, near), $"{form.GetType().Name} of {site.Cell} holds ({x},{y},{z}) outside {b}");
            }
        }
    }

    [Fact]
    public void LandformRockRestsOnOrHangsFromRock()
    {
        foreach (var site in LargestRooms())
        {
            var grid = new CarvedGrid(site.Reach);
            // Flood the kept cells outward from every one that touches plain rock; what the flood misses floats
            var reached = new HashSet<(int, int, int)>();
            var queue = new Queue<(int X, int Y, int Z)>();
            var kept = 0;
            foreach (var c in grid.Cells(ChamberCell.Kept))
            {
                kept++;
                if (Neighbors(c).Any(n => grid.At(n.X, n.Y, n.Z) == ChamberCell.Rock) && reached.Add(c)) queue.Enqueue(c);
            }
            while (queue.Count > 0)
                foreach (var n in Neighbors(queue.Dequeue()))
                    if (grid.At(n.X, n.Y, n.Z) == ChamberCell.Kept && reached.Add(n)) queue.Enqueue(n);
            // A form cut where a neighboring chamber's air runs through its box may leave a crumb; never more
            Assert.True(kept - reached.Count <= kept / 200, $"{site.Cell}: {kept - reached.Count} of {kept} kept cells float");
        }
    }

    [Fact]
    public void NoFormCutsARoomOffFromItsPassages()
    {
        foreach (var site in LargestRooms().Where(s => s.Passages.Length > 0))
        {
            var grid = new CarvedGrid(site.Reach);
            var m = site.Main;
            var start = grid.OpenNear((int)m.X, (int)m.FloorY + 2, (int)m.Z);
            var open = grid.Flood(start);
            foreach (var p in site.Passages)
            {
                // The middle of the passage's bent centerline (ChamberPassage.Distance bows it by Bend there)
                var len = MathF.Max(1f, MathF.Sqrt((p.X1 - p.X0) * (p.X1 - p.X0) + (p.Z1 - p.Z0) * (p.Z1 - p.Z0)));
                var x = (int)MathF.Floor((p.X0 + p.X1) * 0.5f + (p.Z1 - p.Z0) / len * p.Bend);
                var z = (int)MathF.Floor((p.Z0 + p.Z1) * 0.5f - (p.X1 - p.X0) / len * p.Bend);
                var y = (int)MathF.Floor(p.FloorAt(0.5f)) + 2;
                var cell = grid.OpenNear(x, y, z);
                Assert.True(open.Contains(cell), $"{site.Cell}: the passage through ({x},{y},{z}) is cut off from the room");
            }
        }
    }

    [Fact]
    public void TheChunkStampKeepsExactlyThePointQuerysCells()
    {
        var site = LargestRooms()[0];
        var m = site.Main;
        var x0 = (int)m.X & ~Chunk.SizeMask;
        var y0 = (int)m.FloorY & ~Chunk.SizeMask;
        var z0 = (int)m.Z & ~Chunk.SizeMask;
        for (var cx = x0 - Chunk.Size; cx <= x0 + Chunk.Size; cx += Chunk.Size)
        for (var cz = z0 - Chunk.Size; cz <= z0 + Chunk.Size; cz += Chunk.Size)
        {
            var column = ColumnCache.Get(cx >> Chunk.SizeShift, cz >> Chunk.SizeShift);
            var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            Array.Fill(blocks, (ushort)1);
            var keep = new ulong[blocks.Length / 64];
            ChamberCaves.Carve(blocks, column, cx, y0, cz, keep);
            for (var lx = 0; lx < Chunk.Size; lx++)
            for (var ly = 0; ly < Chunk.Size; ly++)
            for (var lz = 0; lz < Chunk.Size; lz++)
            {
                var stamp = ChamberCaves.IsKept(keep, Chunk.Idx(lx, ly, lz));
                var point = ChamberCaves.CellAt(cx + lx, y0 + ly, cz + lz, column, (lx << Chunk.SizeShift) | lz) == ChamberCell.Kept;
                Assert.Equal(point, stamp);
            }
        }
    }

    [Fact]
    public void ABigRoomHoldsFormsInEveryQuarterOfItsFloor()
    {
        foreach (var site in LargestRooms().Where(s => s.Main.Radius >= ChamberFormConfig.BareQuarterRadius))
        {
            var grid = new CarvedGrid(site.Box);
            var m = site.Main;
            var main = site.Domes[0];
            var held = new bool[4];
            foreach (var (x, y, z) in grid.Cells(ChamberCell.Kept))
            {
                if (y < m.FloorY || y > m.FloorY + m.Height) continue;
                var dx = x + 0.5f - main.X;
                var dz = z + 0.5f - main.Z;
                var u = (dx * main.Cos + dz * main.Sin) / main.Rx;
                var v = (dz * main.Cos - dx * main.Sin) / main.Rz;
                var share = MathF.Sqrt(u * u + v * v);
                if (share is < 0.1f or > 0.95f) continue;
                var angle = MathF.Atan2(dz, dx);
                if (angle < 0f) angle += MathF.Tau;
                held[Math.Min(3, (int)(angle / (MathF.PI / 2f)))] = true;
            }
            Assert.True(held.All(h => h), $"{site.Cell} (radius {m.Radius:F0}) has a bare quarter: {string.Join(",", held)}");
        }
    }

    [Fact]
    public void JoinedNeighborsRarelyLeadWithTheSameTheme()
    {
        var sites = SitesNearOrigin(4).ToDictionary(s => s.Cell);
        int pairs = 0, same = 0;
        foreach (var (cell, site) in sites)
        foreach (var n in ChamberSites.Neighbors(cell))
        {
            if (ChamberSites.Ordered(cell, n).Lo != cell || !sites.TryGetValue(n, out var other) || !ChamberSites.Joined(cell, n)) continue;
            pairs++;
            if (Lead(site) == Lead(other)) same++;
        }
        Assert.True(pairs >= 20, $"only {pairs} joined pairs to judge");
        Assert.True(same * 10 <= pairs, $"{same} of {pairs} joined neighbors lead with the same theme");
    }

    // The theme a room leads with: its first, or its second when a sinkhole was moved before it
    private static ChamberTheme Lead(ChamberSite site) =>
        site.Themes[0] == ChamberTheme.Sinkhole && site.Themes.Length > 1 ? site.Themes[1] : site.Themes[0];

    private static IEnumerable<(int X, int Y, int Z)> Neighbors((int X, int Y, int Z) c)
    {
        yield return (c.X + 1, c.Y, c.Z);
        yield return (c.X - 1, c.Y, c.Z);
        yield return (c.X, c.Y + 1, c.Z);
        yield return (c.X, c.Y - 1, c.Z);
        yield return (c.X, c.Y, c.Z + 1);
        yield return (c.X, c.Y, c.Z - 1);
    }

    /// <summary>The chamber field carved chunk by chunk over a box: open, kept or rock per cell (rock outside).</summary>
    private sealed class CarvedGrid
    {
        private readonly int _x0, _y0, _z0, _sx, _sy, _sz;
        private readonly ChamberCell[] _cells;

        public CarvedGrid(ChamberBox box)
        {
            _x0 = box.MinX & ~Chunk.SizeMask;
            _y0 = box.MinY & ~Chunk.SizeMask;
            _z0 = box.MinZ & ~Chunk.SizeMask;
            _sx = (box.MaxX | Chunk.SizeMask) + 1 - _x0;
            _sy = (box.MaxY | Chunk.SizeMask) + 1 - _y0;
            _sz = (box.MaxZ | Chunk.SizeMask) + 1 - _z0;
            _cells = new ChamberCell[_sx * _sy * _sz];
            var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            var keep = new ulong[blocks.Length / 64];
            for (var cx = _x0; cx < _x0 + _sx; cx += Chunk.Size)
            for (var cz = _z0; cz < _z0 + _sz; cz += Chunk.Size)
            {
                var column = ColumnCache.Get(cx >> Chunk.SizeShift, cz >> Chunk.SizeShift);
                for (var cy = _y0; cy < _y0 + _sy; cy += Chunk.Size)
                {
                    Array.Fill(blocks, (ushort)1);
                    Array.Clear(keep);
                    ChamberCaves.Carve(blocks, column, cx, cy, cz, keep);
                    for (var lx = 0; lx < Chunk.Size; lx++)
                    for (var ly = 0; ly < Chunk.Size; ly++)
                    for (var lz = 0; lz < Chunk.Size; lz++)
                    {
                        var idx = Chunk.Idx(lx, ly, lz);
                        _cells[Index(cx + lx, cy + ly, cz + lz)] = ChamberCaves.IsKept(keep, idx) ? ChamberCell.Kept
                            : blocks[idx] == BlockType.Air ? ChamberCell.Open : ChamberCell.Rock;
                    }
                }
            }
        }

        public ChamberCell At(int x, int y, int z) =>
            x >= _x0 && y >= _y0 && z >= _z0 && x < _x0 + _sx && y < _y0 + _sy && z < _z0 + _sz
                ? _cells[Index(x, y, z)] : ChamberCell.Rock;

        public IEnumerable<(int X, int Y, int Z)> Cells(ChamberCell kind)
        {
            for (var x = 0; x < _sx; x++)
            for (var y = 0; y < _sy; y++)
            for (var z = 0; z < _sz; z++)
                if (_cells[(x * _sy + y) * _sz + z] == kind)
                    yield return (_x0 + x, _y0 + y, _z0 + z);
        }

        /// <summary>The open cell nearest (x, y, z) by a growing cube search.</summary>
        public (int X, int Y, int Z) OpenNear(int x, int y, int z)
        {
            for (var r = 0; r < 12; r++)
            for (var dx = -r; dx <= r; dx++)
            for (var dy = -r; dy <= r; dy++)
            for (var dz = -r; dz <= r; dz++)
                if (At(x + dx, y + dy, z + dz) == ChamberCell.Open)
                    return (x + dx, y + dy, z + dz);
            return (x, y, z);
        }

        /// <summary>Every open cell joined by faces to <paramref name="start"/>.</summary>
        public HashSet<(int X, int Y, int Z)> Flood((int X, int Y, int Z) start)
        {
            var seen = new HashSet<(int, int, int)> { start };
            var queue = new Queue<(int X, int Y, int Z)>();
            queue.Enqueue(start);
            while (queue.Count > 0)
                foreach (var n in Neighbors(queue.Dequeue()))
                    if (At(n.X, n.Y, n.Z) == ChamberCell.Open && seen.Add(n)) queue.Enqueue(n);
            return seen;
        }

        private int Index(int x, int y, int z) => ((x - _x0) * _sy + (y - _y0)) * _sz + (z - _z0);
    }
}
