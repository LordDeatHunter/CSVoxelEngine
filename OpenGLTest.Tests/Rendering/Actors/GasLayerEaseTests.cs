using System.Numerics;
using VoxelEngine.Rendering.Actors;
using Xunit;
using Layer = VoxelEngine.Rendering.Actors.GasLayerEase.Layer;

namespace VoxelEngine.Tests.Rendering.Actors;

/// <summary>
/// The alembic's drawn gas (<see cref="GasLayerEase"/>): the first sight snaps to the true gas, later changes close on it
/// by an ease that is the same however the time is cut into frames, colors blend in linear light (never through a muddy
/// gray), a new layer grows from nothing in the color of the one under it, and a gone layer shrinks away.
/// </summary>
public sealed class GasLayerEaseTests
{
    private static readonly Vector3 Red = new(1f, 0f, 0f), Green = new(0f, 1f, 0f), Blue = new(0f, 0f, 1f);

    [Fact]
    public void TheFirstSightShowsTheTrueGasAtOnce()
    {
        var ease = new GasLayerEase();
        Layer[] gas = [new(Red, 1f, 1.2f), new(Green, 1.2f, 1.3f)];

        ease.Update(gas, 0f);

        Assert.Equal(gas, ease.Layers);
    }

    [Fact]
    public void AChangeClosesTheSameWayHoweverTheFramesCutTheTime()
    {
        GasLayerEase Eased(int frames)
        {
            var ease = new GasLayerEase();
            ease.Update([new Layer(Red, 1f, 1.2f)], 0f);
            for (var i = 0; i < frames; i++) ease.Update([new Layer(Blue, 1f, 1.6f)], 0.2f / frames);
            return ease;
        }

        var (one, many) = (Eased(1).Layers[0], Eased(20).Layers[0]);
        Assert.Equal(one.Color.Z, many.Color.Z, 4);
        Assert.Equal(one.Top, many.Top, 4);
        // Partway after a fraction of a second, all the way after a few of the ease's time constants
        Assert.InRange(one.Color.Z, 0.05f, 0.95f);
        var settled = Eased(10);
        settled.Update([new Layer(Blue, 1f, 1.6f)], 6f * ArcanaWorksConfig.GasEaseSeconds);
        Assert.Equal(1f, settled.Layers[0].Color.Z, 2);
    }

    [Fact]
    public void ColorsBlendInLinearLightAlongTheStraightLineBetweenThem()
    {
        var ease = new GasLayerEase();
        ease.Update([new Layer(Red, 1f, 1.2f)], 0f);
        ease.Update([new Layer(Green, 1f, 1.2f)], ArcanaWorksConfig.GasEaseSeconds);

        var color = ease.Layers[0].Color;
        Assert.Equal(1f, color.X + color.Y, 4);
        Assert.Equal(0f, color.Z);
    }

    [Fact]
    public void ANewLayerGrowsFromNothingInTheColorOfTheLayerUnderIt()
    {
        var ease = new GasLayerEase();
        ease.Update([new Layer(Red, 1f, 1.2f)], 0f);

        ease.Update([new Layer(Red, 1f, 1.2f), new Layer(Green, 1.2f, 1.4f)], 0.001f);

        var added = ease.Layers[1];
        Assert.True(added.Top - added.Bottom < 0.01f, "the new layer jumped to its height");
        Assert.True(added.Color.X > 0.9f, "the new layer did not start in the color under it");
    }

    [Fact]
    public void AGoneLayerShrinksAwayAndIsDropped()
    {
        var ease = new GasLayerEase();
        ease.Update([new Layer(Red, 1f, 1.2f), new Layer(Green, 1.2f, 1.4f)], 0f);

        ease.Update([new Layer(Red, 1f, 1.2f)], 0.016f);
        Assert.Equal(2, ease.Layers.Count);
        for (var i = 0; i < 200; i++) ease.Update([new Layer(Red, 1f, 1.2f)], 0.016f);

        Assert.Single(ease.Layers);
    }
}
