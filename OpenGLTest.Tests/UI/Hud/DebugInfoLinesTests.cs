using System.Numerics;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

public class DebugInfoLinesTests
{
    [Theory]
    [InlineData(-90f, "N")]
    [InlineData(0f, "E")]
    [InlineData(90f, "S")]
    [InlineData(180f, "W")]
    [InlineData(-45f, "NE")]
    [InlineData(-92f, "N")]
    public void CardinalFollowsTheCompassHeading(float yaw, string expected) =>
        Assert.Equal(expected, DebugInfoLines.Cardinal(yaw));

    [Fact]
    public void NegativeCoordinatesSplitIntoTheFlooredChunkAndAPositiveLocalCell()
    {
        var lines = DebugInfoLines.Build(new Vector3(-1.5f, 3f, 17f), 0f, 0f, "Forest", (15f, 0f));
        Assert.Contains("chunk -1 0 1", lines[2]);
        Assert.Contains("local 14 3 1", lines[2]);
    }

    [Fact]
    public void UnknownBiomeAndLightReadAsDash()
    {
        var lines = DebugInfoLines.Build(Vector3.Zero, 0f, 0f, null, null);
        Assert.Equal("biome -", lines[0]);
        Assert.Equal("light -", lines[1]);
    }
}
