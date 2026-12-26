using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using Silk.NET.Input;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.VisualTest;

public sealed class VisualScenarioTests
{
    [Fact]
    public void ParsesEveryOpWithDefaults()
    {
        var scenario = VisualScenario.Parse("""
            {
              // comments and trailing commas are fine, like content JSON
              "steps": [
                { "op": "teleport", "pos": [8.5, 30.0, 8.5], "yaw": -90, "pitch": 0, },
                { "op": "look", "yaw": -90, "pitch": -10 },
                { "op": "wait", "seconds": 5 },
                { "op": "walk", "keys": ["W", "Space"], "seconds": 2.5 },
                { "op": "mine", "seconds": 1 },
                { "op": "place" },
                { "op": "screenshot", "name": "arrival", "hideHud": true },
                { "op": "screenshot" },
                { "op": "give", "block": "glass", "count": 16 },
                { "op": "give", "block": "stone" },
                { "op": "spawn", "entity": "goblin", "pos": [48.5, 40.5] },
                { "op": "grow", "species": "oak", "pos": [-79, -2], "steps": 40 },
              ],
            }
            """, "tour");

        Assert.Equal("tour", scenario.Name);
        Assert.Equal(Path.Combine("visual", "tour"), scenario.OutputDir);
        Assert.Equal(12, scenario.Steps.Count);

        var teleport = scenario.Steps[0];
        Assert.Equal(new System.Numerics.Vector3(8.5f, 30f, 8.5f), teleport.Pos);
        Assert.Equal(-90f, teleport.Yaw);
        Assert.Equal(new Key[] { Key.W, Key.Space }, scenario.Steps[3].Keys);

        var named = scenario.Steps[6];
        Assert.Equal("arrival", named.ShotName);
        Assert.True(named.HideHud);

        var plain = scenario.Steps[7];
        Assert.Equal("shot", plain.ShotName);
        Assert.False(plain.HideHud);

        var give = scenario.Steps[8];
        Assert.Equal("glass", give.Block);
        Assert.Equal(16, give.Count);

        var giveDefault = scenario.Steps[9];
        Assert.Equal("stone", giveDefault.Block);
        Assert.Equal(1, giveDefault.Count);

        // Two numbers are [x, z]: the director snaps the feet onto the terrain there.
        var spawn = scenario.Steps[10];
        Assert.Equal("spawn", spawn.Op);
        Assert.Equal("goblin", spawn.Entity);
        Assert.True(spawn.SnapToGround);
        Assert.Equal(48.5f, spawn.Pos!.Value.X);
        Assert.Equal(40.5f, spawn.Pos!.Value.Z);

        // A grow step always names a column: the director searches the tree on its ground.
        var grow = scenario.Steps[11];
        Assert.Equal("grow", grow.Op);
        Assert.Equal("oak", grow.Species);
        Assert.Equal(40, grow.GrowSteps);
        Assert.True(grow.SnapToGround);
        Assert.Equal(-79f, grow.Pos!.Value.X);
        Assert.Equal(-2f, grow.Pos!.Value.Z);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "pos": [1, 2], "steps": 4 }] }""", "'species'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "  ", "pos": [1, 2], "steps": 4 }] }""", "'species'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "oak", "steps": 4 }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "oak", "pos": [1, 2, 3], "steps": 4 }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "oak", "pos": [1], "steps": 4 }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "oak", "pos": [1, 2] }] }""", "'steps'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "grow", "species": "oak", "pos": [1, 2], "steps": 0 }] }""", "'steps'")]
    public void GrowNeedsASpeciesTwoCoordinatesAndPositiveSteps(string json, string fragment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains(fragment, ex.Message);
        Assert.Contains("Step 2", ex.Message);
        Assert.Contains("(grow)", ex.Message);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "spawn", "pos": [1, 2] }] }""", "'entity'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "spawn", "entity": "  ", "pos": [1, 2] }] }""", "'entity'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "spawn", "entity": "goblin" }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 1 }, { "op": "spawn", "entity": "goblin", "pos": [1] }] }""", "'pos'")]
    public void SpawnNeedsAnEntityAndAPosition(string json, string fragment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains(fragment, ex.Message);
        Assert.Contains("Step 2", ex.Message);
        Assert.Contains("(spawn)", ex.Message);
    }

    [Fact]
    public void AGridRepeatsASpawnOrGrowStepAndDefaultsToOne()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "spawn", "entity": "goblin", "pos": [0, 0], "grid": [4, 3], "spacing": 2.5 },
              { "op": "grow", "species": "oak", "pos": [0, 0], "steps": 5, "grid": [2, 2] },
              { "op": "spawn", "entity": "goblin", "pos": [0, 0] }
            ] }
            """, "grid");

        Assert.Equal((4, 3, 2.5f), (scenario.Steps[0].GridX, scenario.Steps[0].GridZ, scenario.Steps[0].Spacing));
        Assert.Equal((2, 2), (scenario.Steps[1].GridX, scenario.Steps[1].GridZ));
        Assert.Equal((1, 1), (scenario.Steps[2].GridX, scenario.Steps[2].GridZ));
    }

    [Theory]
    [InlineData("""{ "op": "spawn", "entity": "goblin", "pos": [0, 0], "grid": [0, 2] }""")]
    [InlineData("""{ "op": "spawn", "entity": "goblin", "pos": [0, 0], "grid": [2] }""")]
    [InlineData("""{ "op": "grow", "species": "oak", "pos": [0, 0], "steps": 5, "grid": ["a", 2] }""")]
    [InlineData("""{ "op": "grow", "species": "oak", "pos": [0, 0], "steps": 5, "grid": [2, 2], "spacing": 0 }""")]
    public void ABadGridIsRefused(string step)
    {
        var e = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse($$"""{ "steps": [ {{step}} ] }""", "bad"));
        Assert.Contains("Step 1", e.Message);
    }

    [Fact]
    public void AMarkNamesItsPhaseAndNeedsAName()
    {
        var scenario = VisualScenario.Parse("""{ "steps": [ { "op": "mark", "name": "water-view" } ] }""", "marks");
        Assert.Equal("mark", scenario.Steps[0].Op);
        Assert.Equal("water-view", scenario.Steps[0].ShotName);
        Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse("""{ "steps": [ { "op": "mark" } ] }""", "marks"));
    }

    [Fact]
    public void ATestWorldIsReadOnlyWhenTheScenarioHasOne()
    {
        Assert.Null(VisualScenario.Parse("""{ "steps": [] }""", "plain").TestWorld);
        var lab = VisualScenario.Parse("""{ "testWorld": { "floor": { } }, "steps": [] }""", "lab");
        Assert.NotNull(lab.TestWorld);
        Assert.NotNull(lab.TestWorld!.FloorTop);
    }

    [Fact]
    public void SpawnWithThreeCoordinatesIsExact()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "spawn", "entity": "slime", "pos": [3.5, 64, -7.25] }] }""", "tour");
        var spawn = scenario.Steps[0];
        Assert.Equal("slime", spawn.Entity);
        Assert.False(spawn.SnapToGround);
        Assert.Equal(new System.Numerics.Vector3(3.5f, 64f, -7.25f), spawn.Pos);
    }

    [Fact]
    public void APourStepHoldsByDefaultAndAGiveCarriesItsCrucibleMetal()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "give", "block": "crucible", "metal": "copper" }, { "op": "pour" }, { "op": "pour", "on": false }] }""",
            "pour");
        Assert.Equal("copper", scenario.Steps[0].Metal);
        Assert.Equal("pour", scenario.Steps[1].Op);
        Assert.True(scenario.Steps[1].On);
        Assert.False(scenario.Steps[2].On);
    }

    [Fact]
    public void ATowerClearStepParsesItsFloor()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "towerclear", "floor": 2 }, { "op": "TowerClear" }] }""", "tower");
        Assert.Equal("towerclear", scenario.Steps[0].Op);
        Assert.Equal(2, scenario.Steps[0].Floor);
        // An absent floor is the ground floor
        Assert.Equal("towerclear", scenario.Steps[1].Op);
        Assert.Equal(0, scenario.Steps[1].Floor);
    }

    [Fact]
    public void AGardenStepParsesItsPlaceAndRefusesAnUnknownOne()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "garden", "at": "Room", "floor": 2, "index": 3 }] }""", "garden");
        Assert.Equal(("garden", "room", 2, 3),
            (scenario.Steps[0].Op, scenario.Steps[0].Action, scenario.Steps[0].Floor, scenario.Steps[0].Row));
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "garden", "at": "cellar" }] }""", "garden"));
    }

    [Fact]
    public void AGardenStepParsesTheKindOfPuzzleAndRefusesAnUnknownOne()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "garden", "at": "hint", "kind": "flowers" }, { "op": "garden", "at": "piece" }] }""", "garden");
        Assert.Equal(("hint", "flowers"), (scenario.Steps[0].Action, scenario.Steps[0].Mode));
        // Without a kind any puzzle will do
        Assert.Null(scenario.Steps[1].Mode);
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "garden", "at": "puzzle", "kind": "chess" }] }""", "garden"));
    }

    [Fact]
    public void AGardenPlayParsesWhatIsDoneWhereAndRefusesAnUnknownDeed()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "gardenplay", "do": "click", "at": "KeyGate", "floor": 1 }] }""", "gardenplay");
        Assert.Equal(("gardenplay", "click", "keygate", 1),
            (scenario.Steps[0].Op, scenario.Steps[0].Action, scenario.Steps[0].Target, scenario.Steps[0].Floor));
        var solve = VisualScenario.Parse(
            """{ "steps": [{ "op": "gardenplay", "do": "solve", "kind": "channels" }] }""", "gardenplay").Steps[0];
        Assert.Equal(("solve", "channels"), (solve.Action, solve.Mode));
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "gardenplay", "do": "burn" }] }""", "gardenplay"));
    }

    [Fact]
    public void AnAltarStepParsesItsCell()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "altar", "pos": [2920, 46, -1411] }, { "op": "Altar", "pos": [1, 2, 3] }] }""", "altar");
        Assert.Equal("altar", scenario.Steps[0].Op);
        Assert.Equal(new Vector3(2920, 46, -1411), scenario.Steps[0].Pos);
        Assert.Equal("altar", scenario.Steps[1].Op);
        Assert.Equal(new Vector3(1, 2, 3), scenario.Steps[1].Pos);
    }

    [Fact]
    public void AGoblinCampStepParsesItsColumnAndRefusesAnyOtherShape()
    {
        var scenario = VisualScenario.Parse("""{ "steps": [{ "op": "goblincamp", "pos": [-44, 50] }] }""", "camp");
        Assert.Equal("goblincamp", scenario.Steps[0].Op);
        Assert.Equal(new Vector3(-44, 0, 50), scenario.Steps[0].Pos);
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "goblincamp", "pos": [1, 2, 3] }] }""", "camp"));
    }

    [Fact]
    public void ATowerDefeatStepParses()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "towerdefeat" }, { "op": "TowerDefeat" }] }""", "defeat");
        Assert.Equal("towerdefeat", scenario.Steps[0].Op);
        Assert.Equal("towerdefeat", scenario.Steps[1].Op);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "altar" }] }""")]
    [InlineData("""{ "steps": [{ "op": "altar", "pos": [1, 2] }] }""")]
    public void AnAltarStepWithoutAnExactCellIsRefused(string json)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains("(altar)", ex.Message);
        Assert.Contains("'pos'", ex.Message);
    }

    [Fact]
    public void SpawnCarriesAnOptionalSizeThatDefaultsToTheSmallest()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "spawn", "entity": "slime", "pos": [1, 2], "size": 3 }, { "op": "spawn", "entity": "slime", "pos": [1, 2] }] }""",
            "sizes");
        Assert.Equal(3, scenario.Steps[0].Size);
        Assert.Equal(1, scenario.Steps[1].Size);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "spawn", "entity": "slime", "pos": [1, 2], "size": 0 }] }""")]
    [InlineData("""{ "steps": [{ "op": "spawn", "entity": "slime", "pos": [1, 2], "size": 1.5 }] }""")]
    [InlineData("""{ "steps": [{ "op": "spawn", "entity": "slime", "pos": [1, 2], "size": "big" }] }""")]
    public void SpawnRefusesASizeThatIsNotAPositiveInteger(string json)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains("'size'", ex.Message);
        Assert.Contains("(spawn)", ex.Message);
    }

    [Theory]
    [InlineData("""{ "op": "spawn", "entity": "skeleton", "pos": [1, 2], "tier": 5 }""", 5)]
    [InlineData("""{ "op": "spawn", "entity": "skeleton", "pos": [1, 2, 3], "tier": 4 }""", 4)]
    [InlineData("""{ "op": "spawn", "entity": "skeleton", "pos": [1, 2, 3] }""", 0)]
    [InlineData("""{ "op": "spawn", "entity": "skeleton", "pos": [1, 2] }""", 0)]
    public void ASpawnStepReadsAnOptionalTierAndRefusesANegativeOne(string step, int tier)
    {
        var scenario = VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "tiers");
        Assert.Equal(tier, scenario.Steps[0].Tier);

        // The same step with a negative, fractional or non-numeric tier is refused, naming the field
        foreach (var bad in new[] { "-1", "1.5", "\"high\"" })
        {
            var json = $$"""{ "steps": [{ "op": "spawn", "entity": "skeleton", "pos": [1, 2], "tier": {{bad}} }] }""";
            var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
            Assert.Contains("'tier'", ex.Message);
            Assert.Contains("(spawn)", ex.Message);
        }
    }

    [Theory]
    [InlineData("", "fancy")]
    [InlineData(""", "on": true""", "fancy")]
    [InlineData(""", "on": false""", "fast")]
    [InlineData(""", "style": "Balanced" """, "balanced")]
    [InlineData(""", "on": false, "style": "fancy" """, "fancy")]
    [InlineData(""", "on": true, "style": "fast" """, "fast")]
    public void AFancyLeavesStepNamesItsStyleOrSwitchesIt(string fields, string style)
    {
        var scenario = VisualScenario.Parse($$"""{ "steps": [{ "op": "fancyleaves"{{fields}} }] }""", "leaves");
        Assert.Equal(style, scenario.Steps[0].Action);
    }

    [Fact]
    public void AFancyLeavesStepRefusesAnUnknownStyle() =>
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "fancyleaves", "style": "bushy" }] }""", "leaves"));

    [Fact]
    public void UnknownOpNamesEveryOp()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "dance" }] }""", "bad"));
        foreach (var op in new[] { "teleport", "look", "wait", "walk", "mine", "place", "fly", "creative", "give", "spawn", "grow", "damage", "effect", "cast", "select", "screenshot" })
            Assert.Contains(op, ex.Message);
    }

    [Fact]
    public void DamageHurtsTheMobsUnlessItTargetsThePlayer()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "damage", "amount": 3 },
              { "op": "damage", "amount": 70, "target": "player" },
            ] }
            """, "tour");
        Assert.Equal("mobs", scenario.Steps[0].Target);
        Assert.Equal("player", scenario.Steps[1].Target);
        Assert.Equal(70, scenario.Steps[1].Amount);

        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(
            """{ "steps": [{ "op": "damage", "amount": 3, "target": "camera" }] }""", "bad"));
        Assert.Contains("'target'", ex.Message);
    }

    [Fact]
    public void TheEffectOpParsesItsTargetAndScale()
    {
        // The effect name is never checked against the registry here: parsing stays content-free.
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "effect", "effect": " not_registered " },
              { "op": "effect", "effect": "x", "target": "player", "scale": 2.5 },
            ] }
            """, "tour");
        Assert.Equal("effect", scenario.Steps[0].Op);
        Assert.Equal("not_registered", scenario.Steps[0].Effect);
        Assert.Equal("mobs", scenario.Steps[0].Target);
        Assert.Equal(1f, scenario.Steps[0].Scale);
        Assert.Equal("player", scenario.Steps[1].Target);
        Assert.Equal(2.5f, scenario.Steps[1].Scale);
    }

    [Theory]
    [InlineData("""{ "op": "effect", "effect": "x", "target": "camera" }""", "'target'")]
    [InlineData("""{ "op": "effect", "target": "mobs" }""", "'effect'")]
    [InlineData("""{ "op": "effect", "effect": "  " }""", "'effect'")]
    [InlineData("""{ "op": "effect", "effect": "x", "scale": 0 }""", "'scale'")]
    [InlineData("""{ "op": "effect", "effect": "x", "scale": -1 }""", "'scale'")]
    [InlineData("""{ "op": "effect", "effect": "x", "scale": "2" }""", "'scale'")]
    public void TheEffectOpRejectsAnUnknownTarget(string step, string field)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "bad"));
        Assert.Contains(field, ex.Message);
        Assert.Contains("(effect)", ex.Message);
    }

    [Fact]
    public void SelectTakesAOneBasedHotbarSlot()
    {
        var scenario = VisualScenario.Parse(
            $$"""{ "steps": [{ "op": "select", "slot": 1 }, { "op": "select", "slot": {{Inventory.SlotCount}} }] }""", "tour");
        Assert.Equal("select", scenario.Steps[0].Op);
        Assert.Equal(1, scenario.Steps[0].Slot);
        Assert.Equal(Inventory.SlotCount, scenario.Steps[1].Slot);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "select" }] }""")]
    [InlineData("""{ "steps": [{ "op": "select", "slot": 0 }] }""")]
    [InlineData("""{ "steps": [{ "op": "select", "slot": 999 }] }""")]
    public void SelectRefusesASlotOffTheHotbar(string json)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains("(select)", ex.Message);
        Assert.Contains("'slot'", ex.Message);
    }

    [Fact]
    public void OutputFieldOverridesTheFolder()
    {
        var scenario = VisualScenario.Parse(
            """{ "output": "custom/dir", "steps": [] }""", "tour");
        Assert.Equal("custom/dir", scenario.OutputDir);
    }

    [Fact]
    public void ScriptedKeyboardPressAndRelease()
    {
        var keyboard = new ScriptedKeyboard();
        keyboard.Press([Key.W, Key.ShiftLeft]);

        Assert.True(keyboard.IsKeyPressed(Key.W));
        Assert.True(keyboard.IsKeyPressed(Key.ShiftLeft));
        Assert.False(keyboard.IsKeyPressed(Key.S));

        keyboard.ReleaseAll();
        Assert.False(keyboard.IsKeyPressed(Key.W));
    }

    [Fact]
    public void FlyStepDefaultsOnAndCanBeTurnedOff()
    {
        var on = VisualScenario.Parse("""{ "steps": [{ "op": "fly" }] }""", "tour");
        Assert.Equal("fly", on.Steps[0].Op);
        Assert.True(on.Steps[0].On);

        var off = VisualScenario.Parse("""{ "steps": [{ "op": "fly", "on": false }] }""", "tour");
        Assert.Equal("fly", off.Steps[0].Op);
        Assert.False(off.Steps[0].On);
    }

    [Fact]
    public void CreativeStepDefaultsOnAndCanBeTurnedOff()
    {
        var on = VisualScenario.Parse("""{ "steps": [{ "op": "creative" }] }""", "tour");
        Assert.Equal("creative", on.Steps[0].Op);
        Assert.True(on.Steps[0].On);

        var off = VisualScenario.Parse("""{ "steps": [{ "op": "creative", "on": false }] }""", "tour");
        Assert.Equal("creative", off.Steps[0].Op);
        Assert.False(off.Steps[0].On);
    }

    [Fact]
    public void LaunchNamesItsItemPointVelocityAndGravityAndNeedsTheVelocity()
    {
        var scenario = VisualScenario.Parse(
            """
            { "steps": [{ "op": "launch", "block": "item/bone", "pos": [4, 11, -6], "velocity": [0, 0.5, -2], "gravity": 0 },
                        { "op": "launch", "block": "item/bone", "pos": [4, 11, -6], "velocity": [1, 0, 0] }] }
            """, "tour");
        var step = scenario.Steps[0];
        Assert.Equal("launch", step.Op);
        Assert.Equal("item/bone", step.Block);
        Assert.Equal(new System.Numerics.Vector3(4f, 11f, -6f), step.Pos);
        Assert.Equal(new System.Numerics.Vector3(0f, 0.5f, -2f), step.Velocity);
        Assert.Equal(0f, step.Scale);
        // Full gravity unless the step says otherwise
        Assert.Equal(1f, scenario.Steps[1].Scale);

        var missing = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "launch", "block": "item/bone", "pos": [4, 11, -6] }] }""", "bad"));
        Assert.Contains("'velocity'", missing.Message);
    }

    [Fact]
    public void DropNamesItsBlockCountAndPointAndNeedsThePoint()
    {
        var scenario = VisualScenario.Parse("""{ "steps": [{ "op": "drop", "block": "stone", "count": 7, "pos": [4, 11, -6] }] }""", "tour");
        var step = scenario.Steps[0];
        Assert.Equal("drop", step.Op);
        Assert.Equal("stone", step.Block);
        Assert.Equal(7, step.Count);
        Assert.Equal(new System.Numerics.Vector3(4f, 11f, -6f), step.Pos);

        var missing = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "drop", "block": "stone" }] }""", "bad"));
        Assert.Contains("'pos'", missing.Message);
        var unknown = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "dance" }] }""", "bad"));
        Assert.Contains("drop", unknown.Message);
    }

    [Fact]
    public void PrimeNamesTheCellToPrimeAndTheUnknownOpErrorListsIt()
    {
        var scenario = VisualScenario.Parse("""{ "steps": [{ "op": "prime", "pos": [4, 11, -6] }] }""", "tour");
        Assert.Equal("prime", scenario.Steps[0].Op);
        Assert.Equal(new System.Numerics.Vector3(4f, 11f, -6f), scenario.Steps[0].Pos);

        var missing = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "prime" }] }""", "bad"));
        Assert.Contains("'pos'", missing.Message);
        var unknown = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Parse("""{ "steps": [{ "op": "dance" }] }""", "bad"));
        Assert.Contains("prime", unknown.Message);
    }

    [Theory]
    [InlineData("""{ "steps": [{ "op": "dance" }] }""", "dance")]
    [InlineData("""{ "steps": [{ "op": "teleport", "pos": [1, 2] }] }""", "exactly 3")]
    [InlineData("""{ "steps": [{ "op": "teleport" }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 0 }] }""", "'seconds'")]
    [InlineData("""{ "steps": [{ "op": "walk", "seconds": 1, "keys": ["Ww"] }] }""", "Ww")]
    [InlineData("""{ "steps": [{ }] }""", "'op'")]
    [InlineData("""{ "steps": [{ "op": "give" }] }""", "block")]
    [InlineData("""{ "steps": [{ "op": "give", "block": "stone", "rarity": "mythic" }] }""", "rarity")]
    public void BadStepsThrowNamingTheProblem(string json, string fragment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains(fragment, ex.Message);
    }

    [Fact]
    public void AGiveCanRollGearAtARarity()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "give", "block": "item/bronze_cap", "rarity": "Epic" },
              { "op": "give", "block": "item/bronze_cap" },
            ] }
            """, "tour");
        Assert.Equal(Rarity.Epic, scenario.Steps[0].Rarity);
        Assert.Null(scenario.Steps[1].Rarity);
    }

    [Fact]
    public void MissingFileThrowsNamingThePath()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => VisualScenario.Load("does/not/exist.json"));
        Assert.Contains("does/not/exist.json", ex.Message);
    }

    [Fact]
    public void EveryShippedScenarioLoadsAndShootsSomething()
    {
        // visual-examples/ is not copied to the build output: it sits in the game project
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OpenGLTest", "visual-examples")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var files = Directory.GetFiles(Path.Combine(dir.FullName, "OpenGLTest", "visual-examples"), "*.json",
            SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var scenario = VisualScenario.Load(file);
            Assert.True(scenario.Steps.Any(step => step.Op == "screenshot"), $"{file} takes no screenshot");
            // tools/perf-lab.ps1 reads only the profiler lines after a mark
            if (Path.GetFileName(Path.GetDirectoryName(file)) == "perf-lab")
                Assert.True(scenario.Steps.Any(step => step.Op == "mark"), $"{file} marks no phase");
        }
    }

    [Fact]
    public void GeneratedWikiNightShotsUseTheNightPhaseAtEveryCapture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OpenGLTest", "visual-examples")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var scenarioPath = Path.Combine(dir.FullName, "OpenGLTest", "visual-examples", "wiki-night.json");
        var contents = File.ReadAllText(scenarioPath);
        var match = Regex.Match(contents, @"VOXEL_TIME=(?<time>\d+(?:\.\d+)?)");
        Assert.True(match.Success, $"{scenarioPath} has no VOXEL_TIME header");
        var time = double.Parse(match.Groups["time"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var scenario = VisualScenario.Load(scenarioPath);

        foreach (var step in scenario.Steps)
        {
            if (step.Op == "wait")
            {
                time += step.Seconds;
                continue;
            }

            if (step.Op != "screenshot")
                continue;

            Console.WriteLine($"Wiki night capture {step.ShotName}: {time:F1}s, NightFactor {DayCycle.NightFactor(time):F3}");
            Assert.True(DayCycle.NightFactor(time) >= 0.99f,
                $"Wiki night screenshot '{step.ShotName}' occurs at lighting time {time:F1}s " +
                $"with NightFactor {DayCycle.NightFactor(time):F3}");
        }
    }

    [Fact]
    public void ACastStepParsesItsPartKeys()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "cast", "parts": [" element/fire ", "shape/projectile", "modifier/not_registered"] },
            ] }
            """, "tour");
        Assert.Equal("cast", scenario.Steps[0].Op);
        Assert.Equal(["element/fire", "shape/projectile", "modifier/not_registered"], scenario.Steps[0].Parts);
    }

    [Fact]
    public void AnAimStepLooksAtTheNearestLiveMobOfItsKind()
    {
        var scenario = VisualScenario.Parse(
            """{ "steps": [{ "op": "aim" }, { "op": "aim", "entity": "galeraptor" }, { "op": "raptor", "attack": "gust" }] }""", "duel");
        Assert.Null(scenario.Steps[0].Entity);
        Assert.Equal("galeraptor", scenario.Steps[1].Entity);
        // A swing is a timed tap that may walk meanwhile
        var swing = VisualScenario.Parse("""{ "steps": [{ "op": "swing", "seconds": 0.4 }, { "op": "swing", "seconds": 0.3, "keys": ["A"] }] }""", "tap");
        Assert.Empty(swing.Steps[0].Keys);
        Assert.Equal([Key.A], swing.Steps[1].Keys);
        Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse("""{ "steps": [{ "op": "swing" }] }""", "bad"));
        // A sandworm is told a move of its own, not just any phase
        Assert.Equal("leap", VisualScenario.Parse("""{ "steps": [{ "op": "sandworm", "move": "leap" }] }""", "worm").Steps[0].Text);
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "sandworm", "move": "retreat" }] }""", "bad"));

        // A forced raptor attack names one of its four
        Assert.True(Enum.TryParse<RaptorAttack>(scenario.Steps[2].Text, ignoreCase: true, out var forced) && forced == RaptorAttack.Gust);
        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "raptor", "attack": "carry" }] }""", "bad"));

        TestContent.EnsureLoaded();
        var eye = new Vector3(2f, 10f, -3f);
        var near = new Cloudgolem(EntityRegistry.Require(Cloudgolem.EntityName), eye + new Vector3(2f, -1f, 1f), spawnIn: false);
        var far = new Galeraptor(EntityRegistry.Require(Galeraptor.EntityName), eye + new Vector3(-6f, 4f, 5f), spawnIn: false);
        Mob[] mobs = [far, near];

        Assert.True(ScenarioAim.TryLookAt(eye, mobs, null, out var yaw, out var pitch));
        Assert.True(Vector3.Distance(Vector3Utils.FromYawPitch(yaw, pitch), Vector3.Normalize(near.Position - eye)) < 1e-3f);
        Assert.True(ScenarioAim.TryLookAt(eye, mobs, Galeraptor.EntityName, out yaw, out pitch));
        Assert.True(Vector3.Distance(Vector3Utils.FromYawPitch(yaw, pitch), Vector3.Normalize(far.Position - eye)) < 1e-3f);

        // The dead and the absent are not aimed at
        far.TakeDamage(far.Health);
        Assert.False(ScenarioAim.TryLookAt(eye, mobs, Galeraptor.EntityName, out _, out _));
        Assert.False(ScenarioAim.TryLookAt(eye, [], null, out _, out _));
    }

    [Fact]
    public void AChannelStepNeedsItsSecondsAndTakesAnOptionalSweepSpellAndShots()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "channel", "seconds": 1.5 },
              { "op": "channel", "seconds": 2, "yaw": -60, "pitch": 5, "parts": ["element/fire", "shape/beam"],
                "shots": 6, "shotAt": 0.5, "name": "sweep", "hideHud": true },
            ] }
            """, "tour");
        var hold = scenario.Steps[0];
        Assert.Null(hold.Yaw);
        Assert.Empty(hold.Parts);
        Assert.Equal(0, hold.Shots);

        var sweep = scenario.Steps[1];
        Assert.Equal((-60f, 5f), (sweep.Yaw, sweep.Pitch));
        Assert.Equal(["element/fire", "shape/beam"], sweep.Parts);
        Assert.Equal((6, 0.5f, "sweep", true), (sweep.Shots, sweep.ShotAt, sweep.ShotName, sweep.HideHud));

        Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "channel" }] }""", "bad"));
    }

    [Theory]
    [InlineData("""{ "op": "cast" }""")]
    [InlineData("""{ "op": "cast", "parts": [] }""")]
    [InlineData("""{ "op": "cast", "parts": "element/fire" }""")]
    [InlineData("""{ "op": "cast", "parts": ["element/fire", "  "] }""")]
    [InlineData("""{ "op": "cast", "parts": ["element/fire", 3] }""")]
    public void ACastStepWithoutPartsIsRefused(string step)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "bad"));
        Assert.Contains("(cast) needs 'parts'", ex.Message);
    }

    [Fact]
    public void AWaystoneStepParsesItsActionAndWhatThatActionNeeds()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "waystone", "action": "open", "pos": [4, 11, -2] },
              { "op": "waystone", "action": "type", "text": "Home" },
              { "op": "waystone", "action": "teleport", "row": 2 },
              { "op": "waystone", "action": "confirm" },
            ] }
            """, "tour");
        Assert.Equal(["open", "type", "teleport", "confirm"], scenario.Steps.Select(s => s.Action));
        Assert.Equal(new System.Numerics.Vector3(4, 11, -2), scenario.Steps[0].Pos);
        Assert.Equal("Home", scenario.Steps[1].Text);
        Assert.Equal(2, scenario.Steps[2].Row);
    }

    [Theory]
    [InlineData("""{ "op": "waystone" }""")]
    [InlineData("""{ "op": "waystone", "action": "fly" }""")]
    [InlineData("""{ "op": "waystone", "action": "open" }""")]
    [InlineData("""{ "op": "waystone", "action": "type" }""")]
    [InlineData("""{ "op": "waystone", "action": "teleport", "row": 0 }""")]
    public void AWaystoneStepMissingWhatItsActionNeedsIsRefused(string step)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "bad"));
        Assert.Contains("waystone", ex.Message);
    }

    [Fact]
    public void AWaypointStepParsesItsActionAndWhatThatActionNeeds()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "waypoint", "action": "create", "at": [640, 300] },
              { "op": "waypoint", "action": "name", "text": "Home" },
              { "op": "waypoint", "action": "delete", "row": 2 },
              { "op": "waypoint", "action": "take" },
            ] }
            """, "tour");
        Assert.Equal(["create", "name", "delete", "take"], scenario.Steps.Select(s => s.Action));
        Assert.Equal(new System.Numerics.Vector2(640, 300), scenario.Steps[0].Point);
        Assert.Equal("Home", scenario.Steps[1].Text);
        Assert.Equal(2, scenario.Steps[2].Row);
    }

    [Theory]
    [InlineData("""{ "op": "waypoint", "action": "fly" }""")]
    [InlineData("""{ "op": "waypoint", "action": "name" }""")]
    [InlineData("""{ "op": "waypoint", "action": "share" }""")]
    [InlineData("""{ "op": "waypoint", "action": "color", "row": 200 }""")]
    public void AWaypointStepMissingWhatItsActionNeedsIsRefused(string step)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "bad"));
        Assert.Contains("waypoint", ex.Message);
    }

    [Fact]
    public void ACompassStepParsesItsActionAndATogglesKind()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "compass", "action": "open" },
              { "op": "compass", "action": "toggle", "kind": "waystone" },
            ] }
            """, "tour");
        Assert.Equal(["open", "toggle"], scenario.Steps.Select(s => s.Action));
        Assert.Equal("waystone", scenario.Steps[1].Text);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse("""{ "steps": [{ "op": "compass", "action": "toggle" }] }""", "bad"));
        Assert.Contains("compass", ex.Message);
    }

    [Fact]
    public void AMenuStepParsesItsPageAndWhetherToFillTheSample()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "menu", "page": " Multiplayer ", "sample": true },
              { "op": "menu", "page": "close" },
            ] }
            """, "tour");
        Assert.Equal("multiplayer", scenario.Steps[0].Action);
        Assert.True(scenario.Steps[0].On);
        Assert.Equal("close", scenario.Steps[1].Action);
        Assert.False(scenario.Steps[1].On);
    }

    [Fact]
    public void AMenuStepOpensTheCharacterPageOnATabAndPosesIt()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "menu", "page": "character", "tab": "FacialHair", "character": { "rows": 2, "hex": "#12g", "yaw": 90 } },
              { "op": "menu", "page": "character" },
            ] }
            """, "character");
        Assert.Equal("facialhair", scenario.Steps[0].Tab);
        Assert.Equal(new CharacterPageStep(Rows: 2f, Hex: "#12g", Yaw: 90f), scenario.Steps[0].Character);
        Assert.Null(scenario.Steps[1].Character);
    }

    [Fact]
    public void AMenuStepsRevealPageIsHeldAtItsProgressOrPlayed()
    {
        var scenario = VisualScenario.Parse("""
            { "steps": [
              { "op": "menu", "page": "reveal", "progress": 0.25 },
              { "op": "menu", "page": "reveal" },
            ] }
            """, "reveal");
        Assert.Equal("reveal", scenario.Steps[0].Action);
        Assert.Equal(0.25f, scenario.Steps[0].Progress);
        Assert.Null(scenario.Steps[1].Progress);
    }

    [Theory]
    [InlineData("""{ "op": "menu" }""")]
    [InlineData("""{ "op": "menu", "page": "credits" }""")]
    public void AMenuStepWithoutAKnownPageIsRefused(string step)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            VisualScenario.Parse($$"""{ "steps": [{{step}}] }""", "bad"));
        Assert.Contains("menu", ex.Message);
    }
}
