using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Chests;

/// <summary>Tower chests (BT-5).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TowerChestTests
{
    public TowerChestTests() => TestContent.EnsureLoaded();

    private static ushort Tower => ContentRegistry.RequireBlock("tower_chest").Id;
    private static ChestProfile Profile => BlockType.ById[Tower]!.Chest!;

    [Fact]
    public void ATowerChestRollsTheSameContentsOpenedAsBrokenUnopenedAndHoldsNoStateUntilUsed()
    {
        var state = (byte)(ChestStates.Generated(5) | 2);

        var (manager, center) = MeshTestWorld.WalledArea(Vector3.Zero);
        center.SetBlockRaw(4, 4, 4, Tower, state);
        var chests = new ChestManager();
        Assert.Equal(0, chests.Count);
        Assert.Null(chests.Peek(4, 4, 4));

        var chest = chests.Open(manager, 4, 4, 4)!;
        var shown = Enumerable.Range(0, chest.SlotCount).Select(i => chest[i]).Where(s => !s.IsEmpty)
            .SelectMany(s => Enumerable.Repeat(s.Id, s.Count)).OrderBy(i => i).ToList();
        Assert.NotEmpty(shown);

        var broken = new ChestManager();
        var drops = new DropManager();
        broken.NotifyBlockRemoved(4, 4, 4, Profile, state, drops);
        var spilled = drops.Drops.ItemIds().OrderBy(i => i).ToList();

        Assert.Equal(shown, spilled);
    }
}
