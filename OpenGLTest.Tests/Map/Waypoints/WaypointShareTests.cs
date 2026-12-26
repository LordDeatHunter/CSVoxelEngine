using VoxelEngine.Map.Waypoints;
using VoxelEngine.Simulation.Waystones;
using Xunit;

namespace VoxelEngine.Tests.Map.Waypoints;

/// <summary>What another player's waypoint may hold (<see cref="WaypointShare.TryClean"/>).</summary>
public sealed class WaypointShareTests
{
    [Fact]
    public void ANameIsCutToLengthAndKeepsOnlyWhatPrints()
    {
        Assert.True(WaypointShare.TryClean(" My\n  \u0007base\u00e9 " + new string('x', 500), 0, 1, 2, 3, out var share));

        Assert.StartsWith("My base x", share.Name);
        Assert.True(share.Name.Length <= WaystoneNames.MaxLength);
        Assert.Equal((1, 2, 3), (share.X, share.Y, share.Z));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\n ")]
    [InlineData("\u4f60\u597d")]
    public void ANameWithNothingToPrintNamesNoWaypoint(string? name) =>
        Assert.False(WaypointShare.TryClean(name, 0, 1, 2, 3, out _));

    [Fact]
    public void AColorOutsideThePaletteIsRefused()
    {
        Assert.True(WaypointShare.TryClean("Home", WaypointPalette.Count - 1, 0, 0, 0, out _));
        Assert.False(WaypointShare.TryClean("Home", WaypointPalette.Count, 0, 0, 0, out _));
        Assert.False(WaypointShare.TryClean("Home", -1, 0, 0, 0, out _));
    }

    [Theory]
    [InlineData(WaypointConfig.MaxCoordinate, 0, -WaypointConfig.MaxCoordinate, true)]
    [InlineData(WaypointConfig.MaxCoordinate + 1, 0, 0, false)]
    [InlineData(0, 0, -WaypointConfig.MaxCoordinate - 1, false)]
    [InlineData(0, WaypointConfig.MaxHeight + 1, 0, false)]
    [InlineData(int.MinValue, 0, 0, false)]
    [InlineData(0, int.MinValue, 0, false)]
    public void ABlockOutOfBoundsIsRefused(int x, int y, int z, bool allowed) =>
        Assert.Equal(allowed, WaypointShare.TryClean("Home", 0, x, y, z, out _));
}
