using System;
using System.Numerics;
using System.Text.Json.Nodes;
using VoxelEngine.Content.Models;
using Xunit;

namespace VoxelEngine.Tests.Content.Models;

/// <summary>The point a held model names as its tip: a locator, read through its group's rest transform.</summary>
public sealed class HeldModelTipTests
{
    private static string Model(JsonArray groupRotation, JsonArray? locatorAt)
    {
        var children = new JsonArray("cube-1");
        var elements = new JsonArray(new JsonObject
        {
            ["name"] = "shaft",
            ["uuid"] = "cube-1",
            ["type"] = "cube",
            ["from"] = new JsonArray(-1, -8, -1),
            ["to"] = new JsonArray(1, 8, 1),
            ["faces"] = new JsonObject(),
        });
        if (locatorAt != null)
        {
            children.Add("locator-1");
            elements.Add(new JsonObject
            {
                ["name"] = HeldModel.TipLocator,
                ["uuid"] = "locator-1",
                ["type"] = "locator",
                ["position"] = locatorAt,
            });
        }
        return new JsonObject
        {
            ["meta"] = new JsonObject { ["format_version"] = "5.0" },
            ["resolution"] = new JsonObject { ["width"] = 16, ["height"] = 16 },
            ["elements"] = elements,
            ["outliner"] = new JsonArray(new JsonObject
            {
                ["name"] = "Staff",
                ["origin"] = new JsonArray(0, 0, 0),
                ["rotation"] = groupRotation,
                ["children"] = children,
            }),
        }.ToJsonString();
    }

    private static BbmodelData Parse(string json) =>
        BbmodelLoader.Parse(json, "staff.bbmodel", _ => [], Array.Empty<string>());

    [Fact]
    public void ALocatorIsAPointAndAddsNoGeometry()
    {
        var plain = Parse(Model(new JsonArray(0, 0, 0), null));
        var marked = Parse(Model(new JsonArray(0, 0, 0), new JsonArray(4, 12, -8)));

        Assert.Empty(plain.Locators);
        Assert.Equal(new Vector3(4, 12, -8) / BbmodelLoader.UnitsPerBlock, marked.Locators[HeldModel.TipLocator]);
        Assert.Equal(plain.Parts["Staff"].Cubes.Count, marked.Parts["Staff"].Cubes.Count);
    }

    [Fact]
    public void ALocatorTurnsWithItsGroup()
    {
        // The group is turned a quarter about its origin: the point keeps its distance and leaves its axis
        var upright = Parse(Model(new JsonArray(0, 0, 0), new JsonArray(0, 16, 0))).Locators[HeldModel.TipLocator];
        var turned = Parse(Model(new JsonArray(0, 0, 90), new JsonArray(0, 16, 0))).Locators[HeldModel.TipLocator];

        Assert.Equal(upright.Length(), turned.Length(), 4);
        Assert.True(MathF.Abs(turned.Y) < 1e-4f, $"a quarter turn lays the point level, got {turned}");
        Assert.True(MathF.Abs(turned.X) > 0.9f * upright.Length());
    }
}
