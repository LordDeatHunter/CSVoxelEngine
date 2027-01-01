using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>The authoritative fishing rules.</summary>
public sealed class FishingManagerTests
{
    public FishingManagerTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const int WaterCells = 4;
    private static readonly Vector3 DownAndOut = Vector3.Normalize(new Vector3(0.15f, -1f, 0f));

    private readonly ChunkManager _chunks = MobTestWorld.Pool(WaterCells);
    private readonly DropManager _drops = new();
    private readonly List<Animal> _wildlife = [];
    private int _inventoryChanges;

    private FishingManager NewManager() => new(_ => _inventoryChanges++, new Random(11));

    private static PlayerContext Angler(Inventory inventory, float x = 2f) => new(inventory)
    {
        PlayerId = 4,
        Eye = new Vector3(x, WaterCells + 3.5f, 8.5f),
        ViewDirection = DownAndOut,
    };

    private void Run(FishingManager manager, float seconds, Func<bool>? until = null)
    {
        for (var t = 0f; t < seconds && until?.Invoke() != true; t += Dt)
            manager.Update(Dt, _chunks, _wildlife, _drops);
    }

    // Casts from angler and waits for the lure to settle on the water
    private FishingLure CastAndSettle(FishingManager manager, PlayerContext angler)
    {
        Assert.True(manager.Cast(angler, 0.3f, _chunks));
        var lure = manager.LureOf(angler.PlayerId)!;
        Run(manager, 6f, () => lure.InWater && lure.FloatSeconds > FishingConfig.LureSettleSeconds);
        Assert.True(lure.InWater, $"the lure never floated (at {lure.Position})");
        return lure;
    }

    private Fish CodUnder(FishingLure lure, float across = 0f)
    {
        var cod = (Fish)WildlifeSpecies.Create(EntityRegistry.Require(Fish.CodName),
            new Vector3(lure.Position.X + across, 2f, lure.Position.Z), spawnIn: false);
        _wildlife.Add(cod);
        return cod;
    }

    private static Inventory Baited(int count, out ushort bait)
    {
        var inventory = FishingFixture.HoldingRod();
        bait = FishingFixture.Baits[0].Id;
        inventory.Add(bait, count, autoEquip: false);
        Assert.True(RodBaiting.Apply(inventory, bait));
        return inventory;
    }

    // Plays the bar as a player would: the buttons steer the marker toward target
    private void Steer(FishingManager manager, PlayerContext angler, float target)
    {
        for (var t = 0f; t < 30f && manager.IsPlaying(angler.PlayerId); t += Dt)
        {
            var marker = manager.BarOf(angler.PlayerId)!.Value.Marker;
            manager.SetInput(angler.PlayerId, marker > target, marker < target);
            manager.Update(Dt, _chunks, _wildlife, _drops);
        }
    }

    [Fact]
    public void ACastNeedsARodInHandAndOneLineAtATime()
    {
        var manager = NewManager();
        Assert.False(manager.Cast(Angler(Inventory.Empty()), 1f, _chunks));
        Assert.Empty(manager.Lures);

        var angler = Angler(Baited(3, out var bait));
        Assert.True(manager.Cast(angler, 0.5f, _chunks));
        Assert.False(manager.Cast(angler, 0.5f, _chunks), "a second line went out");
        var lure = Assert.Single(manager.Lures);
        Assert.Equal(angler.PlayerId, lure.OwnerId);
        Assert.Equal(bait, lure.BaitId);
    }

    [Fact]
    public void WinningTheFightLandsTheFishAsItemsAndEatsOneBait()
    {
        var manager = NewManager();
        var inventory = Baited(2, out var bait);
        var angler = Angler(inventory);
        var lure = CastAndSettle(manager, angler);
        var cod = CodUnder(lure);
        Assert.True(manager.ForceBite(angler.PlayerId, _wildlife));
        Assert.True(lure.IsBitten);

        Steer(manager, angler, 0f);

        Assert.Equal(FishingOutcome.Caught, manager.BarOf(angler.PlayerId)?.Outcome);
        Assert.NotEmpty(_drops.Drops);
        Assert.True(cod.IsDying);
        Assert.Equal(new RodBait(bait, 1), RodBait.Of(RodBait.HeldRod(inventory)));
        Assert.True(_inventoryChanges > 0, "the angler's client was never told its rod changed");
        Assert.Null(manager.LureOf(angler.PlayerId));

    }
}
