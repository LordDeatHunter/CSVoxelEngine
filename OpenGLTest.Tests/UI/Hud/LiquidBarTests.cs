using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.UI.Hud;

/// <summary>
/// The HUD's liquid bars (<see cref="LiquidBar"/>, the packer of <c>ui-fragment.glsl</c>'s <c>uLiquid</c> mode): a
/// hot edge only on a partly filled bar, scroll offsets that stay inside their period however long the game has
/// run, a pulse within its depth, and a drain ghost that lingers after a spend but never behind a refill.
/// </summary>
public sealed class LiquidBarTests
{
    private static readonly Vector2 Size = new(400f, 12f);
    private static readonly Rgba Track = Rgba.Gray(0.05f, 0.6f);
    private static readonly LiquidBarStyle Style = new(new Rgba(20, 40, 160), new Rgba(90, 170, 255), 0.2f, 2f);

    [Fact]
    public void OnlyAPartlyFilledBarHasAHotEdge()
    {
        Assert.Equal(0f, LiquidBar.EdgeStrength(0f));
        Assert.Equal(0f, LiquidBar.EdgeStrength(1f));
        Assert.Equal(1f, LiquidBar.EdgeStrength(0.5f));
        // It fades in from either end rather than popping
        var nearFull = LiquidBar.EdgeStrength(1f - LiquidBarConfig.EdgeFadeShare * 0.5f);
        Assert.True(nearFull > 0f && nearFull < 1f, $"the edge read {nearFull} just under full");
    }

    [Fact]
    public void TheFlowOffsetsStayInsideTheirPeriods()
    {
        foreach (var time in new[] { 0f, 0.37f, 59.9f, 3600f, 250000f })
        {
            var inputs = LiquidBar.For(Style, Track, Size, 0.5f, 0.5f, time);
            Assert.InRange(inputs.Flow.X, 0f, LiquidBarConfig.NoisePeriodCells);
            Assert.InRange(inputs.Flow.Y, 0f, LiquidBarConfig.NoisePeriodCells);
            Assert.InRange(inputs.Flow.W, 0f, 1f);
            Assert.InRange(inputs.Motes.X, 0f, LiquidBarConfig.MotePeriodPixels);
            Assert.InRange(inputs.Flow.Z, 1f - Style.PulseDepth - 1e-4f, 1f + 1e-4f);
        }
    }

    [Fact]
    public void TheFillAndGhostEdgesStayOnTheBarWithTheGhostNeverShort()
    {
        var inputs = LiquidBar.For(Style, Track, Size, 1.4f, 0.2f, 1f);
        Assert.Equal(Size.X, inputs.Box.Z);
        Assert.Equal(Size.X, inputs.Box.W);

        inputs = LiquidBar.For(Style, Track, Size, 0.25f, 0.75f, 1f);
        Assert.Equal(0.25f * Size.X, inputs.Box.Z, 3);
        Assert.Equal(0.75f * Size.X, inputs.Box.W, 3);
    }

    [Fact]
    public void TheGhostLingersAfterASpendAndFollowsARefill()
    {
        // A spend: the fill drops at once, the ghost closes on it over time without passing it
        var ghost = LiquidBar.StepGhost(1f, 0.4f, 0.05f);
        Assert.True(ghost > 0.4f && ghost < 1f, $"the ghost read {ghost} right after a spend");
        var later = ghost;
        for (var i = 0; i < 400; i++)
            later = LiquidBar.StepGhost(later, 0.4f, 0.05f);
        Assert.True(later >= 0.4f && later < ghost);
        Assert.Equal(0.4f, later, 3);

        // A refill carries it along
        Assert.Equal(0.9f, LiquidBar.StepGhost(0.4f, 0.9f, 0.05f));
    }
}
