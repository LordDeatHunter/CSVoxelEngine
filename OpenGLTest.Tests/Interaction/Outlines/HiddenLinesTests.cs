using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.Interaction.Outlines;
using Xunit;

namespace VoxelEngine.Tests.Interaction.Outlines;

/// <summary>Only the lines of a previewed outline that would show with the object standing there are kept.</summary>
public sealed class HiddenLinesTests
{
    private static List<HitboxUnionEdges.Segment> Seen(Vector3 eye, params BlockHitbox[] boxes)
    {
        List<HitboxUnionEdges.Segment> lines = [], visible = [];
        OutlineShape.Of(boxes).Build(0.01f, lines);
        HiddenLines.Remove(lines, boxes, eye, visible);
        return visible;
    }

    private static float Length(IEnumerable<HitboxUnionEdges.Segment> lines) => lines.Sum(l => Vector3.Distance(l.From, l.To));

    [Fact]
    public void ACubeSeenOverACornerLosesTheThreeEdgesOfItsFarCorner()
    {
        var seen = Seen(new Vector3(4f, 3f, 5f), BlockHitbox.FullCube);
        // All but a sliver of the far edges is gone, and none of the others lost more
        Assert.InRange(Length(seen), 8.9f, 9.3f);
        Assert.DoesNotContain(seen, l => Vector3.Distance((l.From + l.To) * 0.5f, Vector3.Zero) < 0.6f && Vector3.Distance(l.From, l.To) > 0.1f);
    }

    [Fact]
    public void ALinePartlyBehindABoxKeepsWhatStandsOutBesideIt()
    {
        // A box behind a smaller one, seen straight on: its near face's bottom line is cut where the small one stands
        var line = new HitboxUnionEdges.Segment(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f));
        var small = new BlockHitbox(new Vector3(-0.25f, -0.25f, 1f), new Vector3(0.25f, 0.25f, 1.5f));
        List<HitboxUnionEdges.Segment> visible = [];
        HiddenLines.Remove([line], [small], new Vector3(0f, 0f, 3f), visible);
        Assert.Equal(2, visible.Count);
        // The shadow of its nearer face, twice as far from the eye as that face is: half a unit across, doubled
        Assert.Equal(1f, Length(visible), 3);
        Assert.All(visible, v => Assert.True(v.To.X <= -0.499f || v.From.X >= 0.499f));
    }

    [Fact]
    public void ABoxBehindTheLineOrRoundTheEyeHidesNothing()
    {
        var line = new HitboxUnionEdges.Segment(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f));
        var eye = new Vector3(0f, 0f, 3f);
        foreach (var box in new[]
                 {
                     new BlockHitbox(new Vector3(-1f, -1f, -2f), new Vector3(1f, 1f, -1f)),
                     new BlockHitbox(new Vector3(-0.5f, -0.5f, 2.5f), new Vector3(0.5f, 0.5f, 3.5f)),
                     new BlockHitbox(new Vector3(-1f, 2f, 1f), new Vector3(1f, 3f, 2f)),
                 })
        {
            List<HitboxUnionEdges.Segment> visible = [];
            HiddenLines.Remove([line], [box], eye, visible);
            Assert.Equal([line], visible);
        }
    }
}
