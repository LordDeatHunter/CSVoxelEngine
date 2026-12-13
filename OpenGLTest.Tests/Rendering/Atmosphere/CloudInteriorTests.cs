using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Rendering.Atmosphere;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Atmosphere;

/// <summary>
/// The view from inside the drawn cloud layer (<see cref="CloudInterior"/>): the eye counts as inside only within a
/// drawn cloud's volume, ever deeper toward its middle, and the in-cloud amount fades rather than pops.
/// </summary>
public sealed class CloudInteriorTests
{
    // A small test grid: the field size is fixed, so each of its cells is a wide square.
    private const int Cells = 8;
    private static float CellBlocks => SkyConfig.CloudFieldSize / Cells;
    private static readonly Vector2 Drift = new(37f, 1500f);

    /// <summary>A grid with the given levels at the given cells and open sky everywhere else.</summary>
    private static byte[] Grid(params (int X, int Z, int Level)[] cells)
    {
        var levels = new byte[Cells, Cells];
        foreach (var (x, z, level) in cells) levels[x, z] = (byte)level;
        return CloudField.BuildShadowCoverage(levels, SkyConfig.CloudMaxLevels);
    }

    /// <summary>A world point at (fx, fz) cells into the field and height y, under the test drift.</summary>
    private static Vector3 At(float fx, float y, float fz) => new(fx * CellBlocks + Drift.X, y, fz * CellBlocks + Drift.Y);

    private static float Depth(byte[] grid, Vector3 eye) => CloudInterior.Depth(grid, Cells, eye, Drift);

    private static float MidHeight(int level) => 0.5f * (CloudField.LevelY(0) + CloudField.LevelY(level));

    [Fact]
    public void TheMiddleOfADrawnCloudIsFullyInside()
    {
        var max = SkyConfig.CloudMaxLevels;
        var grid = Grid((3, 3, max), (2, 3, max), (4, 3, max), (3, 2, max), (3, 4, max),
            (2, 2, max), (4, 4, max), (2, 4, max), (4, 2, max));
        var depth = Depth(grid, At(3.5f, MidHeight(max), 3.5f));
        Assert.Equal(1f, CloudInterior.Target(depth, SkyConfig.CloudOpacity), 3);
    }

    [Fact]
    public void AGapAtCloudHeightIsNotInside()
    {
        var grid = Grid((3, 3, SkyConfig.CloudMaxLevels));
        Assert.Equal(0f, Depth(grid, At(5.5f, MidHeight(1), 5.5f)));
    }

    [Fact]
    public void OnlyACellTallEnoughHoldsTheEye()
    {
        var grid = Grid((2, 2, 1), (5, 5, 2));
        // Between the first and the second layer top: over the one-layer cell, over the two-layer one
        var y = 0.5f * (CloudField.LevelY(1) + CloudField.LevelY(2));
        Assert.Equal(0f, Depth(grid, At(2.5f, y, 2.5f)));
        Assert.True(Depth(grid, At(5.5f, y, 5.5f)) > 0f);
    }

    [Fact]
    public void AboveAndBelowTheVolumeIsOutside()
    {
        var grid = Grid((3, 3, SkyConfig.CloudMaxLevels));
        Assert.Equal(0f, Depth(grid, At(3.5f, CloudField.LevelY(0) - 0.01f, 3.5f)));
        Assert.Equal(0f, Depth(grid, At(3.5f, CloudField.LevelY(SkyConfig.CloudMaxLevels) + 0.01f, 3.5f)));
    }

    [Fact]
    public void TheEyeIsInsideTheDrawnPaddingNotJustTheNominalLayer()
    {
        // The drawn floor sits below CloudHeight, so an eye exactly at CloudHeight under a cloud is already in it
        var grid = Grid((3, 3, 1));
        Assert.True(Depth(grid, At(3.5f, SkyConfig.CloudHeight, 3.5f)) > 0f);
    }

    [Fact]
    public void DepthGrowsSmoothlyFromASideFaceInward()
    {
        var max = SkyConfig.CloudMaxLevels;
        // A wide cloud whose west side faces open sky at cell x = 3
        var grid = Grid((3, 3, max), (4, 3, max), (3, 2, max), (4, 2, max), (3, 4, max), (4, 4, max));
        var y = MidHeight(max);
        const float step = 0.05f;
        var previous = Depth(grid, At(3f - step / CellBlocks, y, 3.5f));
        Assert.Equal(0f, previous);
        for (var blocks = 0f; blocks <= 6f; blocks += step)
        {
            var depth = Depth(grid, At(3f + blocks / CellBlocks, y, 3.5f));
            Assert.True(depth >= previous - 1e-3f, $"depth fell from {previous} to {depth} at {blocks} blocks in");
            Assert.True(depth - previous <= step + 1e-3f, $"depth jumped from {previous} to {depth} at {blocks} blocks in");
            previous = depth;
        }
    }

