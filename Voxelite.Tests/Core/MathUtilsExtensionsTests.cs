using Xunit;

namespace VoxelEngine.Tests.Core;

public sealed class MathUtilsExtensionsTests
{
    [Theory]
    [InlineData(0, 16, 0)]
    [InlineData(15, 16, 0)]
    [InlineData(16, 16, 1)]
    [InlineData(-1, 16, -1)]
    [InlineData(-16, 16, -1)]
    [InlineData(-17, 16, -2)]
    public void FloorDivRoundsTowardNegativeInfinity(int a, int b, int expected) =>
        Assert.Equal(expected, MathUtils.FloorDiv(a, b));

    [Theory]
    [InlineData(0, 16, 0)]
    [InlineData(15, 16, 15)]
    [InlineData(16, 16, 0)]
    [InlineData(-1, 16, 15)]
    [InlineData(-17, 16, 15)]
    public void ModStaysPositive(int a, int b, int expected) =>
        Assert.Equal(expected, MathUtils.Mod(a, b));
}
