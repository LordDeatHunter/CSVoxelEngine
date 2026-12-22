using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// Desert sinkholes (<see cref="DesertSinkholes"/>): a site stands only on flat, dry desert and only in Dynamic worlds;
/// the generated shaft is open from its mouth down into its cavern; no gravity block is left over open air round it;
/// the chunk stamp writes exactly what the point rule says across every seam; and no tree stands in its mouth.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DesertSinkholeTests(ITestOutputHelper output)
{
    private const int Shift = WorldFeatureConfig.DesertSinkholeCellShift;

    /// <summary>The nearest few sinkholes of the default seed's Dynamic world, ring by ring of cells round the origin.</summary>
    private static List<DesertSinkholes.Site> Sites(int wanted)
    {
        var sites = new List<DesertSinkholes.Site>();
        for (var ring = 0; ring <= 40 && sites.Count < wanted; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == ring && sites.Count < wanted && DesertSinkholes.SiteOf(cx, cz) is { } site)
                sites.Add(site);
        Assert.True(sites.Count > 0, "no desert sinkhole found");
        return sites;
    }

    private static void InDynamic(Action body)
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    /// <summary>Reads generated world cells, generating each chunk once.</summary>
    private sealed class GeneratedWorld
    {
        private readonly Dictionary<(int, int, int), ushort[]> _chunks = new();

        public ushort this[int x, int y, int z]
        {
            get
            {
                var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
                if (!_chunks.TryGetValue(key, out var blocks))
                {
                    var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                    ChunkTerrainFill.GenerateBlockData(chunk);
                    _chunks[key] = blocks = chunk.Storage.ToDense();
                }
                return blocks[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
            }
        }
    }

    [Fact]
    public void ASinkholeStandsOnlyOnFlatDryDesertInDynamicWorlds()
    {
        InDynamic(() =>
        {
            foreach (var site in Sites(4))
            {
                output.WriteLine($"sinkhole at ({site.X}, {site.Ground}, {site.Z}) radius {site.Radius:F1}, foot {site.ShaftFoot}");
                Assert.Equal(Biome.Desert, TerrainGenerator.BiomeAt(site.X, site.Z));
                // The ground is measured before the sinkhole lowers its own columns
                var probe = TerrainGenerator.Compute(site.X >> Chunk.SizeShift, site.Z >> Chunk.SizeShift, waterfalls: false);
                Assert.Equal(probe.Heights[VoxelCoords.ColumnIndex(site.X & Chunk.SizeMask, site.Z & Chunk.SizeMask)], site.Ground);
                Assert.False(TerrainGenerator.IsWaterColumn(site.X, site.Z, site.Ground));
                Assert.True(site.CavernFloor < site.ShaftFoot && site.ShaftFoot < site.Ground);
            }
        });

        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        for (var cx = -8; cx <= 8; cx++)
        for (var cz = -8; cz <= 8; cz++)
            Assert.Null(DesertSinkholes.SiteOf(cx, cz));
    }

    [Fact]
    public void TheStampWritesExactlyWhatThePointRuleSaysAcrossEverySeam() => InDynamic(() =>
    {
        var site = Sites(1)[0];
        var sand = ContentRegistry.RequireBlock("sand").Id;
        var reach = WorldFeatureConfig.DesertSinkholeMaxTunnelLength + 6;
        var kinds = new HashSet<DesertSinkholes.Kind>();
        var blocks = new ushort[Chunk.BlockCount];
        for (var x0 = (site.X - reach) & ~Chunk.SizeMask; x0 <= site.X + reach; x0 += Chunk.Size)
        for (var z0 = (site.Z - reach) & ~Chunk.SizeMask; z0 <= site.Z + reach; z0 += Chunk.Size)
        for (var y0 = site.LowestY & ~Chunk.SizeMask; y0 <= site.HighestY; y0 += Chunk.Size)
        {
            // Sand everywhere, a host every wall band replaces
            Array.Fill(blocks, sand);
            byte[]? state = null;
            DesertSinkholes.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var cell = DesertSinkholes.CellAt(site, x0 + x, y0 + y, z0 + z);
                kinds.Add(cell.Kind);
                var expected = cell.Kind switch
                {
                    DesertSinkholes.Kind.None => sand,
                    DesertSinkholes.Kind.Air => BlockType.Air,
                    _ => cell.Block,
                };
                Assert.Equal(expected, blocks[Chunk.Idx(x, y, z)]);
            }
        }
        Assert.Contains(DesertSinkholes.Kind.Air, kinds);
        Assert.Contains(DesertSinkholes.Kind.Wall, kinds);
        Assert.Contains(DesertSinkholes.Kind.Solid, kinds);
    });

    [Fact]
    public void TheGeneratedShaftIsOpenIntoItsCavernAndLeavesNoGravityBlockOverAir() => InDynamic(() =>
    {
        var pebbles = ContentRegistry.RequireBlock("sandstone_pebble_pile").Id;
        foreach (var site in Sites(2))
        {
            var world = new GeneratedWorld();
            // Under the mouth's center the hole is open from the ground down to the cavern's floor
            for (var y = site.Ground; y >= site.CavernFloor + 1; y--)
                Assert.True(world[site.X, y, site.Z] == BlockType.Air,
                    $"the sinkhole at ({site.X}, {site.Z}) is closed at y {y} by {world[site.X, y, site.Z]}");

            // The heightmap opens the shaft to the sky down to the cavern's floor, so the sun lights it all the way
            Assert.Equal(site.CavernFloor - 1, RuinPlacement.HeightAt(site.X, site.Z));

            // Round the mouth and down the shaft no falling block hangs over the air it cut
            var reach = (int)site.MouthRadius + 4;
            for (var x = site.X - reach; x <= site.X + reach; x++)
            for (var z = site.Z - reach; z <= site.Z + reach; z++)
            {
                // No cell the hole decides stands solid above its column's (lowered) height but rubble on the floor
                var height = RuinPlacement.HeightAt(x, z);
                for (var y = height + 1; y <= site.HighestY; y++)
                {
                    if (DesertSinkholes.CellAt(site, x, y, z).Kind == DesertSinkholes.Kind.None) continue;
                    var above = world[x, y, z];
                    Assert.True(above == BlockType.Air || above == pebbles || !BlockType.IsSolid(above),
                        $"a solid {above} stands at ({x}, {y}, {z}) over the height {height}");
                }
            }
            for (var x = site.X - reach; x <= site.X + reach; x++)
            for (var z = site.Z - reach; z <= site.Z + reach; z++)
            for (var y = site.ShaftFoot; y <= site.HighestY; y++)
            {
                var id = world[x, y, z];
                // Only over the air the sinkhole cut: older caves keep their own roofs
                if (!BlockType.IsFalling(id) || DesertSinkholes.CellAt(site, x, y - 1, z).Kind != DesertSinkholes.Kind.Air) continue;
                Assert.False(world[x, y - 1, z] == BlockType.Air, $"a falling block at ({x}, {y}, {z}) hangs over air");
            }
        }
    });

    [Fact]
    public void NoTreeStandsInAMouth() => InDynamic(() =>
    {
        foreach (var site in Sites(2))
        {
            Assert.True(DesertSinkholes.IsNear(site.X, site.Z));
            Assert.True(DesertSinkholes.IsNear(site.X + (int)site.MouthRadius, site.Z));
            var far = (int)MathF.Ceiling(site.MouthRadius) + WorldFeatureConfig.DesertSinkholeTreeMargin + 2;
            Assert.False(DesertSinkholes.IsNear(site.X + far, site.Z));
        }
    });
}