    [Fact]
    public void TheFieldRepeatsForTheEyeLikeForTheDrawnCopies()
    {
        var grid = Grid((3, 3, SkyConfig.CloudMaxLevels));
        var eye = At(3.5f, MidHeight(SkyConfig.CloudMaxLevels), 3.5f);
        var field = SkyConfig.CloudFieldSize;
        Assert.Equal(Depth(grid, eye), Depth(grid, eye + new Vector3(-2f * field, 0f, 3f * field)), 4);
    }

    [Fact]
    public void TheAmountRampsFromZeroAtTheFaceToFullAndGoesWithTheClouds()
    {
        Assert.Equal(0f, CloudInterior.Target(0f, SkyConfig.CloudOpacity));
        var half = CloudInterior.Target(0.5f * SkyConfig.CloudMistFullDepthBlocks, SkyConfig.CloudOpacity);
        Assert.InRange(half, 0.01f, 0.99f);
        Assert.Equal(1f, CloudInterior.Target(SkyConfig.CloudMistFullDepthBlocks * 4f, SkyConfig.CloudOpacity));
        // Clouds turned off leave nothing to be inside of
        Assert.Equal(0f, CloudInterior.Target(SkyConfig.CloudMistFullDepthBlocks * 4f, 0f));
    }

    [Fact]
    public void TheAmountEasesTowardItsTargetWithoutPoppingOrOvershooting()
    {
        const float dt = 1f / 60f;
        var amount = 0f;
        var first = CloudInterior.Ease(amount, 1f, dt);
        Assert.InRange(first, 1e-4f, 0.5f);
        for (var i = 0; i < 600; i++)
        {
            var next = CloudInterior.Ease(amount, 1f, dt);
            Assert.True(next >= amount && next <= 1f);
            amount = next;
        }

        Assert.True(amount > 0.99f);
        var leaving = CloudInterior.Ease(amount, 0f, dt);
        Assert.InRange(leaving, 0.5f, amount);
    }

    [Fact]
    public void TheVeilThickensWithTheAmountAndFollowsTheCloudLight()
    {
        var sun = new Vector3(1f, 0.95f, 0.85f);
        var ambient = new Vector3(0.42f, 0.45f, 0.52f);
        Assert.False(CloudInterior.Veil(0f, sun, 1.25f, ambient).Visible);

        var thin = CloudInterior.Veil(0.2f, sun, 1.25f, ambient);
        var thick = CloudInterior.Veil(1f, sun, 1.25f, ambient);
        Assert.True(thin.Visible);
        Assert.True(thick.Density > thin.Density);
        Assert.True(Mist.VeilAmount(10f, thick) > Mist.VeilAmount(10f, thin));

        var night = CloudInterior.Veil(1f, sun, 0.05f, new Vector3(0.06f, 0.07f, 0.11f));
        Assert.True(night.Color.Length() < thick.Color.Length(), "a cloud at night is darker inside than by day");
    }

    [Fact]
    public void TheLayerIsGoneBeforeTheMistIsFullAndNeverPopsOnTheWay()
    {
        Assert.Equal(1f, CloudInterior.LayerVisibility(0f));
        Assert.Equal(0f, CloudInterior.LayerVisibility(1f));
        Assert.True(CloudInterior.LayerVisibility(0.9f) <= 0f, "no cloud geometry shows through a half-veiled view");
        var previous = 1f;
        for (var a = 0f; a <= 1f; a += 0.02f)
        {
            var v = CloudInterior.LayerVisibility(a);
            Assert.True(v <= previous + 1e-6f, "the layer only fades further the deeper the eye is");
            Assert.True(previous - v < 0.15f, "no pop between neighboring amounts");
            previous = v;
        }
    }

    [Fact]
    public void CloudSurfacesNextToTheEyeAreHiddenAndFadeInWithDistance()
    {
        Assert.Equal(0f, CloudInterior.NearVisibility(0f));
        Assert.Equal(1f, CloudInterior.NearVisibility(SkyConfig.CloudNearFadeBlocks));
        Assert.True(CloudInterior.NearVisibility(1f) < CloudInterior.NearVisibility(3f));
        Assert.True(CloudInterior.NearVisibility(1f) < 0.1f, "a face right beside the eye does not fill the view");
    }
}
