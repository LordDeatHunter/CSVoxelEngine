using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>An item's <c>throwModel</c> (<see cref="ThrowModelParser"/>): what it loads to and what it refuses.</summary>
public sealed class ThrowModelParserTests
{
    private const string Path = "items/x.json";

    public ThrowModelParserTests() => TestContent.EnsureLoaded();

    // A flight model that ships, so the parser has a real project to read
    private const string ShippedModel = "assets/models/item/bone.bbmodel";

    private static ItemDefinition With(string? flight = null, string? model = null) => new()
    {
        ThrowModel = new ItemDefinition.ThrowModelDefinition { Model = model ?? ShippedModel, Flight = flight },
    };

    [Fact]
    public void AnItemWithoutOneHasNoFlightModel() => Assert.Null(ThrowModelParser.Parse(new ItemDefinition(), Path));

    [Theory]
    [InlineData(null, ThrowFlight.Spin)]
    [InlineData("spin", ThrowFlight.Spin)]
    [InlineData("point", ThrowFlight.Point)]
    [InlineData("tumble", ThrowFlight.Tumble)]
    public void TheFlightNamesHowItTurnsAndSpinsWhenOmitted(string? flight, ThrowFlight expected)
    {
        var parsed = ThrowModelParser.Parse(With(flight), Path);
        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed!.Flight);
        Assert.NotEmpty(parsed.Shape.Part.Cubes);
    }

    [Fact]
    public void ABadFlightModelRefusesItsItemByName()
    {
        var beside = new Func<ItemDefinition>[]
        {
            () => With("somersault"),
            () => With(model: " "),
            () => With(model: "assets/models/item/no_such_model.bbmodel"),
            // The fields that already decide a flying or a stuck copy's shape
            () => { var d = With(); d.HeldModel = "assets/models/item/javelin.bbmodel"; return d; },
            () => { var d = With(); d.ThrowBlock = "block/pebble"; return d; },
            () => { var d = With(); d.ThrowSticks = true; return d; },
        };
        foreach (var make in beside)
        {
            var error = Assert.Throws<InvalidOperationException>(() => ThrowModelParser.Parse(make(), Path));
            Assert.Contains(Path, error.Message);
        }
    }
}
