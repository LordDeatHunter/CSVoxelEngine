using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A tool helps only on what it is made for (docs/agents/content-blocks-items.md, "Mining"): on a block it is not a
/// right tool for, every item mines exactly like a bare hand, both its damage and its pace; a right tool is never slower
/// than the hand; and the server's clock reads the same numbers as the client's loop.
/// </summary>
public sealed class RightToolTests
{
    public RightToolTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BlockType> Breakable =>
        BlockType.Types.Values.Where(b => b is { Fluid: false, Unbreakable: false });

    // Every non-block item, plus a block held as an item: the candidates a player can swing
    private static List<Item> Held =>
    [
        .. ItemRegistry.All.Where(i => i is not BlockItem),
        ItemRegistry.TryGet(ContentRegistry.RequireBlock("dirt").Id)!,
    ];

    private static double Seconds(ushort block, Item? held) => BreakProgress.RequiredSeconds(
        Mining.HardnessOf(block, Mining.FullCubeState), Mining.BlockDamage(held, block), Mining.BlockHitGapSeconds(held, block, 1f));

    [Fact]
    public void AWrongToolMinesEveryBlockExactlyLikeTheBareHand()
    {
        var held = Held;
        foreach (var block in Breakable)
        foreach (var item in held.Where(i => !Mining.IsRightTool(i, block.Id)))
        {
            Assert.Equal(Mining.BlockDamage(null, block.Id), Mining.BlockDamage(item, block.Id));
            Assert.Equal(Mining.BlockHitGapSeconds(null, block.Id, 1f), Mining.BlockHitGapSeconds(item, block.Id, 1f));
            // A slowing factor slows a wrong tool exactly as it slows the hand
            Assert.Equal(Mining.BlockHitGapSeconds(null, block.Id, 0.5f), Mining.BlockHitGapSeconds(item, block.Id, 0.5f));
        }
    }

    [Fact]
    public void ARightToolIsNeverSlowerThanTheBareHand()
    {
        var held = Held;
        foreach (var block in Breakable)
        foreach (var item in held.Where(i => Mining.IsRightTool(i, block.Id)))
            Assert.True(Seconds(block.Id, item) <= Seconds(block.Id, null), $"{item.Name} on {block.Name}");
    }

    [Fact]
    public void TheHandAndItemsThatAreNoToolAreARightToolForNothing()
    {
        var food = ContentRegistry.RequireItem("bread");
        var dirtItem = ItemRegistry.TryGet(ContentRegistry.RequireBlock("dirt").Id);
        foreach (var block in Breakable)
        {
            Assert.False(Mining.IsRightTool(null, block.Id));
            Assert.False(Mining.IsRightTool(food, block.Id));
            Assert.False(Mining.IsRightTool(dirtItem, block.Id));
        }
    }

    [Theory]
    [InlineData("hit_wood")]
    [InlineData("hit_rock")]
    [InlineData("hit_metal")]
    public void EveryWoodRockAndMetalBlockHasARightToolSomeItemIs(string sound)
    {
        var held = Held;
        var blocks = Breakable.Where(b => b.Sfx == sound).ToList();
        Assert.NotEmpty(blocks);
        foreach (var block in blocks)
            Assert.True(held.Any(i => Mining.IsRightTool(i, block.Id)), $"{block.Name} has no right tool");
    }

    /// <summary>There is no shovel: every pickaxe digs loose ground faster than the hand, which still digs it, and every
    /// block a hoe tills or a sapling roots in counts as ground, as does whatever falls.</summary>
    [Fact]
    public void EveryPickaxeDigsLooseGroundFasterThanTheHand()
    {
        var ground = Breakable.Where(b => ContentRegistry.IsInTag("soil", b.Id) || b.Falls
            || b.Sfx is "hit_sand" or "hit_gravel" or "hit_snow").ToList();
        Assert.NotEmpty(ground);
        var picks = Held.Where(Mining.IsPickaxe).ToList();
        foreach (var block in ground)
        {
            Assert.True(Mining.CanMine(block.Id, null), $"{block.Name} by hand");
            foreach (var pick in picks)
            {
                Assert.True(Mining.IsRightTool(pick, block.Id), $"{pick.Name} on {block.Name}");
                Assert.True(Seconds(block.Id, pick) <= Seconds(block.Id, null), $"{pick.Name} on {block.Name}");
            }
            // A block softer than one punch is gone at once either way
            if (Seconds(block.Id, null) > 0)
                Assert.Contains(picks, pick => Seconds(block.Id, pick) < Seconds(block.Id, null));
        }
    }

    [Fact]
    public void AnAuthoredToolsTableNamesTheRightToolsWhateverTheHitSound()
    {
        foreach (var block in Breakable.Where(b => b.Tools is { Count: > 0 }))
            Assert.Equal(block.Tools!.Keys.OrderBy(k => k), block.MiningTools.OrderBy(k => k));
    }

    [Fact]
    public void ATierBelowTheBlocksHelpsWithoutAGateAndIsRefusedWithOne()
    {
        var held = Held;
        foreach (var block in Breakable.Where(b => b.Tools is { Count: > 0 }))
        foreach (var (tag, required) in block.Tools!)
        foreach (var item in held.Where(i => ContentRegistry.IsInTag(tag, i.Id) && Mining.Power(i) < required))
        {
            // Below the tier it is still the right kind of tool: its own numbers, not the hand's
            Assert.True(Mining.IsRightTool(item, block.Id), $"{item.Name} on {block.Name}");
            if (block.RequiresTool) Assert.False(Mining.CanMine(block.Id, item), $"{item.Name} passes {block.Name}'s gate");
        }
    }

    [Fact]
    public void AWrongToolsOwnNumbersWouldBeatTheHandOnSoil()
    {
        // The case the rule exists for: an axe's own damage breaks sand in one blow, the rule makes it dig like a fist
        var axe = ContentRegistry.RequireItem("bronze_axe");
        var sand = ContentRegistry.RequireBlock("sand").Id;
        Assert.False(Mining.IsRightTool(axe, sand));
        var own = BreakProgress.RequiredSeconds(Mining.HardnessOf(sand, 0), Mining.BlockDamage(axe), Mining.BlockHitGapSeconds(axe));
        Assert.True(own < Seconds(sand, null));
        Assert.Equal(Seconds(sand, null), Seconds(sand, axe));
    }

    [Fact]
    public void TheServersClockRefusesAWrongToolsBreakBeforeTheHandsTime()
    {
        const double slack = 0.1;
        var held = Held;
        foreach (var block in Breakable)
        {
            var hand = Seconds(block.Id, null);
            if (hand <= 2 * slack || double.IsInfinity(hand)) continue;
            var wrong = held.FirstOrDefault(i => !Mining.IsRightTool(i, block.Id) && Mining.CanMine(block.Id, i));
            if (wrong == null) continue;
            var progress = new BreakProgress();
            progress.Start(0, 0, 0, block.Id, Mining.FullCubeState, wrong, wrong.Id, 0, now: 0);
            Assert.Equal(BreakVerdict.TooFast,
                progress.Complete(0, 0, 0, block.Id, wrong.Id, 0, creative: false, now: hand - 2 * slack, slack));
            progress.Start(0, 0, 0, block.Id, Mining.FullCubeState, wrong, wrong.Id, 0, now: 0);
            Assert.Equal(BreakVerdict.Break, progress.Complete(0, 0, 0, block.Id, wrong.Id, 0, creative: false, now: hand, slack));
        }
    }
}
