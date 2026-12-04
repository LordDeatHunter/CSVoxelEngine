using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// A hanging lantern's chain climbs up into the cell it hangs from until it meets that block's lowest face
/// (<see cref="HangingReach"/>): nowhere under a full block, through the gap under a beam lying across its cell, and
/// never past the block's bottom face when the beam stands on end.
/// </summary>
public sealed class HangingReachTests
{
    private readonly ushort _beam;
    private readonly ushort _stone;
    private readonly BlockType _lantern;

    public HangingReachTests()
    {
        TestContent.EnsureLoaded();
        _beam = ContentRegistry.RequireBlock("oak_support_beam").Id;
        _stone = ContentRegistry.RequireBlock("stone").Id;
        _lantern = BlockType.ById[ContentRegistry.RequireBlock("lantern").Id]!;
    }

    [Fact]
    public void AFullBlockLeavesNoGapAndABeamLyingAcrossItsCellLeavesTheSpaceUnderIt()
    {
        Assert.Equal(0f, HangingReach.GapAbove(_stone, 0));
        Assert.Equal(0f, HangingReach.GapAbove(_beam, Placement.UprightHollow));

        foreach (byte facing in new byte[] { 0, 1, 2, 3 })
        {
            BeamShape.BodyBox(BeamShape.AxisOf(facing), out var min, out _);
            var gap = HangingReach.GapAbove(_beam, facing);
            Assert.Equal(min.Y, gap);
            Assert.InRange(gap, 0.01f, 0.99f);
        }
    }

    [Fact]
    public void TheChainReachesFromTheCellTopUpToTheBlocksLowestFace()
    {
        var quads = _lantern.BakedModel!.Quads;
        var top = quads.Max(q => q.Positions.Max(p => p.Y));
        var gap = HangingReach.GapAbove(_beam, 0);

        var extended = HangingReach.ExtendChain(quads, gap);

        Assert.Equal(quads, extended.Take(quads.Length));
        var added = extended.Skip(quads.Length).ToArray();
        Assert.NotEmpty(added);
        Assert.Equal(top + gap, added.Max(q => q.Positions.Max(p => p.Y)), 4);
        Assert.Equal(top, added.Min(q => q.Positions.Min(p => p.Y)), 4);
        Assert.All(added, q => Assert.True(q.Face < 4, "only the chain's sides extend, never a lid or a cage"));
        Assert.Equal(quads, HangingReach.ExtendChain(quads, 0f));
    }
}
