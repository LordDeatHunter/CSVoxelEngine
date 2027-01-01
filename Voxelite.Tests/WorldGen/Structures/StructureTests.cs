using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>The structure template system and the ruins built on it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StructureTests
{
    public StructureTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static StructureDefinition Definition(string[][] layers, string kind = "surface") => new()
    {
        Kind = kind,
        Palette = new Dictionary<string, JsonElement>
        {
            ["s"] = Json("\"stone\""),
            ["t"] = Json("{\"block\": \"oak_planks_stairs\", \"facing\": \"north\"}"),
        },
        Layers = layers,
    };

    // A definition whose palette also holds a waystone (w) and its upper half (u)
    private static StructureDefinition WaystoneDefinition(string[][] layers)
    {
        var def = Definition(layers);
        def.Palette!["w"] = Json("\"waystone_surface\"");
        def.Palette!["u"] = Json("\"waystone_surface_upper\"");
        return def;
    }

    // How many cells write nothing, and how many write each block (air included)
    private static (int None, SortedDictionary<ushort, int> Blocks) Histogram(StructureTemplate template, int turns)
    {
        var none = 0;
        var blocks = new SortedDictionary<ushort, int>();
        for (var y = 0; y < template.Height; y++)
        for (var z = 0; z < template.Size; z++)
        for (var x = 0; x < template.Size; x++)
        {
            var cell = template.CellAt(turns, x, y, z);
            if (cell < 0)
            {
                none++;
                continue;
            }
            var block = StructureCell.BlockOf(cell);
            blocks[block] = blocks.GetValueOrDefault(block) + 1;
        }
        return (none, blocks);
    }

    [Theory]
    [InlineData("kind")]
    [InlineData("palette")]
    [InlineData("ragged")]
    [InlineData("facing")]
    [InlineData("missingBlock")]
    [InlineData("satelliteWithoutWaystone")]
    [InlineData("satelliteWithTwoWaystones")]
    [InlineData("ruinWithWaystone")]
    [InlineData("waystoneWithoutItsUpperHalf")]
    [InlineData("upperHalfWithoutItsWaystone")]
    [InlineData("stageOfAnUnstagedBlock")]
    [InlineData("stagePastTheLast")]
    [InlineData("stageWithFacing")]
    public void ABadFileIsRefusedAndNamed(string what)
    {
        var def = WaystoneDefinition([["ss", "ss"]]);
        switch (what)
        {
            case "satelliteWithoutWaystone": def.Satellite = true; break;
            case "satelliteWithTwoWaystones": def.Satellite = true; def.Layers = [["sw", "ws"], ["su", "us"]]; break;
            case "ruinWithWaystone": def.Layers = [["sw", "ss"], ["su", "ss"]]; break;
            case "waystoneWithoutItsUpperHalf": def.Satellite = true; def.Layers = [["sw", "ss"], ["ss", "ss"]]; break;
            case "upperHalfWithoutItsWaystone": def.Satellite = true; def.Layers = [["sw", "ss"], ["su", "su"]]; break;
            case "kind": def.Kind = "castle"; break;
            case "palette": def.Layers = [["sx", "ss"]]; break;
            case "ragged": def.Layers = [["ss", "s"]]; break;
            case "facing": def.Palette!["s"] = Json("{\"block\": \"stone\", \"facing\": \"north\"}"); break;
            case "missingBlock": def.Palette!["s"] = Json("\"no_such_block\""); break;
            case "stageOfAnUnstagedBlock": def.Palette!["s"] = Json("{\"block\": \"stone\", \"stage\": 1}"); break;
            case "stagePastTheLast":
                def.Palette!["s"] = Json($"{{\"block\": \"wheat_crop\", \"stage\": {ContentRegistry.RequireBlock("wheat_crop").StageCount}}}");
                break;
            case "stageWithFacing": def.Palette!["s"] = Json("{\"block\": \"wheat_crop\", \"stage\": 1, \"facing\": \"north\"}"); break;
        }
        var error = Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("test", def, "bad/test.json"));
        Assert.Contains("bad/test.json", error.Message);
    }

    [Fact]
    public void EveryRuinKindHasTemplatesThatEachHoldALootChest()
    {
        // A ruin may carry its realm's chest or one of its own (a camp chest, a fossil chest), but always one that
        // rolls loot
        foreach (var kind in new[] { StructureKind.Surface, StructureKind.Underground, StructureKind.Hell, StructureKind.Sky })
        {
            Assert.NotEmpty(StructureRegistry.Of(kind));
            foreach (var template in StructureRegistry.Of(kind))
                Assert.True(Histogram(template, 0).Blocks.Keys.Any(id => BlockType.ById[id]?.Chest is { HasLoot: true }),
                    $"{template.Name} holds no {kind} loot chest");
        }
    }

    [Fact]
    public void AFootprintCrossingChunkBordersStampsTheSameCellsWhicheverChunkDrawsThem()
    {
        var template = StructureRegistry.All.First(t => t.Size >= 7);
        const int originX = -3, originY = 2, originZ = -4;
        for (var turns = 0; turns < 4; turns++)
        {
            var written = new Dictionary<(int, int, int), int>();
            foreach (var (cx, cz) in new[] { (-16, -16), (-16, 0), (0, -16), (0, 0) })
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                byte[]? state = null;
                StructureStamper.Stamp(blocks, ref state, cx, 0, cz, template, turns, originX, originY, originZ, int.MinValue, int.MaxValue);
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                {
                    var i = Chunk.Idx(lx, ly, lz);
                    if (blocks[i] == 0 && StateOf(state, i) == 0) continue;
                    written[(cx + lx, ly, cz + lz)] = StructureCell.Pack(blocks[i], StateOf(state, i));
                }
            }

            for (var y = 0; y < template.Height; y++)
            for (var z = 0; z < template.Size; z++)
            for (var x = 0; x < template.Size; x++)
            {
                var cell = template.CellAt(turns, x, y, z);
                if (cell <= 0) continue;
                Assert.True(written.TryGetValue((originX + x, originY + y, originZ + z), out var got), $"cell {x},{y},{z} missing at turn {turns}");
                Assert.Equal(cell, got);
            }
        }
    }

    private static byte StateOf(byte[]? state, int i) => state?[i] ?? 0;
}
