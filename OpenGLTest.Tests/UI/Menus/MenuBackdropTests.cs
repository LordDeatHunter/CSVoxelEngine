using System.Linq;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>The main menu's backdrop: the drifting snapshot, the drawn sky, the snapshot's image work and which
/// world's snapshot is shown.</summary>
public sealed class MenuBackdropTests
{
    private static readonly Vector2[] Screens = [UiCanvas.ReferenceSize, new(2560f, 1080f), new(1920f, 1440f)];
    private static readonly Vector2[] Images = [new(480f, 270f), new(480f, 360f), new(320f, 400f)];

    [Fact]
    public void TheSnapshotCoversTheScreenAtEveryMoment()
    {
        foreach (var screen in Screens)
        foreach (var image in Images)
        for (var t = 0f; t < MenuBackdrop.DriftPeriodSeconds * 2f; t += 0.7f)
        {
            var cover = MenuBackdrop.Cover(screen, image, t);
            Assert.True(cover.Left <= 0f && cover.Top <= 0f, $"{screen} {image} {t}");
            Assert.True(cover.Right >= screen.X && cover.Bottom >= screen.Y, $"{screen} {image} {t}");
            Assert.Equal(image.X / image.Y, cover.Size.X / cover.Size.Y, 3);
        }
    }

    [Fact]
    public void TheSnapshotDriftsAndComesBack()
    {
        var screen = UiCanvas.ReferenceSize;
        var image = Images[0];
        Assert.NotEqual(MenuBackdrop.Cover(screen, image, 0f).Center,
            MenuBackdrop.Cover(screen, image, MenuBackdrop.DriftPeriodSeconds * 0.25f).Center);
        var start = MenuBackdrop.Cover(screen, image, 3f).Center;
        var back = MenuBackdrop.Cover(screen, image, 3f + MenuBackdrop.DriftPeriodSeconds).Center;
        Assert.True(Vector2.Distance(start, back) < 0.5f);
    }

    [Fact]
    public void CloudsStayInTheUpperSkyAndWrapAcrossTheScreen()
    {
        var screen = UiCanvas.ReferenceSize;
        for (var i = 0; i < MenuBackdrop.CloudCount; i++)
        {
            var width = MenuBackdrop.CloudSize(i).X;
            var seenLeft = false;
            var seenRight = false;
            for (var t = 0f; t < 2000f; t += 1f)
            {
                var at = MenuBackdrop.Cloud(i, screen, width, t);
                Assert.True(at.Y >= 0f && at.Y <= screen.Y * 0.5f);
                Assert.True(at.X >= -width && at.X <= screen.X);
                seenLeft |= at.X < screen.X * 0.25f;
                seenRight |= at.X > screen.X * 0.75f;
            }
            Assert.True(seenLeft && seenRight, $"cloud {i} never crosses");
        }
    }

    [Fact]
    public void TheFarRidgeStandsTallerAndHillsStepInWholeHalfSteps()
    {
        var screen = UiCanvas.ReferenceSize;
        var columns = (int)(screen.X / MenuBackdrop.HillStep);
        var far = Enumerable.Range(0, columns).Select(c => MenuBackdrop.HillHeight(0, c, screen)).ToArray();
        var near = Enumerable.Range(0, columns).Select(c => MenuBackdrop.HillHeight(1, c, screen)).ToArray();
        Assert.True(far.Max() > near.Max());
        Assert.All(far.Concat(near), h =>
        {
            Assert.True(h >= 0f && h < screen.Y * 0.5f);
            var steps = h / (MenuBackdrop.HillStep * 0.5f);
            Assert.Equal(steps, System.MathF.Round(steps), 3);
        });
    }

    [Fact]
    public void ShrinkingAveragesWholeBlocksAndLeavesASmallImageAlone()
    {
        // A 4x2 image of two 2x2 blocks: black and white
        var pixels = new byte[4 * 2 * 4];
        for (var y = 0; y < 2; y++)
        for (var x = 2; x < 4; x++)
        for (var c = 0; c < 4; c++)
            pixels[(y * 4 + x) * 4 + c] = 255;
        var (small, w, h) = BackdropImage.Shrink(pixels, 4, 2, maxWidth: 2);
        Assert.Equal((2, 1), (w, h));
        Assert.Equal(0, small[0]);
        Assert.Equal(255, small[4]);

        var (same, sw, sh) = BackdropImage.Shrink(pixels, 4, 2, maxWidth: 10);
        Assert.Same(pixels, same);
        Assert.Equal((4, 2), (sw, sh));
    }

    [Fact]
    public void BlurringKeepsAFlatImageFlatSoftensAnEdgeAndMakesItOpaque()
    {
        const int w = 12, h = 6;
        var flat = Enumerable.Repeat((byte)90, w * h * 4).ToArray();
        var blurredFlat = BackdropImage.Blur(flat, w, h, 2);
        for (var i = 0; i < blurredFlat.Length; i++)
            Assert.Equal(i % 4 == 3 ? 255 : 90, blurredFlat[i]);

        var edge = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        for (var x = w / 2; x < w; x++)
            edge[(y * w + x) * 4] = 255;
        var soft = BackdropImage.Blur(edge, w, h, 2);
        var justLeft = soft[(2 * w + w / 2 - 1) * 4];
        Assert.InRange(justLeft, 1, 254);
    }

    [Fact]
    public void TheMenuShowsTheMostRecentlyPlayedWorldThatHasASnapshot()
    {
        WorldInfo World(string name, long played) => new(name, name, 1, 0, played, 1, $"dir-{name}");
        var old = World("old", 100);
        var newer = World("newer", 200);
        var newest = World("newest", 300);
        var worlds = new[] { old, newest, newer };

        Assert.Equal(WorldBackdrop.PathFor(newest), WorldBackdrop.Latest(worlds, _ => true));
        Assert.Equal(WorldBackdrop.PathFor(newer),
            WorldBackdrop.Latest(worlds, p => p != WorldBackdrop.PathFor(newest)));
        Assert.Null(WorldBackdrop.Latest(worlds, _ => false));
    }
}
