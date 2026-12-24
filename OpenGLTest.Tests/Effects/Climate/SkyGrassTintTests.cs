using System;
using System.Collections.Generic;
using VoxelEngine.Effects.Climate;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Effects.Climate;

/// <summary>
/// The sky grass's tint (<see cref="BiomeTintPalette.Sky"/>): the sky frost weight behind it has no step anywhere, the
/// line where the sky biome changes included; the tint field is continuous across chunk borders in the band where it
/// changes; and deep in each biome it is exactly that biome's pure color, which the gain can reach.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyGrassTintTests
{
    // A walk along the x axis long enough to cross the sky biome border several times (regions about 700 blocks across)
    private const int WalkFrom = -6000;
    private const int WalkTo = 6000;

    public SkyGrassTintTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void TheSkyFrostWeightHasNoStepNotEvenWhereTheBiomeChanges()
    {
        var crossings = 0;
        var previous = SkyBiomeField.FrostWeight(WalkFrom, 0f);
        var previousBiome = SkyBiomeField.At(WalkFrom, 0f);
        for (var x = WalkFrom + 1; x <= WalkTo; x++)
        {
            var weight = SkyBiomeField.FrostWeight(x, 0f);
            Assert.True(MathF.Abs(weight - previous) < 0.08f, $"the weight steps from {previous} to {weight} at x {x}");
            var biome = SkyBiomeField.At(x, 0f);
            if (biome != previousBiome)
            {
                crossings++;
                Assert.InRange(weight, 0.4f, 0.6f);
            }

            previous = weight;
            previousBiome = biome;
        }

        Assert.True(crossings >= 2, $"the walk crossed the sky biome border {crossings} times");
    }

    [Fact]
    public void TheSkyTintIsContinuousAcrossChunkBordersWhereItChanges()
    {
        var checkedBorders = 0;
        foreach (var (cx, cz) in BandChunkColumns(6))
        foreach (var t in new[] { 0f, 5f, 16f })
        {
            var here = BiomeTint.FieldFor(BiomeTintPalette.Sky, cx, cz);
            Assert.Equal(here.Sample(16f, t), BiomeTint.FieldFor(BiomeTintPalette.Sky, cx + 1, cz).Sample(0f, t));
            Assert.Equal(here.Sample(t, 16f), BiomeTint.FieldFor(BiomeTintPalette.Sky, cx, cz + 1).Sample(t, 0f));
            Assert.NotEqual(here.C00, here.C11);
            checkedBorders++;
        }

        Assert.True(checkedBorders > 0);
    }

    [Fact]
    public void DeepInEachBiomeTheSkyTintIsThatBiomesPureColor()
    {
        var meadow = BiomeTint.VertexTint(SurfaceShadingConfig.SkyGrassColorMeadow);
        var frost = BiomeTint.VertexTint(SurfaceShadingConfig.SkyGrassColorFrost);
        bool sawMeadow = false, sawFrost = false;
        for (var cx = WalkFrom >> Chunk.SizeShift; cx <= WalkTo >> Chunk.SizeShift && !(sawMeadow && sawFrost); cx += 3)
        {
            var corner = SkyBiomeField.FrostWeight(cx << Chunk.SizeShift, 0f);
            if (corner is > 0f and < 1f) continue;
            var tint = BiomeTint.LatticeTint(BiomeTintPalette.Sky, cx, 0);
            Assert.Equal(corner == 0f ? meadow : frost, tint);
            if (corner == 0f) sawMeadow = true;
            else sawFrost = true;
        }

        Assert.True(sawMeadow && sawFrost);

        // Both pure colors lie under the ceiling the gain reaches against the gray tiles, so the shader lands on them
        var ceiling = ColorSpace.SrgbToLinear(SurfaceShadingConfig.BiomeTintTextureGray) * BiomeTint.Gain;
        foreach (var color in new[] { SurfaceShadingConfig.SkyGrassColorMeadow, SurfaceShadingConfig.SkyGrassColorFrost })
        {
            var needed = ColorSpace.SrgbToLinear(color) / ceiling;
            Assert.True(needed.X <= 1f && needed.Y <= 1f && needed.Z <= 1f, $"{color * 255f} is past the gain's reach");
        }
    }

    // Chunk columns along the walk whose four corners all lie strictly inside the blend
    private static List<(int X, int Z)> BandChunkColumns(int count)
    {
        var found = new List<(int, int)>();
        for (var cx = WalkFrom >> Chunk.SizeShift; cx <= WalkTo >> Chunk.SizeShift && found.Count < count; cx++)
        {
            var inBand = true;
            foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
            {
                var w = SkyBiomeField.FrostWeight((cx + dx) << Chunk.SizeShift, dz << Chunk.SizeShift);
                inBand &= w is > 0.05f and < 0.95f;
            }

            if (inBand) found.Add((cx, 0));
        }

        Assert.True(found.Count == count, $"only {found.Count} chunk columns inside the blend");
        return found;
    }
}
