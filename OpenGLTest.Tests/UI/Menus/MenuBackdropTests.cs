using System.Linq;
using System.Numerics;
using VoxelEngine.Saves;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus;

/// <summary>The main menu's backdrop: the drifting snapshot, its image work and which world's snapshot is shown.</summary>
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

    /// <summary>The loading screen shows the world being loaded, whichever was played last, and nothing for a world
    /// with no snapshot yet (a new one) or for no saved world at all (a server).</summary>
    [Fact]
    public void TheLoadingScreenShowsTheLoadedWorldsOwnSnapshot()
    {
        var old = new WorldInfo("old", "old", 1, 0, 100, 1, "dir-old");
        var newest = new WorldInfo("newest", "newest", 1, 0, 300, 1, "dir-newest");

        Assert.Equal(WorldBackdrop.PathFor(old), WorldBackdrop.Of(old, _ => true));
        Assert.NotEqual(WorldBackdrop.Of(newest, _ => true), WorldBackdrop.Of(old, _ => true));
        Assert.Null(WorldBackdrop.Of(old, _ => false));
        Assert.Null(WorldBackdrop.Of(null, _ => true));
    }

    // A picture of vertical stripes a few pixels wide: fine detail that any softening wears down
    private static (byte[] Pixels, int Width, int Height) Stripes(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        for (var c = 0; c < 4; c++)
            pixels[(y * width + x) * 4 + c] = c == 3 || x / 12 % 2 == 0 ? (byte)255 : (byte)0;
        return (pixels, width, height);
    }

    // How far apart the darkest and the brightest pixel in the middle of the picture are (away from the borders,
    // where a blur has nothing beyond the edge to mix in)
    private static int Contrast((byte[] Pixels, int Width, int Height) image)
    {
        var row = image.Height / 2 * image.Width * 4;
        var reds = Enumerable.Range(image.Width / 4, image.Width / 2).Select(x => (int)image.Pixels[row + x * 4]).ToArray();
        return reds.Max() - reds.Min();
    }

    /// <summary>A snapshot is kept sharp; the main menu softens it most and the loading screen only a little, so the
    /// loading picture is the clearer of the two.</summary>
    [Fact]
    public void TheLoadingPictureIsClearerThanTheMenus()
    {
        var frame = Stripes(LoadingMosaicConfig.SnapshotWidth * 2, 64);
        var saved = BackdropImage.ForSaving(frame.Pixels, frame.Width, frame.Height);
        Assert.True(saved.Width <= LoadingMosaicConfig.SnapshotWidth);
        Assert.False(BackdropImage.IsPreSoftened(saved.Width));

        var menu = BackdropImage.ForMenu(saved.Pixels, saved.Width, saved.Height);
        var loading = BackdropImage.ForLoading(saved.Pixels, saved.Width, saved.Height);
        Assert.True(menu.Width <= LoadingMosaicConfig.MenuWidth);
        Assert.Equal(saved.Width, loading.Width);
        Assert.True(Contrast(loading) < Contrast(saved));
        Assert.True(Contrast(menu) < Contrast(loading));
    }

    /// <summary>A snapshot saved before they were kept sharp is small and already blurred: both screens show it as it
    /// is rather than blurring it a second time.</summary>
    [Fact]
    public void AnOlderSoftSnapshotIsShownAsItIs()
    {
        var old = Stripes(LoadingMosaicConfig.MenuWidth, 32);

        Assert.Same(old.Pixels, BackdropImage.ForMenu(old.Pixels, old.Width, old.Height).Pixels);
        Assert.Same(old.Pixels, BackdropImage.ForLoading(old.Pixels, old.Width, old.Height).Pixels);
    }
}
