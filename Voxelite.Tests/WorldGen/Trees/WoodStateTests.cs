using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

public sealed class WoodStateTests
{
    [Fact]
    public void RoundTripsEveryFieldCombination()
    {
        for (var thickness = 0; thickness <= WoodState.MaxThickness; thickness++)
        for (var parent = 0; parent <= WoodState.ParentMask; parent++)
        foreach (var shell in new[] { false, true })
        {
            var s = WoodState.Encode(thickness, parent, shell);
            Assert.Equal(thickness, WoodState.Thickness(s));
            Assert.Equal(parent, WoodState.Parent(s));
            Assert.Equal(shell, WoodState.IsShell(s));
            Assert.Equal(thickness + 1, WoodState.DiameterPx(s));
            // A detached cell may be a log lying on its side, whose axis rides in the thickness code but is still a whole cube
            var lying = parent == WoodState.ParentDetached
                && thickness is WoodState.LyingXThickness or WoodState.LyingZThickness;
            Assert.Equal(thickness == WoodState.MaxThickness || lying, WoodState.IsFullCube(s));
            Assert.Equal(parent == WoodState.ParentRoot, WoodState.IsRoot(s));
            Assert.Equal(parent == WoodState.ParentDetached, WoodState.IsDetached(s));
            Assert.Equal(!WoodState.IsRoot(s) && !WoodState.IsDetached(s), WoodState.HasParentCell(s));
        }
    }
}
