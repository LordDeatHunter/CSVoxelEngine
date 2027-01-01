using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Smithing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Smithing;

/// <summary>
/// The coke oven's one core rule (a full one beats a covered log pile and gives no less charcoal) and that nothing put into
/// one is lost: over a save, a station file from before there were ovens, and a break.
/// </summary>
public sealed class CokeOvenTests
{
    private static readonly Vector3 Anchor = new(2, 2, 2);

    public CokeOvenTests() => TestContent.EnsureLoaded();

    private static BlockType Oven => BlockType.Types.Values.Single(t => t.CokeOven != null);

    private static DryBurnRecipe LogRecipe => ContentRegistry.DryBurnRecipeForInput(ContentRegistry.Tags["log"].First())!;

    private static (ChunkManager Chunks, CokeOvenManager Ovens, DropManager Drops) FullOven(DryBurnRecipe recipe)
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(chunks, Anchor, 0, Oven, new HashSet<Vector3>());
        var ovens = new CokeOvenManager();
        ovens.Ensure(Anchor, 0, Oven.Id);
        while (ovens.TryLoad(Anchor, recipe.InputId))
        {
        }
        var fuel = ItemRegistry.All.Where(i => i.FuelSeconds > 0f && i.LiquidId == 0).MaxBy(i => i.FuelSeconds)!;
        while (ovens.TryAddFuel(Anchor, fuel))
        {
        }
        return (chunks, ovens, new DropManager());
    }

    [Fact]
    public void AFullOvenBeatsACoveredPileOfAsManyLogsAndGivesNoLessCharcoalEvenWithAFullTrough()
    {
        var recipe = LogRecipe;
        var (chunks, ovens, drops) = FullOven(recipe);
        var state = ovens.StateAt(Anchor)!;
        state.LiquidMl = state.Profile.TankMl;
        var logs = state.Load;
        var pileSeconds = CharcoalConfig.SmolderBaseSeconds + CharcoalConfig.SmolderSecondsPerLog * logs;
        Assert.True(state.BatchSeconds < pileSeconds, $"{logs} logs: the oven takes {state.BatchSeconds} s, a pile {pileSeconds} s");

        Assert.True(ovens.Ignite(Anchor));
        ovens.Update(state.BatchSeconds, chunks, drops);

        var output = new List<ushort>();
        Assert.True(ovens.TryCollect(Anchor, output));
        Assert.True(output.Count >= logs, $"{logs} logs left {output.Count} charcoal");
        Assert.Equal(state.Profile.TankMl, state.LiquidMl);
    }

    [Fact]
    public void ABurningOvenSurvivesASaveAndAnOldStationFileHasNone()
    {
        var (chunks, ovens, drops) = FullOven(LogRecipe);
        ovens.Ignite(Anchor);
        ovens.Update(5f, chunks, drops);
        var before = ovens.StateAt(Anchor)!;
        before.LiquidMl = 1;

        var file = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { CokeOvens = ovens.Capture() }))!;
        var restored = new CokeOvenManager();
        Assert.Equal(0, restored.Restore(file.CokeOvens));
        var after = restored.StateAt(Anchor)!;
        Assert.Equal((before.InputId, before.Load, before.FuelItemId, before.Fuel, before.Lit, before.LiquidMl),
            (after.InputId, after.Load, after.FuelItemId, after.Fuel, after.Lit, after.LiquidMl));
        Assert.Equal((before.Progress, before.BurnLeft), (after.Progress, after.BurnLeft));

        var old = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData()))!;
        var empty = new CokeOvenManager();
        Assert.Equal(0, empty.Restore(old.CokeOvens));
        Assert.False(empty.HasAny);
    }

    [Fact]
    public void ABrokenOvenDropsItsLoadAndFuel()
    {
        var (_, ovens, drops) = FullOven(LogRecipe);
        var state = ovens.StateAt(Anchor)!;
        ovens.NotifyBlockRemoved(Anchor, Anchor, drops);
        Assert.Equal(state.Load, drops.Drops.CountOf(state.InputId));
        Assert.Equal(state.Fuel, drops.Drops.CountOf(state.FuelItemId));
        Assert.Null(ovens.StateAt(Anchor));
    }
}
