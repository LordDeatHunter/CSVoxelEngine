using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.Content.Blocks;

/// <summary>
/// The block families (<see cref="BlockFamilyExpander"/>): every part made for a rock wears that rock's own tile and
/// nothing else, sounds, digs and drops like the rock, is softer than it, and keeps the part's shape; the plain stone
/// set keeps the names older worlds saved. The parts of a building set are blocks a player builds with: as hard as their
/// block, and mined whole.
/// </summary>
public sealed class BlockFamilyTests
{
    public BlockFamilyTests() => TestContent.EnsureLoaded();

    private static BlockFamily Formations => CaveFormationGenerator.Family;

    private static IEnumerable<(BlockType Rock, BlockType Part)> Parts() =>
        from rock in Formations.Rocks
        from part in Enum.GetValues<FormationPart>()
        from id in new[] { CaveFormationGenerator.HangingPart(rock, part), CaveFormationGenerator.StandingPart(rock, part) }
        select (BlockType.ById[rock]!, BlockType.ById[id]!);

    [Fact]
    public void EveryPartWearsItsRocksOwnTile()
    {
        foreach (var (rock, part) in Parts())
        {
            var tiles = part.BakedModel!.Quads.Select(q => q.Tile).Distinct().ToArray();
            Assert.Equal([rock.FaceTiles.Distinct().Single()], tiles);
        }
    }

    [Fact]
    public void EveryPartSoundsDigsAndDropsLikeItsRockAndIsSofter()
    {
        foreach (var (rock, part) in Parts())
        {
            Assert.Equal(rock.Sfx, part.Sfx);
            Assert.Equal(rock.RequiresTool, part.RequiresTool);
            Assert.Equal(rock.MiningTools, part.MiningTools);
            Assert.True(part.Hardness < rock.Hardness, $"{part.Name} is no softer than {rock.Name}");
            Assert.Equal(Drops(rock), Drops(part));
        }
    }

    [Fact]
    public void EveryRocksPartsKeepTheirShapeAndSupport()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        foreach (var rock in Formations.Rocks)
        foreach (var part in Enum.GetValues<FormationPart>())
        {
            var hanging = BlockType.ById[CaveFormationGenerator.HangingPart(rock, part)]!;
            var reference = BlockType.ById[CaveFormationGenerator.HangingPart(stone, part)]!;
            Assert.Equal(reference.Hitboxes, hanging.Hitboxes);
            Assert.True(hanging.SupportAbove);
            Assert.True(hanging.NeedsSupport);
            Assert.Equal(reference.SupportKin, hanging.SupportKin);
            Assert.True(BlockSupport.CanHold(hanging.Id, rock, 0));
        }
    }

    [Fact]
    public void PlainStonesPartsKeepTheNamesOlderWorldsSaved()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        Assert.Equal("stalactite", BlockType.ById[CaveFormationGenerator.HangingPart(stone, FormationPart.Tip)]!.Name);
        Assert.Equal("stalagmite", BlockType.ById[CaveFormationGenerator.StandingPart(stone, FormationPart.Tip)]!.Name);
        foreach (var rock in new[] { "sandstone", "frost_stone" })
            Assert.Equal(rock + "_stalactite",
                BlockType.ById[CaveFormationGenerator.HangingPart(ContentRegistry.RequireBlock(rock).Id, FormationPart.Tip)]!.Name);
    }

    [Fact]
    public void ABuildingSetsPartsAreTheirBlockInAnotherShapeAndGiveThemselvesBack()
    {
        var set = ContentRegistry.BlockFamilies["sky_building"];
        Assert.NotEmpty(set.Rocks);
        foreach (var id in set.Rocks)
        {
            var whole = BlockType.ById[id]!;
            var parts = new[] { "slab", "stairs", "wall" }
                .Where(key => set.TryGetPart(id, key, out _))
                .Select(key => { set.TryGetPart(id, key, out var part); return BlockType.ById[part]!; }).ToArray();
            Assert.NotEmpty(parts);
            foreach (var part in parts)
            {
                Assert.Equal(whole.FaceTiles.Distinct(), part.BakedModel!.Quads.Select(q => q.Tile).Distinct());
                Assert.Equal((whole.Sfx, whole.RequiresTool, whole.Hardness), (part.Sfx, part.RequiresTool, part.Hardness));
                Assert.Equal(whole.MiningTools, part.MiningTools);
                Assert.True(part.HasItem);
                Assert.Equal([part.Id], Drops(part));
                Assert.Contains(ContentRegistry.Recipes, r => r.ResultId == part.Id && r.Ingredients.Any(i => i.Accepts(id)));
            }
        }
    }

    // What mining a block yields with one fixed roll: its table's, else the block itself
    private static List<ushort> Drops(BlockType type)
    {
        var drops = new List<ushort>();
        if (type.LootTable is null) drops.Add(type.Id);
        else type.LootTable.Roll(new LootContext(0, -40, 0), drops, new Random(7));
        return drops;
    }
}
