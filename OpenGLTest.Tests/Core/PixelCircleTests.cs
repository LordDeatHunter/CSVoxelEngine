using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>The outline rule of <see cref="PixelCircle"/>, for every radius it serves.</summary>
public sealed class PixelCircleTests
{
    [Fact]
    public void EveryRadiusIsTheSameInAllOctantsAndItsRunsNeverGrowTowardTheDiagonal()
    {
        for (var radius = 0; radius <= PixelCircle.MaxRadius; radius++)
        {
            var r = radius;
            PixelRound.AssertRound((a, b) => PixelCircle.Contains(r, a, b), $"radius {r}");
        }
    }

    [Fact]
    public void ADiscReachesItsRadiusOnTheFourSidesAndEveryLargerOneCoversIt()
    {
        for (var radius = 0; radius < PixelCircle.MaxRadius; radius++)
        {
            Assert.True(PixelCircle.Contains(radius, radius, 0));
            Assert.False(PixelCircle.Contains(radius, radius + 1, 0));
            Assert.Equal(-1, PixelCircle.HalfWidth(radius, radius + 1));
            // Nested discs make rings with no hole and no overlap
            for (var row = 0; row <= radius; row++)
            {
                Assert.True(PixelCircle.HalfWidth(radius + 1, row) >= PixelCircle.HalfWidth(radius, row));
                Assert.True(PixelCircle.Contains(radius, PixelCircle.HalfWidth(radius, row), row));
            }
        }
    }
}
