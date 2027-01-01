using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The chamber landforms' rules, on the largest chambers round the origin of the default Dynamic seed.</summary>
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
}
