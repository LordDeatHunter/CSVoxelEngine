using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// Cave formations against the rocks a Dynamic world really generates, from the shallow caves to hell's caverns: every
/// rock that roofs or floors a cave has formations of its own (or sits in one, an ore or a crystal), so a new rock a
/// generator starts laying fails here until its line is in <c>block_families/cave_formations.json</c>; and every part in
/// a generated chunk wears the rock that holds its chain.
/// </summary>
[Collection("Worldgen seed")]
public sealed class CaveFormationHostTests : IDisposable
{
    private const int Size = Chunk.Size;

    // Rock-sounding blocks that are no rock: the clay deposits and what structures build and furnish with
    private static readonly HashSet<string> NotRock = new(StringComparer.Ordinal)
    {
        "ochre_clay", "clay_pot", "clay_urn", "cobblestone", "stone_bricks", "cobbled_basalt", "ruin_chest_basalt",
    };

    public CaveFormationHostTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    // Chunks across the overworld's cave bands and hell's caverns
    private static IEnumerable<ushort[]> Chunks()
    {
        int[] bands = [-2, -5, -9, -14, -20, -27, -39, -44, -50, -57];
        for (var cx = -40; cx <= 40; cx += 20)
        for (var cz = -40; cz <= 40; cz += 20)
        foreach (var cy in bands)
        {
            var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            yield return chunk.Storage.ToDense();
        }
    }

    [Fact]
    public void EveryRockThatRoofsOrFloorsACaveHasItsFormations()
    {
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var blocks in Chunks())
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            for (var y = 1; y < Size - 1; y++)
            {
                if (blocks[Chunk.Idx(x, y, z)] != BlockType.Air) continue;
                foreach (var host in new[] { blocks[Chunk.Idx(x, y + 1, z)], blocks[Chunk.Idx(x, y - 1, z)] })
                {
                    var type = BlockType.ById[host];
                    if (type is null || !BlockType.IsSolid(host) || type.Sfx != "hit_rock" || NotRock.Contains(type.Name)) continue;
                    // An ore or crystal borrows the rock round it
                    if (CaveFormationGenerator.HasFamily(host) || CaveFormationRocks.IsEmbedded(host)) continue;
                    missing.Add(type.Name);
                }
            }
        Assert.True(missing.Count == 0, "rocks roofing or flooring a cave without formations: " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryGeneratedPartWearsTheRockHoldingItsChain()
    {
        var parts = 0;
        foreach (var blocks in Chunks())
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
            for (var y = 1; y < Size - 1; y++)
            {
                var id = blocks[Chunk.Idx(x, y, z)];
                if (!CaveFormationRocks.IsPart(id)) continue;
                parts++;
                var type = BlockType.ById[id]!;
                var step = type.SupportAbove ? 1 : -1;
                var root = y;
                while (root > 0 && root < Size - 1 && CaveFormationRocks.IsPart(blocks[Chunk.Idx(x, root, z)])
                       && BlockType.ById[blocks[Chunk.Idx(x, root, z)]]!.SupportAbove == type.SupportAbove)
                    root += step;
                // A chain running out of the chunk has its root in the next one
                if (CaveFormationRocks.IsPart(blocks[Chunk.Idx(x, root, z)])) continue;
                var rock = CaveFormationRocks.RockOf(blocks, x, root, z);
                Assert.True(rock != 0, $"{type.Name} hangs or stands on {BlockType.ById[blocks[Chunk.Idx(x, root, z)]]?.Name}");
                var family = Enum.GetValues<FormationPart>().Select(p =>
                    type.SupportAbove ? CaveFormationGenerator.HangingPart(rock, p) : CaveFormationGenerator.StandingPart(rock, p));
                Assert.Contains(id, family);
            }
        Assert.True(parts > 0, "no formation in the sampled caves");
    }
}
