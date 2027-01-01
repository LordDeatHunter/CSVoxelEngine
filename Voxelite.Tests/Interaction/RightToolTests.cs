using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>A tool helps only on what it is made for (docs/agents/content-blocks-items.md, "Mining").</summary>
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
