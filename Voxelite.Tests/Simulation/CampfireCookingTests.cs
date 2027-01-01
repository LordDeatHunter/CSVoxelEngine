using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class CampfireCookingTests
{
    public CampfireCookingTests() => TestContent.EnsureLoaded();

    private static ushort Mudball => ContentRegistry.RequireItem("mudball").Id;
    private static ushort MudBrick => ContentRegistry.RequireItem("mud_brick").Id;
    private static ushort BranchPile => ContentRegistry.RequireBlock("branch_pile").Id;

    private static ChunkManager LitPile(out CampfireManager fires, out DropManager drops, byte state = 4)
    {
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(0, 0, 0, BranchPile, state);

        fires = new CampfireManager();
        drops = new DropManager();
        Assert.True(fires.Ignite(0, 0, 0));
        return manager;
    }

    [Fact]
    public void CookingFinishesIntoOutputAndStaysForPickup()
    {
        var manager = LitPile(out var fires, out var drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, Mudball));
        fires.Update(12f, manager, drops);
        var slot = Assert.Single(fires.CookingAt(0, 0, 0)!);
        Assert.True(slot.IsDone);
        var view = Assert.Single(fires.CookingView().ToArray());
        Assert.Equal(MudBrick, view.ItemId);
        Assert.True(view.Done);
        Assert.Empty(drops.Drops);

        var collected = fires.CollectFinished(0, 0, 0);
        Assert.Equal([MudBrick], collected);
        Assert.Null(fires.CookingAt(0, 0, 0));
    }

    [Fact]
    public void ExtinguishDropsUncookedInput()
    {
        var manager = LitPile(out var fires, out var drops, state: 1);
        fires.Update(CampfireManager.BurnSeconds - 5f, manager, drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, Mudball));
        fires.Update(CampfireManager.BurnSeconds, manager, drops);
        Assert.False(fires.IsLit(0, 0, 0));
        Assert.Contains(drops.Drops, d => d.BlockId == Mudball);
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == MudBrick);
    }

    [Fact]
    public void FinishedOutputDropsOnExtinguish()
    {
        var manager = LitPile(out var fires, out var drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, Mudball));
        fires.Update(12f, manager, drops);
        Assert.True(fires.CookingAt(0, 0, 0)![0].IsDone);
        for (var i = 0; i < 4; i++)
            fires.Update(CampfireManager.BurnSeconds, manager, drops);
        Assert.False(fires.IsLit(0, 0, 0));
        Assert.Contains(drops.Drops, d => d.BlockId == MudBrick);
    }

    [Fact]
    public void ABurntStickLeavesItsAshOnlyOnceItHasCrumbledEvenAcrossASave()
    {
        var manager = LitPile(out var fires, out var drops, state: 1);
        fires.Update(CampfireManager.BurnSeconds, manager, drops);
        Assert.False(fires.IsLit(0, 0, 0));
        Assert.Single(fires.CrumblingView());
        Assert.Empty(drops.Drops);

        var reopened = new CampfireManager();
        Assert.Equal(0, reopened.Restore(fires.Capture()));
        reopened.Update(CampfireConfig.CrumbleSeconds, manager, drops);
        var ash = ContentRegistry.RequireItem("ash").Id;
        Assert.Equal(CampfireManager.AshPerExtinguish, drops.Drops.Where(d => d.BlockId == ash).Sum(d => d.Count));
        reopened.Update(CampfireConfig.CrumbleSeconds, manager, drops);
        Assert.Equal(CampfireManager.AshPerExtinguish, drops.Drops.Where(d => d.BlockId == ash).Sum(d => d.Count));
    }

    [Fact]
    public void AStickLaidOnAFireBurnsFirstAndTheOneBelowGoesOnFromWhereItWas()
    {
        var manager = LitPile(out var fires, out var drops, state: 2);
        fires.Update(CampfireManager.BurnSeconds / 2f, manager, drops);
        var fuel = fires.FuelSecondsAt(0, 0, 0, 2)!.Value;
        var charred = fires.CharredView().Single(s => s.Stick == 1).Charred;

        manager.ChunkAt(0, 0, 0)!.SetStateAt(Vector3.Zero, 3, manager);
        fires.Update(0.01f, manager, drops);
        Assert.Equal(fuel + CampfireManager.BurnSeconds, fires.FuelSecondsAt(0, 0, 0, 3)!.Value, 0.1f);
        Assert.True(fires.CharredView().Single(s => s.Stick == 2).Charred < charred);

        fires.Update(CampfireManager.BurnSeconds, manager, drops);
        Assert.Equal(charred, fires.CharredView().Single(s => s.Stick == 1).Charred, 0.01f);

        // A client's mirror shows the same sticks, the crumbling one too
        manager.ChunkAt(0, 0, 0)!.SetStateAt(Vector3.Zero, 3, manager);
        fires.Update(0.01f, manager, drops);
        using var writer = new PacketWriter(NetMessage.StationState);
        fires.WriteNet(writer);
        var mirror = new CampfireManager();
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        mirror.ReadNet(reader);
        Assert.Equal(fires.CharredView().ToList(), mirror.CharredView().ToList());
        Assert.Equal(fires.CrumblingView().ToList(), mirror.CrumblingView().ToList());
        Assert.NotEmpty(mirror.CrumblingView());
    }

    [Fact]
    public void ManualBreakDropsUncookedInput()
    {
        LitPile(out var fires, out var drops);
        Assert.True(fires.TryPlaceFood(0, 0, 0, Mudball));
        fires.NotifyBlockRemoved(0, 0, 0, drops);
        Assert.Contains(drops.Drops, d => d.BlockId == Mudball);
        Assert.Null(fires.CookingAt(0, 0, 0));
    }
}
