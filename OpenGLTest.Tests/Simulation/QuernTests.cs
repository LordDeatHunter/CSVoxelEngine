using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class QuernTests
{
    public QuernTests() => TestContent.EnsureLoaded();

    private static ushort MalachiteChunk => ContentRegistry.RequireItem("malachite_ore").Id;
    private static ushort CrushedCopper => ContentRegistry.RequireItem("crushed_copper").Id;
    private static ushort Quern => ContentRegistry.RequireBlock("quern").Id;
    private static ushort Cobblestone => ContentRegistry.RequireBlock("cobblestone").Id;
    private static ushort Branch => ContentRegistry.RequireItem("branch").Id;

    // No power block anywhere: a quern turns only by hand
    private static PowerManager NoPower => new();

    private static (ChunkManager Manager, QuernManager Querns, DropManager Drops) QuernSetup()
    {
        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        center.SetBlockRaw(0, 0, 0, Quern, 0);
        var querns = new QuernManager();
        var drops = new DropManager();
        querns.Ensure(0, 0, 0);
        return (manager, querns, drops);
    }

    [Fact]
    public void NonCrushableHasNoRecipe()
    {
        Assert.Null(ContentRegistry.CrushRecipeForInput(Branch));
    }

    [Fact]
    public void QuernCraftConsumesPools()
    {
        var recipe = ContentRegistry.RecipeByName("quern");
        Assert.NotNull(recipe);
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Cobblestone, 20));
        Assert.True(inventory.Add(Branch, 1));
        Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(recipe.ResultCount, inventory.CountFor(Quern));
        Assert.Equal(0, inventory.CountFor(Cobblestone));
        Assert.Equal(0, inventory.CountFor(Branch));
    }

    [Fact]
    public void InsertRefusesNonCrushable()
    {
        var (_, querns, _) = QuernSetup();
        Assert.False(querns.TryInsert(0, 0, 0, Branch));
        Assert.False(querns.StateAt(0, 0, 0)!.HasInput);
    }

    [Fact]
    public void InsertTakesOneUnit()
    {
        var (_, querns, _) = QuernSetup();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        Assert.Equal(MalachiteChunk, querns.StateAt(0, 0, 0)!.InputId);
        Assert.False(querns.TryInsert(0, 0, 0, MalachiteChunk));
    }

    [Fact]
    public void AHandsTurnMakesOneRotationAtTheSpeedOfAShaftAtSpeedOne()
    {
        var (manager, querns, drops) = QuernSetup();
        querns.StartSpin(0, 0, 0);
        Assert.True(querns.IsSpinning(0, 0, 0));
        const float half = 0.5f / PowerConfig.RevolutionsPerSecond;
        querns.Update(half, manager, drops, NoPower);
        Assert.True(querns.IsSpinning(0, 0, 0));
        Assert.Equal(MathF.PI, querns.StateAt(0, 0, 0)!.Angle, precision: 4);
        querns.Update(half, manager, drops, NoPower);
        Assert.False(querns.IsSpinning(0, 0, 0));
    }

    [Fact]
    public void StartSpinWhileSpinningKeepsOneRotation()
    {
        var (manager, querns, drops) = QuernSetup();
        querns.StartSpin(0, 0, 0);
        querns.StartSpin(0, 0, 0);
        querns.Update(QuernManager.FullRotationSeconds, manager, drops, NoPower);
        Assert.False(querns.IsSpinning(0, 0, 0));
    }

    [Fact]
    public void CompletedSpinKeepsTopVisible()
    {
        var (manager, querns, drops) = QuernSetup();
        querns.StartSpin(0, 0, 0);
        querns.Update(QuernManager.FullRotationSeconds, manager, drops, NoPower);
        Assert.False(querns.IsSpinning(0, 0, 0));
        Assert.NotNull(querns.StateAt(0, 0, 0));
        Assert.Equal(0f, querns.StateAt(0, 0, 0)!.Angle, precision: 5);
        Assert.Single(querns.QuernView());
    }

    [Fact]
    public void FullRotationEventuallyCrushes()
    {
        var (manager, querns, drops) = QuernSetup();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        for (var i = 0; i < 40 && querns.StateAt(0, 0, 0)?.HasInput == true; i++)
        {
            querns.StartSpin(0, 0, 0);
            querns.Update(QuernManager.FullRotationSeconds, manager, drops, NoPower);
        }
        Assert.False(querns.StateAt(0, 0, 0)?.HasInput == true);
        Assert.Contains(drops.Drops, d => d.BlockId == CrushedCopper);
        Assert.NotNull(querns.StateAt(0, 0, 0));
        Assert.False(querns.StateAt(0, 0, 0)!.HasInput);
        Assert.Single(querns.QuernView());
    }

    [Fact]
    public void ATurnGrindsOnceAtTheQuernAndTheProductComingOutSoundsOnce()
    {
        var (manager, querns, drops) = QuernSetup();
        var heard = new List<(string Group, Vector3 At)>();
        querns.PlaySound = (group, at) => heard.Add((group, at));
        var middle = new Vector3(0.5f);

        // One grind per turn, however often the turning quern is clicked, and no finish from an empty one
        querns.StartSpin(0, 0, 0);
        querns.StartSpin(0, 0, 0);
        querns.Update(QuernManager.FullRotationSeconds, manager, drops, NoPower);
        Assert.Equal((SfxLibrary.QuernGrindGroup, middle), Assert.Single(heard));

        heard.Clear();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        var turns = 0;
        for (; turns < 40 && querns.StateAt(0, 0, 0)?.HasInput == true; turns++)
        {
            querns.StartSpin(0, 0, 0);
            querns.Update(QuernManager.FullRotationSeconds, manager, drops, NoPower);
        }
        Assert.Equal(turns, heard.Count(sound => sound.Group == SfxLibrary.QuernGrindGroup));
        Assert.Equal((SfxLibrary.QuernDoneGroup, middle), Assert.Single(heard, sound => sound.Group == SfxLibrary.QuernDoneGroup));
        Assert.Equal(SfxLibrary.QuernDoneGroup, heard[^1].Group);
    }

    [Fact]
    public void AQuernUnderAnUprightTurningBlockTurnsByItselfAtTheBlocksSpeed()
    {
        var (manager, querns, drops) = QuernSetup();
        var crank = ContentRegistry.RequireBlock("hand_crank");
        var power = new PowerManager();
        // A crank lying west-east on top turns, but it shows the quern no upright end: no drive
        manager.ChunkAt(0, 1, 0)!.SetBlockRaw(0, 1, 0, crank.Id, 2);
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        power.Crank(manager, (0, 1, 0));
        power.Update(0.05f, manager, authoritative: true);
        Assert.True(power.SpeedAt((0, 1, 0)) > 0f);
        querns.Update(0.05f, manager, drops, power);
        Assert.False(querns.IsSpinning(0, 0, 0));

        // Stood upright, still: no drive either
        manager.ChunkAt(0, 1, 0)!.SetBlockRaw(0, 1, 0, crank.Id, Placement.UprightHollow);
        power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        querns.Update(0.05f, manager, drops, power);
        Assert.False(querns.IsSpinning(0, 0, 0));

        // Upright and turning: the quern turns as fast as the crank does, slower as the crank runs down
        power.Crank(manager, (0, 1, 0));
        float TurnedIn(float seconds)
        {
            var before = querns.StateAt(0, 0, 0)!.Angle;
            querns.Update(seconds, manager, drops, power);
            return querns.StateAt(0, 0, 0)!.Angle - before;
        }
        power.Update(0.05f, manager, authoritative: true);
        var fast = TurnedIn(0.1f);
        Assert.Equal(power.SpeedAt((0, 1, 0)) * PowerConfig.RevolutionsPerSecond * MathF.Tau * 0.1f, fast, precision: 4);
        power.Update(PowerConfig.CrankSpinSeconds * 0.7f, manager, authoritative: true);
        var slow = TurnedIn(0.1f);
        Assert.InRange(slow, 0.001f, fast * 0.5f);
        Assert.Equal(power.SpeedAt((0, 1, 0)) * PowerConfig.RevolutionsPerSecond * MathF.Tau * 0.1f, slow, precision: 4);

        // It stops with the crank, where it is, and a hand's turn takes it on to the end of that rotation only
        power.Update(PowerConfig.CrankSpinSeconds, manager, authoritative: true);
        Assert.Equal(0f, TurnedIn(0.1f));
        Assert.False(querns.IsSpinning(0, 0, 0));
        Assert.True(querns.StateAt(0, 0, 0)!.Angle > 0f);
        querns.StartSpin(0, 0, 0);
        querns.Update(QuernManager.FullRotationSeconds, manager, drops, power);
        Assert.False(querns.IsSpinning(0, 0, 0));

        // And it keeps crushing what it is given by itself, by the hand's roll, until the crank runs down
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        for (var i = 0; i < 40 && querns.StateAt(0, 0, 0)!.HasInput; i++)
        {
            power.Crank(manager, (0, 1, 0));
            power.Update(0.05f, manager, authoritative: true);
            querns.Update(QuernManager.FullRotationSeconds / 2f, manager, drops, power);
        }
        Assert.Contains(drops.Drops, d => d.BlockId == CrushedCopper);
    }

    [Fact]
    public void AQuernAtTheEndOfAnyTurningBlockTurnsButOneBesideItsSideDoesNot()
    {
        var (manager, querns, drops) = QuernSetup();
        var crank = ContentRegistry.RequireBlock("hand_crank");
        const byte alongX = 2, alongZ = 0;

        bool TurnsWith(byte state)
        {
            manager.ChunkAt(1, 0, 0)!.SetBlockRaw(1, 0, 0, crank.Id, state);
            var power = new PowerManager();
            power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
            power.Crank(manager, (1, 0, 0));
            power.Update(0.05f, manager, authoritative: true);
            return power.QuernSpeed((0, 0, 0)) > 0f;
        }

        Assert.True(TurnsWith(alongX), "a crank pointing its end at the quern did not drive it");
        Assert.False(TurnsWith(alongZ), "a crank lying across the quern's side drove it");
        manager.ChunkAt(1, 0, 0)!.SetBlockRaw(1, 0, 0, crank.Id, alongX);
        var driven = new PowerManager();
        driven.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        driven.Crank(manager, (1, 0, 0));
        driven.Update(0.05f, manager, authoritative: true);
        querns.Update(0.05f, manager, drops, driven);
        Assert.True(querns.IsSpinning(0, 0, 0));
    }

    [Fact]
    public void BrokenQuernDropsWaitingInput()
    {
        var (_, querns, drops) = QuernSetup();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        querns.NotifyBlockRemoved(0, 0, 0, drops);
        Assert.Null(querns.StateAt(0, 0, 0));
        Assert.Contains(drops.Drops, d => d.BlockId == MalachiteChunk);
    }
}
