using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Structures;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>
/// The structure template system and the ruins built on it: a template turns without losing or moving a cell wrongly (and
/// its facings turn with it), a bad file is refused naming itself, a footprint crossing chunk borders stamps the same cells
/// whichever chunk draws them, and every placement finds sites that obey its anchor rule.
/// </summary>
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

    private static StructureTemplate Compile(string[][] layers, string kind = "surface") =>
        StructureLoader.Compile("test", Definition(layers, kind), "test.json");

    // A definition whose palette also holds a waystone (w) and its upper half (u)
    private static StructureDefinition WaystoneDefinition(string[][] layers)
    {
        var def = Definition(layers);
        def.Palette!["w"] = Json("\"waystone_surface\"");
        def.Palette!["u"] = Json("\"waystone_surface_upper\"");
        return def;
    }

    [Fact]
    public void ASatelliteHoldsOneWholeWaystoneEveryTurn()
    {
        var def = WaystoneDefinition([["sw", "ss"], ["su", "ss"]]);
        def.Satellite = true;
        var template = StructureLoader.Compile("test", def, "test.json");
        var lower = ContentRegistry.RequireBlock("waystone_surface").Id;
        for (var turns = 0; turns < 4; turns++)
        {
            var cells = Enumerable.Range(0, 4).Where(i => StructureCell.BlockOf(template.CellAt(turns, i % 2, 0, i / 2)) == lower).ToArray();
            Assert.Single(cells);
            var (x, z) = (cells[0] % 2, cells[0] / 2);
            Assert.Equal(BlockType.ById[lower]!.UpperHalfId, StructureCell.BlockOf(template.CellAt(turns, x, 1, z)));
        }
    }

    [Fact]
    public void AStagedEntryStampsItsBlockInThatStageEveryTurn()
    {
        var crop = ContentRegistry.RequireBlock("wheat_crop");
        var stage = (byte)(crop.StageCount - 1);
        var def = Definition([["sc", "ss"]]);
        def.Palette!["c"] = Json($"{{\"block\": \"wheat_crop\", \"stage\": {stage}}}");
        var template = StructureLoader.Compile("test", def, "test.json");
        for (var turns = 0; turns < 4; turns++)
        {
            var cell = Enumerable.Range(0, 4).Select(i => template.CellAt(turns, i % 2, 0, i / 2))
                .Single(c => StructureCell.BlockOf(c) == crop.Id);
            Assert.Equal(stage, StructureCell.StateOf(cell));
        }
    }

    [Fact]
    public void ATurnMovesEachCellClockwiseAndTurnsItsFacingWithIt()
    {
        var template = Compile([["t..", "...", "..s"]]);
        var stair = ContentRegistry.RequireBlock("oak_planks_stairs").Id;

        // North-west corner, facing north: one turn puts it in the north-east corner facing east
        Assert.Equal(StructureCell.Pack(stair, 0), template.CellAt(0, 0, 0, 0));
        Assert.Equal(StructureCell.Pack(stair, StructureTurn.Facing[0]), template.CellAt(1, 2, 0, 0));
        // The facing walks north, east, south, west across the turns
        var seen = new[] { 0, 1, 2, 3 }.Select(turns => FacingOf(template, turns, stair)).ToArray();
        Assert.Equal(4, seen.Distinct().Count());
        Assert.Equal(0, seen[0]);
    }

    private static int FacingOf(StructureTemplate template, int turns, ushort stair)
    {
        for (var z = 0; z < template.Size; z++)
        for (var x = 0; x < template.Size; x++)
        {
            var cell = template.CellAt(turns, x, 0, z);
            if (cell >= 0 && StructureCell.BlockOf(cell) == stair) return StructureCell.StateOf(cell) & 3;
        }
        throw new InvalidOperationException("the stair vanished");
    }

    [Fact]
    public void ABeamStillRunsAlongItsWallAfterEveryTurn()
    {
        var beam = ContentRegistry.RequireBlock("windcedar_beam");
        var alongX = Placement.LogState(beam, Vector3.UnitX);
        var alongZ = Placement.LogState(beam, Vector3.UnitZ);
        var def = Definition([["bbb", "...", "p.."]]);
        def.Palette!["b"] = Json($"{{\"block\": \"windcedar_beam\", \"stage\": {alongX}}}");
        def.Palette!["p"] = Json("\"windcedar_beam\"");
        var template = StructureLoader.Compile("test", def, "test.json");
        for (var turns = 0; turns < 4; turns++)
        {
            var lying = Enumerable.Range(0, 9).Select(i => (X: i % 3, Z: i / 3, Cell: template.CellAt(turns, i % 3, 0, i / 3)))
                .Where(c => StructureCell.BlockOf(c.Cell) == beam.Id).ToArray();
            var posts = lying.Where(c => StructureCell.StateOf(c.Cell) == 0).ToArray();
            Assert.Single(posts);
            var row = lying.Except(posts).ToArray();
            Assert.Equal(3, row.Length);
            var runsAlongX = row.All(c => c.Z == row[0].Z);
            Assert.All(row, c => Assert.Equal(runsAlongX ? alongX : alongZ, StructureCell.StateOf(c.Cell)));
        }
    }

    [Fact]
    public void ABraceLeansTheSameWayFromOutsideAfterEveryTurn()
    {
        var plaster = ContentRegistry.RequireBlock("framed_plaster_diagonal");
        for (byte stage = 0; stage < plaster.StageCount; stage++)
        {
            var def = Definition([["f"]]);
            def.Palette!["f"] = Json($"{{\"block\": \"framed_plaster_diagonal\", \"stage\": {stage}}}");
            var template = StructureLoader.Compile("test", def, "test.json");
            // The wall looks north at first: the side it shows walks north, east, south, west with the turns
            byte side = 0;
            var shown = SideTile(plaster, stage, side);
            for (var turns = 1; turns < 4; turns++)
            {
                side = StructureTurn.Facing[side];
                Assert.Equal(shown, SideTile(plaster, StructureCell.StateOf(template.CellAt(turns, 0, 0, 0)), side));
            }
        }
    }

    private static int SideTile(BlockType type, byte stage, byte side) =>
        type.StageModels![stage].Quads.Single(quad => quad.Face == side).Tile;

    [Fact]
    public void AStageThatIsAQuarterTurnTurnsAndKeepsItsOtherLook()
    {
        // A root channel: four turns dry, the same four with water in it
        var channel = ContentRegistry.RequireBlock("garden_channel_bend");
        for (byte stage = 0; stage < channel.StageCount; stage++)
        {
            var def = Definition([["c"]]);
            def.Palette!["c"] = Json($"{{\"block\": \"garden_channel_bend\", \"stage\": {stage}}}");
            var template = StructureLoader.Compile("test", def, "test.json");
            var states = Enumerable.Range(0, 4).Select(turns => (int)StructureCell.StateOf(template.CellAt(turns, 0, 0, 0))).ToArray();
            Assert.Equal(4, states.Distinct().Count());
            Assert.All(states, state => Assert.Equal(stage / 4, state / 4));
        }
    }

    [Fact]
    public void EveryTurnKeepsEveryCell()
    {
        foreach (var template in StructureRegistry.All)
        {
            var counts = Enumerable.Range(0, 4).Select(turns => Histogram(template, turns)).ToArray();
            for (var turns = 1; turns < 4; turns++)
                Assert.True(counts[0].None == counts[turns].None && counts[0].Blocks.SequenceEqual(counts[turns].Blocks),
                    $"{template.Name} changes its cells when turned {turns} times");
        }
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

    // A 3x3 tower dressing of the kind, `height` layers of open floor with a stone corner: legal as written
    private static StructureDefinition TowerDefinition(string kind, int height = 1)
    {
        var def = WaystoneDefinition(Enumerable.Range(0, height).Select(_ => new[] { "s..", "...", "..." }).ToArray());
        def.Kind = kind;
        return def;
    }

    [Theory]
    [InlineData("towerFloor")]
    [InlineData("towerAltar")]
    public void ALegalTowerDressingCompilesAtItsTallest(string kind)
    {
        var tallest = kind == "towerFloor" ? WorldGenerationConfig.TowerFloorHeight - 1 : WorldGenerationConfig.TowerAltarHeight;
        var template = StructureLoader.Compile("test", TowerDefinition(kind, tallest), "test.json");
        Assert.Equal(tallest, template.Height);
        Assert.False(template.Satellite);
    }

    [Theory]
    [InlineData("towerFloor", "groundLayer")]
    [InlineData("towerAltar", "groundLayer")]
    [InlineData("towerFloor", "evenSize")]
    [InlineData("towerAltar", "evenSize")]
    [InlineData("towerFloor", "tooTall")]
    [InlineData("towerAltar", "tooTall")]
    [InlineData("towerAltar", "filledAltarCell")]
    [InlineData("towerFloor", "satellite")]
    [InlineData("towerAltar", "satellite")]
    [InlineData("towerFloor", "waystone")]
    public void ABadTowerDressingIsRefusedAndNamed(string kind, string what)
    {
        var def = TowerDefinition(kind);
        switch (what)
        {
            case "groundLayer": def.Layers = [["s..", "...", "..."], ["...", "...", "..."]]; def.GroundLayer = 1; break;
            case "evenSize": def.Layers = [["s.", ".."]]; break;
            case "tooTall":
                var tallest = kind == "towerFloor" ? WorldGenerationConfig.TowerFloorHeight - 1 : WorldGenerationConfig.TowerAltarHeight;
                def = TowerDefinition(kind, tallest + 1);
                break;
            case "filledAltarCell": def.Layers = [["...", ".s.", "..."]]; break;
            case "satellite": def.Satellite = true; break;
            case "waystone": def.Layers = [["w..", "...", "..."], ["u..", "...", "..."]]; break;
        }
        var error = Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("test", def, "bad/tower.json"));
        Assert.Contains("bad/tower.json", error.Message);
    }

    [Fact]
    public void AFloorDressingMayFillItsCenterWhereTheAltarMayNot()
    {
        var def = TowerDefinition("towerFloor");
        def.Layers = [["...", ".s.", "..."]];
        StructureLoader.Compile("test", def, "test.json");
        def.Kind = "towerAltar";
        Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("test", def, "test.json"));
    }

    [Fact]
    public void OnlyASurfaceRuinMayAllowRougherGround()
    {
        var def = Definition([["s.s", "...", "s.s"]]);
        def.MaxStep = 5;
        Assert.Equal(5, StructureLoader.Compile("test", def, "test.json").MaxStep);
        Assert.Null(StructureLoader.Compile("test", Definition([["s.s", "...", "s.s"]]), "test.json").MaxStep);

        def.Kind = "underground";
        Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("test", def, "test.json"));
        def.Kind = "surface";
        def.MaxStep = -1;
        Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("test", def, "test.json"));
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

    [Fact]
    public void TheWindowKeepsACellOutOfALayerItDoesNotOwn()
    {
        var template = Compile([["ss", "ss"], ["ss", "ss"]]);
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        byte[]? state = null;
        StructureStamper.Stamp(blocks, ref state, 0, 0, 0, template, 0, 0, 4, 0, minY: 5, maxY: 5);
        Assert.Equal(0, blocks[Chunk.Idx(0, 4, 0)]);
        Assert.NotEqual(0, blocks[Chunk.Idx(0, 5, 0)]);
    }

    [Fact]
    public void SurfaceSitesStandOnLevelDryGroundAndRepeatExactly()
    {
        var found = 0;
        for (var cx = -40; cx < 40 && found < 3; cx++)
        for (var cz = -40; cz < 40 && found < 3; cz++)
        {
            var x = cx * 53;
            var z = cz * 53;
            var hash = SplitMix64.Hash(cx, cz, 1234);
            if (!RuinPlacement.TryFindSurfaceSite(x, z, hash, out var template, out var ground)) continue;
            found++;
            Assert.True(RuinPlacement.TryFindSurfaceSite(x, z, hash, out var again, out var groundAgain));
            Assert.Same(template, again);
            Assert.Equal(ground, groundAgain);
            Assert.False(TerrainGenerator.IsWaterColumn(x, z, ground));
        }
        Assert.True(found > 0, "no surface site found over a wide scan");
    }

    [Fact]
    public void UndergroundRoomsSitUnderTheirCoverAndOverTheBarrier()
    {
        var found = 0;
        for (var cx = -30; cx < 30 && found < 5; cx++)
        for (var cz = -30; cz < 30 && found < 5; cz++)
        {
            var x = cx * 97;
            var z = cz * 97;
            var hash = SplitMix64.Hash(cx, cz, 99);
            if (!RuinPlacement.TryFindUndergroundSite(x, z, hash, out var template, out var originY)) continue;
            found++;
            var ground = ColumnCache.GetHeights(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z))
                [VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z))];
            Assert.True(originY > WorldGenerationConfig.BarrierTopY);
            Assert.True(originY + template.Height - 1 <= ground - WorldFeatureConfig.RuinUndergroundCover);
        }
        Assert.True(found > 0);
    }

    [Fact]
    public void HellRuinsStandOnASolidPocketFloorInsideTheirLayer()
    {
        var found = 0;
        for (var cx = -40; cx < 40 && found < 2; cx++)
        for (var cz = -40; cz < 40 && found < 2; cz++)
        {
            var x = cx * 41;
            var z = cz * 41;
            const int layer = 1;
            var hash = SplitMix64.Hash(cx, cz, 4321);
            if (!RuinPlacement.TryFindHellSite(x, z, layer, hash, out _, out var floor)) continue;
            found++;
            Assert.Equal(layer, HellGenerator.LayerIndex(floor));
            Assert.NotEqual(BlockType.Air, HellGenerator.BlockAt(x, floor - 1, z));
            Assert.True(HellGenerator.IsCavernAir(x, floor, z, new Dictionary<long, float>()));
        }
        Assert.True(found > 0, "no hell site found over a wide scan");
    }
}
