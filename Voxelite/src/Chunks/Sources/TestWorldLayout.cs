using System;
using System.Collections.Generic;
using System.Text.Json;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks.Sources;

/// <summary>
/// What a <see cref="TestWorldSource"/> builds: a void, optionally an endless flat floor, a one-block pad to stand
/// on, and a list of block-filled shapes, so a profiling scenario measures one feature at a time instead of
/// everything worldgen overlaps. Parsed from a scenario's <c>testWorld</c> object (see "Test worlds" in
/// docs/agents/dev-tools.md); GL-free and registry-free, block names are resolved by the source.
/// </summary>
public sealed class TestWorldLayout
{
    /// <summary>The y of the default pad's cell, the one block under a void world's spawn: sea level, like the
    /// floor.</summary>
    public const int DefaultPadY = WorldGenerationConfig.SeaLevel;

    /// <summary>The y of the default floor's top cell: sea level, the one height the planar water mirror reflects
    /// (<c>RenderManager.WaterPlaneY</c>), so a pool dug into the floor costs what the sea does.</summary>
    public const int DefaultFloorTop = WorldGenerationConfig.SeaLevel;

    /// <summary>The default floor's depth in cells, top cell included.</summary>
    public const int DefaultFloorThickness = 4;

    /// <summary>The floor's top cell y, or null for a void world.</summary>
    public int? FloorTop { get; init; }

    /// <summary>The floor's top block (grass by default).</summary>
    public string FloorBlock { get; init; } = "grass";

    /// <summary>The floor's block under its top cell (dirt by default).</summary>
    public string FloorFill { get; init; } = "dirt";

    /// <summary>The floor's depth in cells, its top cell included; air below it.</summary>
    public int FloorThickness { get; init; } = DefaultFloorThickness;

    /// <summary>The one cell of <see cref="PadBlock"/> under the spawn, or null for none.</summary>
    public (int X, int Y, int Z)? Pad { get; init; }

    /// <summary>The pad's block (stone by default).</summary>
    public string PadBlock { get; init; } = "stone";

    /// <summary>The biome every column reports (the grass and leaf tint, the ambience).</summary>
    public Biome Biome { get; init; } = Biome.Forest;

    /// <summary>Whether the far LOD runs; by default only over a floor, the one terrain it can draw.</summary>
    public bool FarLod { get; init; }

    /// <summary>Whether the mob spawners populate the world; off by default, so the scenario's own <c>spawn</c>
    /// steps are the only mobs.</summary>
    public bool NaturalMobs { get; init; }

    /// <summary>The shapes, stamped in order over the floor and the pad: a later one wins a shared cell.</summary>
    public IReadOnlyList<TestWorldShape> Shapes { get; init; } = [];

    /// <summary>The structure templates, stamped in order over the shapes.</summary>
    public IReadOnlyList<TestWorldStructure> Structures { get; init; } = [];

    /// <summary>
    /// Parses a <c>testWorld</c> object: <c>floor</c> (an object with optional <c>top</c>, <c>block</c>,
    /// <c>fill</c> and <c>thickness</c>, or omitted for a void), <c>pad</c> (<c>[x, y, z]</c> or false; by default
    /// one stone at (0, <see cref="DefaultPadY"/>, 0) in a void and none over a floor), <c>padBlock</c>,
    /// <c>biome</c>, <c>farLod</c>, <c>naturalMobs</c>, <c>shapes</c> and <c>structures</c>. Throws
    /// <see cref="InvalidOperationException"/> naming the bad field.
    /// </summary>
    public static TestWorldLayout Parse(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("'testWorld' must be an object.");

        int? floorTop = null;
        var floorBlock = "grass";
        var floorFill = "dirt";
        var thickness = DefaultFloorThickness;
        if (element.TryGetProperty("floor", out var floor) && floor.ValueKind != JsonValueKind.False)
        {
            if (floor.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("'testWorld.floor' must be an object or false.");
            floorTop = ReadInt(floor, "top", "testWorld.floor") ?? DefaultFloorTop;
            floorBlock = ReadString(floor, "block", "testWorld.floor") ?? floorBlock;
            floorFill = ReadString(floor, "fill", "testWorld.floor") ?? floorFill;
            thickness = ReadInt(floor, "thickness", "testWorld.floor") ?? thickness;
            if (thickness < 1)
                throw new InvalidOperationException("'testWorld.floor.thickness' must be at least 1.");
        }

        (int X, int Y, int Z)? pad = floorTop == null ? (0, DefaultPadY, 0) : null;
        if (element.TryGetProperty("pad", out var padElement))
            pad = padElement.ValueKind == JsonValueKind.False ? null : ReadCell(padElement, "testWorld.pad");

        var biome = Biome.Forest;
        if (ReadString(element, "biome", "testWorld") is { } biomeName
            && !Enum.TryParse(biomeName, ignoreCase: true, out biome))
            throw new InvalidOperationException($"'testWorld.biome' names no biome: '{biomeName}'.");

        var shapes = new List<TestWorldShape>();
        if (element.TryGetProperty("shapes", out var shapesElement))
        {
            if (shapesElement.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("'testWorld.shapes' must be an array.");
            var index = 0;
            foreach (var shape in shapesElement.EnumerateArray())
                shapes.Add(ParseShape(shape, $"testWorld.shapes[{index++}]"));
        }

        var structures = new List<TestWorldStructure>();
        if (element.TryGetProperty("structures", out var structuresElement))
        {
            if (structuresElement.ValueKind != JsonValueKind.Array)
                throw new InvalidOperationException("'testWorld.structures' must be an array.");
            var index = 0;
            foreach (var structure in structuresElement.EnumerateArray())
                structures.Add(ParseStructure(structure, $"testWorld.structures[{index++}]"));
        }

        return new TestWorldLayout
        {
            FloorTop = floorTop,
            FloorBlock = floorBlock,
            FloorFill = floorFill,
            FloorThickness = thickness,
            Pad = pad,
            PadBlock = ReadString(element, "padBlock", "testWorld") ?? "stone",
            Biome = biome,
            FarLod = ReadBool(element, "farLod", "testWorld") ?? floorTop != null,
            NaturalMobs = ReadBool(element, "naturalMobs", "testWorld") ?? false,
            Shapes = shapes,
            Structures = structures,
        };
    }

    private static TestWorldStructure ParseStructure(JsonElement element, string context)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"'{context}' must be an object.");
        var name = ReadString(element, "name", context)
                   ?? throw new InvalidOperationException($"'{context}' needs 'name'.");
        var turns = ReadInt(element, "turns", context) ?? 0;
        if (turns is < 0 or > 3) throw new InvalidOperationException($"'{context}.turns' must be 0 to 3.");
        return new TestWorldStructure(name, ReadCell(Require(element, "pos", context), context + ".pos"), turns);
    }

