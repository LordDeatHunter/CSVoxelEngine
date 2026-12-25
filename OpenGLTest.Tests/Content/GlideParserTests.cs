using System;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>A glider's <c>equip.glide</c> data: only on an accessory (it must leave the grapple slot and the armor free),
/// every field required and in a sane range, a dive never slower than the level glide; every shipped glider's model
/// loads.</summary>
public sealed class GlideParserTests
{
    private const string Model = "assets/models/item/leaf_glider.bbmodel";

    public GlideParserTests() => TestContent.EnsureLoaded();

    private static ItemDefinition.GlideDefinition Glide(float? speed = 12f, float? sink = 2f, float? diveSpeed = 20f,
        float? diveSink = 10f, string? model = Model) =>
        new() { Speed = speed, Sink = sink, DiveSpeed = diveSpeed, DiveSink = diveSink, Model = model };

    [Fact]
    public void AnAccessoryKeepsItsGlideAndNoOtherPieceMayHaveOne()
    {
        Assert.Equal(new GlideProfile(12f, 2f, 20f, 10f, Model), GlideParser.Parse(Glide(), GearSlot.Accessory, "items/test.json"));
        Assert.Null(GlideParser.Parse(null, GearSlot.Accessory, "items/test.json"));
        Assert.Throws<InvalidOperationException>(() => GlideParser.Parse(Glide(), GearSlot.Grapple, "items/test.json"));
    }

    [Fact]
    public void AMissingOrAbsurdFieldIsRefused()
    {
        foreach (var bad in new[]
                 {
                     Glide(speed: null), Glide(sink: null), Glide(diveSpeed: null), Glide(diveSink: null), Glide(model: null),
                     Glide(speed: float.NaN), Glide(sink: 0f), Glide(sink: -2f), Glide(diveSpeed: 8f), Glide(diveSink: 1f),
                     Glide(diveSpeed: 1000f), Glide(model: "assets/models/item/no_such_leaf.bbmodel"),
                 })
            Assert.Throws<InvalidOperationException>(() => GlideParser.Parse(bad, GearSlot.Accessory, "items/test.json"));
    }

    [Fact]
    public void EveryShippedGlidersModelLoadsWithItsSkin()
    {
        var gliders = ItemRegistry.All.OfType<GearItem>().Select(item => item.Info.Glide).OfType<GlideProfile>().ToList();
        Assert.NotEmpty(gliders);
        Assert.All(gliders, glider => Assert.NotEmpty(HeldModel.Load(glider.Model).TexturePixels));
    }
}
