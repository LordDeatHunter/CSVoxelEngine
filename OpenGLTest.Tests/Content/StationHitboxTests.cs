using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// A station's outline and collision follow its model: whoever reshapes the model must reshape the block's
/// <c>hitbox</c> with it. Both ways round, no part of one stands more than a pixel off the other.
/// The round potter's table is not listed: square boxes stand in for its cut corners.
/// </summary>
public sealed class StationHitboxTests
{
    private const float Pixel = 1f / 16f + 1e-3f;

    public StationHitboxTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData("anvil")]
    [InlineData("faucet")]
    [InlineData("leather_table")]
    [InlineData("spell_table")]
    [InlineData("tanning_vat")]
    [InlineData("windcedar_drying_rack")]
    [InlineData("workbench")]
    [InlineData("workbench_side")]
    public void AStationsOutlineFollowsItsModel(string name)
    {
        var type = ContentRegistry.RequireBlock(name);
        var faces = type.BakedModel!.Quads.Select(q => new BlockHitbox(
            q.Positions.Aggregate(Vector3.Min), q.Positions.Aggregate(Vector3.Max))).ToArray();

        foreach (var box in type.Hitboxes)
            foreach (var corner in Corners(box))
                Assert.True(faces.Any(f => Distance(f, corner) <= Pixel), $"{name}: hitbox corner {corner * 16} is off the model");

        foreach (var corner in type.BakedModel.Quads.SelectMany(q => q.Positions))
            Assert.True(type.Hitboxes.Any(b => Distance(b, corner) <= Pixel), $"{name}: model corner {corner * 16} has no hitbox");
    }

    /// <summary>The height a work station lays its stack at is the top of its outline, so the stack neither floats nor
    /// sinks.</summary>
    [Fact]
    public void AWorkStationsSurfaceIsTheTopOfItsOutline()
    {
        foreach (var type in BlockType.ById)
            if (type?.WorkStation is { } station)
                Assert.Equal(type.Hitboxes.Max(b => b.Max.Y), station.SurfaceY, 0.002f);
    }

    private static Vector3[] Corners(BlockHitbox box) => [.. Enumerable.Range(0, 8).Select(i => new Vector3(
        (i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z))];

    private static float Distance(BlockHitbox box, Vector3 point) =>
        Vector3.Distance(point, Vector3.Clamp(point, box.Min, box.Max));
}
