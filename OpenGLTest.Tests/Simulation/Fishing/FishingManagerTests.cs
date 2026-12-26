using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fishing;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>
/// The authoritative fishing rules: a cast needs a rod in hand and one line at a time, the line cannot be reeled in
/// during a fight, a won fight lands the fish as items and eats one bait, a lost one spooks the fish and leaves the lure
/// out, and bait widens the reach a floating lure draws fish from.
/// </summary>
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
    public void TheLineCannotBeReeledInDuringAFightButCanOutsideOne()
    {
        var manager = NewManager();
        var angler = Angler(FishingFixture.HoldingRod());
        var lure = CastAndSettle(manager, angler);
        CodUnder(lure);
        Assert.True(manager.ForceBite(angler.PlayerId, _wildlife));

        Assert.False(manager.Reel(angler));
        Assert.Same(lure, manager.LureOf(angler.PlayerId));

        manager.SetInput(angler.PlayerId, false, true);
        Run(manager, 10f, () => !manager.IsPlaying(angler.PlayerId));
        Assert.True(manager.Reel(angler));
        Assert.Null(manager.LureOf(angler.PlayerId));
        Assert.Empty(manager.Lures);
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

    [Fact]
    public void LosingTheFightSpooksTheFishAndLeavesTheLureOutForTheNext()
    {
        var manager = NewManager();
        var inventory = Baited(2, out var bait);
        var angler = Angler(inventory);
        var lure = CastAndSettle(manager, angler);
        var cod = CodUnder(lure);
        Assert.True(manager.ForceBite(angler.PlayerId, _wildlife));

        manager.SetInput(angler.PlayerId, false, true);
        Run(manager, 10f, () => !manager.IsPlaying(angler.PlayerId));

        Assert.Equal(FishingOutcome.Snapped, manager.BarOf(angler.PlayerId)?.Outcome);
        Assert.False(cod.IsHooked);
        Assert.False(cod.IsDying);
        Assert.False(cod.TakesLure, "a spooked fish came straight back for the lure");
        Assert.Same(lure, manager.LureOf(angler.PlayerId));
        Assert.False(lure.IsBitten);
        Assert.Empty(_drops.Drops);
        Assert.Equal(new RodBait(bait, 2), RodBait.Of(RodBait.HeldRod(inventory)));
    }

    [Fact]
    public void BaitWidensTheReachAFloatingLureDrawsFishFrom()
    {
        var bait = FishingFixture.Baits.OrderByDescending(b => b.Bait!.Range).First();
        Assert.True(bait.Bait!.Range > 1f, "no bait widens the reach");
        var between = FishingConfig.LureRangeBlocks * (1f + bait.Bait.Range) / 2f;

        bool Draws(bool baited)
        {
            _wildlife.Clear();
            var inventory = FishingFixture.HoldingRod();
            if (baited)
            {
                inventory.Add(bait.Id, 1, autoEquip: false);
                Assert.True(RodBaiting.Apply(inventory, bait.Id));
            }
            var manager = NewManager();
            var angler = Angler(inventory, x: 1.2f);
            var lure = CastAndSettle(manager, angler);
            var cod = CodUnder(lure, across: between);
            Run(manager, FishingConfig.AttractIntervalSeconds * 3f, () => cod.IsLured);
            return cod.IsLured;
        }

        Assert.False(Draws(baited: false), "a bare hook drew a fish beyond its reach");
        Assert.True(Draws(baited: true), "the bait drew no fish within its wider reach");
    }

    // Every kind, the bottom-hugging catfish too: a drawn fish leaves its cruising height over the bed
    [Theory]
    [InlineData(Fish.CodName)]
    [InlineData(Fish.TroutName)]
    [InlineData(Fish.CatfishName)]
    public void ALureDrawsAFishUpFromTheBedOfDeepWaterUntilItBites(string kind)
    {
        const int deep = 13;
        var chunks = MobTestWorld.Pool(deep);
        var wildlife = new WildlifeManager([EntityRegistry.Require(kind)]);
        var manager = NewManager();
        var angler = new PlayerContext(FishingFixture.HoldingRod())
        {
            PlayerId = 4,
            Eye = new Vector3(2f, deep + 3.5f, 8.5f),
            ViewDirection = DownAndOut,
        };
        Assert.True(manager.Cast(angler, 0.3f, chunks));
        var fish = (Fish)wildlife.Spawn(kind, new Vector3(9f, 1.6f, 8.5f))!;
        var bank = new StubTarget(new Vector3(-30f, deep + 3.5f, 8.5f));

        for (var t = 0f; t < 90f && !manager.IsPlaying(angler.PlayerId); t += Dt)
        {
            wildlife.Update(Dt, chunks, _drops, [bank]);
            manager.Update(Dt, chunks, wildlife.Mobs, _drops);
        }

        Assert.True(manager.IsPlaying(angler.PlayerId), $"the {kind} never bit (at {fish.Position})");
        Assert.True(fish.IsHooked);
    }

    [Fact]
    public void PuttingTheRodAwayReelsTheLineIn()
    {
        var manager = NewManager();
        var inventory = FishingFixture.HoldingRod();
        var angler = Angler(inventory);
        CastAndSettle(manager, angler);

        inventory.Select(inventory.SelectedIndex + 1);
        Run(manager, Dt * 2f);

        Assert.Empty(manager.Lures);
    }
}