    private static TestWorldShape ParseShape(JsonElement element, string context)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"'{context}' must be an object.");
        var block = ReadString(element, "block", context)
                    ?? throw new InvalidOperationException($"'{context}' needs 'block'.");
        var kind = ReadString(element, "shape", context)
                   ?? throw new InvalidOperationException($"'{context}' needs 'shape' (box, sphere or cylinder).");
        var state = ReadInt(element, "state", context) ?? 0;
        if (state is < 0 or > byte.MaxValue)
            throw new InvalidOperationException($"'{context}.state' must be 0 to {byte.MaxValue}.");
        switch (kind.ToLowerInvariant())
        {
            case "box":
                return new TestWorldShape(TestWorldShapeKind.Box, block,
                    ReadCell(Require(element, "min", context), context + ".min"),
                    ReadCell(Require(element, "max", context), context + ".max")) { State = (byte)state };
            case "sphere":
                return TestWorldShape.Sphere(block, ReadCell(Require(element, "center", context), context + ".center"),
                    ReadRadius(element, context), (byte)state);
            case "cylinder":
            {
                var center = ReadInts(Require(element, "center", context), context + ".center", 2);
                var ys = ReadInts(Require(element, "y", context), context + ".y", 2);
                return TestWorldShape.Cylinder(block, center[0], center[1], Math.Min(ys[0], ys[1]),
                    Math.Max(ys[0], ys[1]), ReadRadius(element, context), (byte)state);
            }
            default:
                throw new InvalidOperationException($"'{context}.shape' must be box, sphere or cylinder, got '{kind}'.");
        }
    }

    private static int ReadRadius(JsonElement element, string context) =>
        ReadInt(element, "radius", context) is { } radius and >= 0
            ? radius
            : throw new InvalidOperationException($"'{context}' needs 'radius' of at least 0.");

    private static JsonElement Require(JsonElement element, string name, string context) =>
        element.TryGetProperty(name, out var value)
            ? value
            : throw new InvalidOperationException($"'{context}' needs '{name}'.");

    private static (int X, int Y, int Z) ReadCell(JsonElement element, string context)
    {
        var values = ReadInts(element, context, 3);
        return (values[0], values[1], values[2]);
    }

    private static int[] ReadInts(JsonElement element, string context, int count)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != count)
            throw new InvalidOperationException($"'{context}' must be an array of {count} integers.");
        var values = new int[count];
        var i = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out values[i++]))
                throw new InvalidOperationException($"'{context}' must be an array of {count} integers.");
        }
        return values;
    }

    private static int? ReadInt(JsonElement element, string name, string context)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : throw new InvalidOperationException($"'{context}.{name}' must be an integer.");
    }

    private static string? ReadString(JsonElement element, string name, string context)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : throw new InvalidOperationException($"'{context}.{name}' must be a non-empty string.");
    }

    private static bool? ReadBool(JsonElement element, string name, string context)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidOperationException($"'{context}.{name}' must be true or false."),
        };
    }
}
