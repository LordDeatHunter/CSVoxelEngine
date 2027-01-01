using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Barrels;

/// <summary>What a barrel does to its contents, and that a save and the wire hand on all of them.</summary>
public sealed class BarrelTests
{
    public BarrelTests() => TestContent.EnsureLoaded();

    private static readonly Vector3 Cell = new(4, 2, 4);

    private static BlockType Block => ContentRegistry.RequireBlock("barrel");

    // The recipe that turns the liquid, and one that soaks an item in what it makes
    private static BarrelRecipe Steep => ContentRegistry.BarrelRecipes.First(r => r.ResultId == 0);
    private static BarrelRecipe Tan => ContentRegistry.BarrelRecipes.First(r => r.ResultId != 0 && r.Liquid == Steep.ResultLiquid);

    // Half turned water with an input still soaking: two liquids, an item and a run under way
    private static BarrelContents MidRun => new([new BarrelFill(Steep.Liquid, 2 * Steep.LiquidMl), new BarrelFill(Steep.ResultLiquid, Steep.ResultMl)],
        [new BarrelStack(Steep.InputId, 1)], 0.4f);

    [Fact]
    public void ARunTurnsEveryUnitAndItsShareOfTheLiquidAndNothingElse()
    {
        var water = new BarrelContents([new BarrelFill(Steep.Liquid, 3 * Steep.LiquidMl)], []);
        var soaking = BarrelRules.Insert(BarrelRules.Insert(water, Steep.InputId), Steep.InputId);
        Assert.Equal(Steep.LiquidMl, BarrelRules.DrainableMl(soaking, Steep.Liquid));

        var nearly = BarrelRules.Step(soaking, Steep.Seconds * 0.99f);
        Assert.Equal(2, nearly.CountOf(Steep.InputId));
        var turned = BarrelRules.Step(nearly, Steep.Seconds * 0.02f);
        Assert.Equal((0, Steep.LiquidMl, 2 * Steep.ResultMl, 0f),
            (turned.CountOf(Steep.InputId), turned.MlOf(Steep.Liquid), turned.MlOf(Steep.ResultLiquid), turned.Progress));

        var bath = new BarrelContents([new BarrelFill(Tan.Liquid, Tan.LiquidMl)], [new BarrelStack(Tan.InputId, 1)]);
        var tanned = BarrelRules.Step(bath, Tan.Seconds);
        Assert.Equal(new BarrelContents([], [new BarrelStack(Tan.ResultId, Tan.ResultCount)]), tanned);
    }

    [Fact]
    public void PowderAndLiquidKeepEachOtherOut()
    {
        var profile = Block.Barrel!;
        var powder = profile.Stores[0];
        var dry = new BarrelContents([], [new BarrelStack(powder.ItemId, powder.Cap - 1)]);
        Assert.Null(BarrelRules.WhyNotInsert(dry, profile, powder.ItemId));
        Assert.NotNull(BarrelRules.WhyNotInsert(BarrelRules.Insert(dry, powder.ItemId), profile, powder.ItemId));
        Assert.NotNull(BarrelRules.WhyNotPour(dry, profile, Steep.Liquid, 1));
        Assert.NotNull(BarrelRules.WhyNotInsert(new BarrelContents([new BarrelFill(Steep.Liquid, 1)], []), profile, powder.ItemId));
    }

    [Fact]
    public void ASaveTheWireAndACarriedItemKeepEverythingInIt()
    {
        var barrels = new BarrelManager();
        barrels.Ensure(Cell, Block.Id).Contents = MidRun;
        var saved = new BarrelManager();
        Assert.Equal(0, saved.Restore(barrels.Capture(), null));
        Assert.Equal(MidRun, saved.StateAt(4, 2, 4)!.Contents);

        using var writer = new PacketWriter(NetMessage.StationState);
        barrels.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        var mirror = new BarrelManager();
        mirror.ReadNet(reader);
        Assert.Equal(MidRun, mirror.StateAt(4, 2, 4)!.Contents);

        var dropped = new List<string>();
        var data = InventorySaveCodec.ExportInstance(BarrelManager.Carried(Block.Barrel!, MidRun), dropped);
        Assert.Equal(MidRun, InventorySaveCodec.ImportInstance(1, data!, dropped)!.Get<BarrelContents>());
        Assert.Empty(dropped);
    }

    [Fact]
    public void AVatOfAnOlderSaveComesBackAsABarrelWithItsBatch()
    {
        var vat = new StationSaveData.VatData { Cell = [4, 2, 4], Block = "block/tanning_vat", Water = true, Bark = 2, Hides = 2 };
        var barrels = new BarrelManager();
        Assert.Equal(0, barrels.Restore(null, [vat]));
        var state = barrels.StateAt(4, 2, 4)!;
        Assert.Equal(Block.Id, state.BlockId);
        Assert.Equal(2 * Tan.ResultCount, BarrelRules.Finished(state.Contents).Count);
        Assert.Equal(2 * Steep.ResultMl, state.Contents.MlOf(Steep.ResultLiquid));
    }
}
