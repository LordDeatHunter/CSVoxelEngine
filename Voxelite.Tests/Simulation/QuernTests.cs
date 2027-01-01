using System.Numerics;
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
    public void InsertTakesOneUnit()
    {
        var (_, querns, _) = QuernSetup();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        Assert.Equal(MalachiteChunk, querns.StateAt(0, 0, 0)!.InputId);
        Assert.False(querns.TryInsert(0, 0, 0, MalachiteChunk));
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
    public void BrokenQuernDropsWaitingInput()
    {
        var (_, querns, drops) = QuernSetup();
        Assert.True(querns.TryInsert(0, 0, 0, MalachiteChunk));
        querns.NotifyBlockRemoved(0, 0, 0, drops);
        Assert.Null(querns.StateAt(0, 0, 0));
        Assert.Contains(drops.Drops, d => d.BlockId == MalachiteChunk);
    }
}
