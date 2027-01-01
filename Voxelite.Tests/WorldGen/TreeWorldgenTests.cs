using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>Rules of the worldgen tree front-end (<see cref="TreeGenerator"/>).</summary>
[Collection("Worldgen shape cache")]
public sealed class TreeWorldgenTests
{
    public TreeWorldgenTests() => TestContent.EnsureLoaded();

    [Fact]
    public void StampIsIndependentOfGenerationOrder()
    {
        var (cx, cz) = TreeWorldgenFixture.FindForestTreeColumn();
        var forward = TreeWorldgenFixture.Generate(cx, cz, reverse: false);
        TreeGenerator.ResetCaches();
        var backward = TreeWorldgenFixture.Generate(cx, cz, reverse: true);

        var woodIds = TreeWorldgenFixture.WoodIds();
        Assert.Contains(forward.Values, c => woodIds.Contains(c.Block));
        Assert.Equal(forward.Count, backward.Count);
        foreach (var (cell, value) in forward)
            Assert.True(backward[cell] == value,
                $"{cell}: {value} forward, {backward[cell]} backward");
    }

    [Fact]
    public void EveryStampedWoodCellCarriesAGraphState()
    {
        var (cx, cz) = TreeWorldgenFixture.FindForestTreeColumn();
        var cells = TreeWorldgenFixture.Generate(cx, cz, reverse: false);
        var woodIds = TreeWorldgenFixture.WoodIds();
        var leafIds = TreeWorldgenFixture.LeafIds();

        var wood = 0;
        var leaves = 0;
        foreach (var ((x, y, z), (block, state)) in cells)
        {
            if (leafIds.Contains(block))
            {
                Assert.True(LeafState.Hydration(state) >= 1, $"leaf at ({x}, {y}, {z}) has no hydration");
                leaves++;
                continue;
            }

            if (!woodIds.Contains(block)) continue;
            wood++;
            // Worldgen stamps no detached wood: every wood cell is a node of a grown tree
            Assert.False(WoodState.IsDetached(state), $"generated wood at ({x}, {y}, {z}) is detached");
            if (!WoodState.TryParentOffset(state, out var dx, out var dy, out var dz)) continue;
            if (!cells.TryGetValue((x + dx, y + dy, z + dz), out var parent)) continue;
            Assert.True(parent.Block == block,
                $"wood at ({x}, {y}, {z}) points at ({x + dx}, {y + dy}, {z + dz}), which holds {parent.Block}");
        }

        Assert.True(wood > 0, "no wood was stamped");
        Assert.True(leaves > 0, "no leaves were stamped");
    }
}
