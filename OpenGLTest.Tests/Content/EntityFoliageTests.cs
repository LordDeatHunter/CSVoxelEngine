using System;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Entities;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>An entity file's <c>foliage</c>: painted leaves are drawn in the foliage color of the place the mob stands in,
/// and a paint or a group that cannot be is refused naming the file.</summary>
public sealed class EntityFoliageTests
{
    private static FoliagePaint? Parse(int[]? paint, params string[] parts)
    {
        var model = new BbmodelData();
        model.Parts["Crown"] = new BbmodelPart();
        return EntityLoader.ParseFoliage(new FoliageDefinition { Paint = paint, Parts = parts }, "x.json", model);
    }

    [Fact]
    public void PaintedLeavesTurnIntoThePlacesOwnColor()
    {
        var foliage = Parse([84, 138, 66], "Crown")!;
        var painted = BiomeTint.VertexTint(foliage.Srgb);
        Assert.True(Vector3.Distance(Vector3.One, foliage.FactorFor(painted)) < 1e-5f, "where it is that green already, nothing changes");

        var elsewhere = BiomeTint.VertexTint(BiomeTint.PaletteSrgb(BiomeTintPalette.Foliage, 0.1f, 0.9f));
        Assert.True(Vector3.Distance(elsewhere, painted * foliage.FactorFor(elsewhere)) < 1e-5f);
    }

    [Fact]
    public void AnEntityWithoutFoliageHasNone() =>
        Assert.Null(EntityLoader.ParseFoliage(null, "x.json", new BbmodelData()));

    [Fact]
    public void AMalformedFoliageIsRefused()
    {
        foreach (var paint in (int[]?[]) [null, [84, 138], [84, 138, 300], [0, 138, 66]])
            Assert.Contains("x.json", Assert.Throws<InvalidOperationException>(() => Parse(paint, "Crown")).Message);
        Assert.Contains("x.json", Assert.Throws<InvalidOperationException>(() => Parse([84, 138, 66])).Message);
        Assert.Contains("Twig", Assert.Throws<InvalidOperationException>(() => Parse([84, 138, 66], "Crown", "Twig")).Message);
    }
}
