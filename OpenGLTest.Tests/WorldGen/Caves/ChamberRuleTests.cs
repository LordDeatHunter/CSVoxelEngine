using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The cave chambers' rules over the site cells round the origin of several Dynamic seeds: every depth band holds
/// chambers, every chamber joins another and its passages end inside rooms, nothing reaches down to the barrier, a
/// chamber's floor is mostly ground one can stand on, and a Legacy world digs none. In the "Worldgen seed" collection
/// because it reseeds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChamberRuleTests
{
    private static readonly int[] Seeds = [WorldSeed.Default, 424242, 9001];
    private static readonly (int Top, int Bottom)[] Bands = [(-40, -150), (-150, -300), (-300, -500)];
    private const int CellReach = 3;

    public ChamberRuleTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryDepthBandHoldsChambers() => ForEachSeed(sites =>
    {
        foreach (var (top, bottom) in Bands)
            Assert.Contains(sites, s => s.Main.FloorY <= top && s.Main.FloorY > bottom);
    });

    [Fact]
    public void EveryChamberJoinsAnotherAndItsPassagesEndInsideRooms() => ForEachSeed(sites =>
    {
        foreach (var site in sites)
        {
            Assert.True(site.Links >= 1, $"chamber {site.Cell} joins nothing");
            foreach (var p in site.Passages)
            {
                Assert.True(InsideSomeDome(p.X0, p.Y0 + 1.5f, p.Z0), $"a passage of {site.Cell} starts in rock");
                Assert.True(InsideSomeDome(p.X1, p.Y1 + 1.5f, p.Z1), $"a passage of {site.Cell} ends in rock");
            }
        }
    });

    [Fact]
    public void NothingReachesDownToTheBarrier() => ForEachSeed(sites =>
    {
        // The warp and the floor roll can lower a surface by at most this much
        const float sink = ChamberConfig.WarpUp + ChamberConfig.RollAmplitude + 1f;
        var floor = WorldGenerationConfig.BarrierTopY + sink;
        foreach (var site in sites)
        {
            Assert.All(site.Domes, d => Assert.True(d.FloorY > floor, $"a dome of {site.Cell} reaches the barrier"));
            Assert.All(site.Shafts, s => Assert.True(s.BottomY > floor, $"a shaft of {site.Cell} reaches the barrier"));
            Assert.All(site.Passages, p => Assert.True(MathF.Min(p.Y0, p.Y1) > floor, $"a passage of {site.Cell} reaches the barrier"));
        }
    });

    [Fact]
    public void ChamberFloorsAreMostlyStandingGround() => ForEachSeed(sites =>
    {
        foreach (var site in sites.Where(s => s.Main.Radius >= 12f).Take(4))
        {
            var m = site.Main;
            int columns = 0, standing = 0;
            var reach = (int)(m.Radius * 0.4f);
            for (var dx = -reach; dx <= reach; dx += 3)
            for (var dz = -reach; dz <= reach; dz += 3)
            {
                columns++;
                if (HasStandingCell((int)m.X + dx, (int)m.FloorY, (int)m.Z + dz)) standing++;
            }
            Assert.True(standing * 2 >= columns, $"chamber {site.Cell}: only {standing} of {columns} floor columns can be stood on");
        }
    });

    [Fact]
    public void LegacyWorldsDigNoChambers()
    {
        WorldSeed.Apply(WorldSeed.Default);
        Assert.False(ChamberCaves.Active);
    }

    private static void ForEachSeed(Action<List<ChamberSite>> check)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                var sites = new List<ChamberSite>();
                for (var cx = -CellReach; cx <= CellReach; cx++)
                for (var cy = -8; cy <= 0; cy++)
                for (var cz = -CellReach; cz <= CellReach; cz++)
                    if (ChamberSites.TryGetSite(cx, cy, cz, out var site)) sites.Add(site);
                Assert.NotEmpty(sites);
                check(sites);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static bool InsideSomeDome(float x, float y, float z)
    {
        var near = new List<ChamberSite>();
        ChamberSites.Gather(new ChamberBox((int)x, (int)y, (int)z, (int)x, (int)y, (int)z), near);
        return near.Any(s => s.Domes.Any(d => d.Distance(x, y, z, 0f, out _) < 0f));
    }

    // A rock cell with two open cells over it, within a few blocks of the floor height
    private static bool HasStandingCell(int x, int floorY, int z)
    {
        for (var y = floorY + 6; y >= floorY - 6; y--)
            if (At(x, y, z) != ChamberCell.Open && At(x, y + 1, z) == ChamberCell.Open && At(x, y + 2, z) == ChamberCell.Open)
                return true;
        return false;
    }

    private static ChamberCell At(int x, int y, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return ChamberCaves.CellAt(x, y, z, column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
    }
}
