using System.IO;
using System.Numerics;
using StbImageSharp;
using VoxelEngine.Content;
using VoxelEngine.Effects.Surfaces;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The lava patches (<see cref="LavaPatches"/>, the twin of test-fragment.glsl's <c>LavaLookup</c>): whole plates
/// cool or heat and whole rocks sink by the place in the lake, steered by the key in the lava tile's alpha.
/// </summary>
public sealed class LavaPatchesTests
{
    public LavaPatchesTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AnEvenLakeChangesNothingAndVeinsAndRocksNeverChangeColor()
    {
        for (var key = 0; key <= 255; key++)
        {
            Assert.Equal(0, LavaPatches.Step(key, 0.5f));
            if (key == LavaPatches.Vein || LavaPatches.IsRock(key) || !LavaPatches.IsKey(key))
                Assert.True(LavaPatches.Step(key, 0f) == 0 && LavaPatches.Step(key, 1f) == 0);
        }
    }

    [Fact]
    public void BrightPlatesOnlyCoolDarkOnesOnlyHeatAndMoreOfThemTheFurtherFromEven()
    {
        int Moved(int first, float heat)
        {
            var count = 0;
            for (var rank = 0; rank <= LavaPatches.PlateSteps; rank++)
                if (LavaPatches.Step(first + rank, heat) != 0) count++;
            return count;
        }

        var previousCooled = 0;
        var previousHeated = 0;
        for (var away = 0f; away <= 0.5f; away += 0.05f)
        {
            for (var rank = 0; rank <= LavaPatches.PlateSteps; rank++)
            {
                Assert.True(LavaPatches.Step(LavaPatches.Bright + rank, 0.5f - away) <= 0);
                Assert.Equal(0, LavaPatches.Step(LavaPatches.Bright + rank, 0.5f + away));
                Assert.True(LavaPatches.Step(LavaPatches.Dark + rank, 0.5f + away) >= 0);
                Assert.Equal(0, LavaPatches.Step(LavaPatches.Dark + rank, 0.5f - away));
            }
            var cooled = Moved(LavaPatches.Bright, 0.5f - away);
            var heated = Moved(LavaPatches.Dark, 0.5f + away);
            Assert.True(cooled >= previousCooled && heated >= previousHeated);
            (previousCooled, previousHeated) = (cooled, heated);
        }
        // Even the coolest and the hottest patch keep some plates of the other kind: the look stays the lava's
        Assert.InRange(previousCooled, 1, LavaPatches.PlateSteps);
        Assert.InRange(previousHeated, 1, LavaPatches.PlateSteps);
    }

    [Fact]
    public void ThePatchesAreBroadAndSomeRocksFloatEverywhere()
    {
        var bare = false;
        var cool = false;
        var hot = false;
        for (var x = -200; x < 200; x += 3)
        for (var z = -200; z < 200; z += 3)
        {
            var p = new Vector2(x, z);
            var heat = LavaPatches.Heat(p);
            Assert.InRange(heat, 0f, 1f);
            // One texel on, the lake is as hot as here: a patch is many blocks wide
            Assert.True(System.Math.Abs(LavaPatches.Heat(p + new Vector2(1f / 32f, 0f)) - heat) < 0.02f);
            var share = LavaPatches.RockShare(p);
            Assert.True(LavaPatches.RockFloats(LavaPatches.Rock, share));
            bare |= !LavaPatches.RockFloats(LavaPatches.Rock + LavaPatches.RockSteps, share);
            cool |= heat < 0.3f;
            hot |= heat > 0.7f;
        }
        Assert.True(bare && cool && hot);
    }

    [Fact]
    public void EveryLavaTexelCarriesAKeyAndTheCrustIsRock()
    {
        var sheet = TextureSheetRegistry.TryGet("lava");
        Assert.NotNull(sheet);
        using var stream = File.OpenRead(Path.Combine(TestContent.FindAssetsRoot(), "textures", "blocks", "lava.png"));
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var cell = image.Width / sheet.Cols;
        var rocks = 0;
        for (var frame = 0; frame < sheet.Frames; frame++)
        for (var y = 0; y < cell; y++)
        for (var x = 0; x < cell; x++)
        {
            var at = (((frame / sheet.Cols) * cell + y) * image.Width + (frame % sheet.Cols) * cell + x) * 4;
            var key = image.Data[at + 3];
            Assert.True(LavaPatches.IsKey(key), $"frame {frame} ({x}, {y}) has key {key}");
            var stored = new Vector3(image.Data[at], image.Data[at + 1], image.Data[at + 2]) / 255f;
            if (LavaGlow.Molten(stored) > 0f) continue;
            // Crust: it can only sink as a whole rock
            Assert.True(LavaPatches.IsRock(key), $"frame {frame} ({x}, {y}) is crust with key {key}");
            rocks++;
        }
        Assert.True(rocks > 0);
    }
}
