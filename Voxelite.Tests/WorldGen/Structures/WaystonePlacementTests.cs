using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>The waystone satellites (<see cref="WaystonePlacement"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaystonePlacementTests
{
    private static readonly StructureKind[] Kinds =
        [StructureKind.Surface, StructureKind.Underground, StructureKind.Hell, StructureKind.Sky];

    public WaystonePlacementTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    // The desert's shrine holds the desert's own waystone, every other template its realm's
    private static ushort WaystoneOf(StructureTemplate template) =>
        ContentRegistry.RequireBlock(template.Biomes is [Biome.Desert]
            ? "waystone_desert"
            : $"waystone_{template.Kind.ToString().ToLowerInvariant()}").Id;

    [Fact]
    public void EverySatelliteHoldsExactlyOneWaystoneOfItsOwnRealm()
    {
        foreach (var kind in Kinds)
        {
            Assert.NotEmpty(StructureRegistry.SatellitesOf(kind));
            foreach (var template in StructureRegistry.SatellitesOf(kind))
            {
                var waystones = new List<int>();
                for (var y = 0; y < template.Height; y++)
                for (var z = 0; z < template.Size; z++)
                for (var x = 0; x < template.Size; x++)
                {
                    var cell = template.CellAt(0, x, y, z);
                    if (cell > 0 && BlockType.ById[StructureCell.BlockOf(cell)]!.Waystone) waystones.Add(StructureCell.BlockOf(cell));
                }
                Assert.Equal(new List<int> { WaystoneOf(template) }, waystones);
            }
        }
    }

    [Fact]
    public void EveryWorldHasAWaystoneAShortWalkFromItsSpawn()
    {
        try
        {
            foreach (var seed in new[] { WorldSeed.Default, 1, 1234, 98765, -42, 777 })
            {
                WorldSeed.Apply(seed);
                Assert.True(WaystonePlacement.TryFindSpawn(out var waystone), $"seed {seed} has no spawn waystone");
                Assert.True(WaystonePlacement.TryFindSpawn(out var again));
                Assert.Equal(waystone, again);

                // Near the origin, but never over the spawn column itself
                var distance = MathF.Sqrt(waystone.X * waystone.X + waystone.Z * waystone.Z);
                Assert.InRange(distance, WorldFeatureConfig.WaystoneSpawnMinDistance - 1f, WorldFeatureConfig.WaystoneSpawnMaxDistance + 1f);
                Assert.False(waystone.MinX <= 0 && waystone.MaxX >= 0 && waystone.MinZ <= 0 && waystone.MaxZ >= 0,
                    $"seed {seed}'s spawn waystone covers the spawn column");

                // ... and the world really generates it there
                var (x, y, z) = WaystoneCell(waystone);
                var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift),
                    generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                Assert.Equal(WaystoneOf(waystone.Template),
                    chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask));
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static (int X, int Y, int Z) WaystoneCell(PlacedStructure placed)
    {
        var template = placed.Template;
        for (var y = 0; y < template.Height; y++)
        for (var z = 0; z < template.Size; z++)
        for (var x = 0; x < template.Size; x++)
        {
            var cell = template.CellAt(placed.Turns, x, y, z);
            if (cell > 0 && BlockType.ById[StructureCell.BlockOf(cell)]!.Waystone) return (placed.MinX + x, placed.OriginY + y, placed.MinZ + z);
        }
        throw new InvalidOperationException($"{template.Name} holds no waystone");
    }
}
