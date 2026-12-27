using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Livestock over a loopback server: a held milking runs on the server, fills the milker's own bucket, and every client is
/// told who milks which animal and how much it has left; a wild animal gives nothing and turns on whoever tried; somebody
/// else's animal refuses; and a pet mouse carries a drop to its owner in everybody's sight.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LivestockServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ushort Bucket => ContentRegistry.RequireItem("iron_bucket").Id;

    private (NetworkClient Client, ServerPlayer Player) Milker(string name)
    {
        var (client, player) = _server.Mage(name);
        player.Creative = false;
        Assert.True(player.Inventory.Add(Bucket));
        Assert.True(player.Inventory.PickBlock(Bucket));
        return (client, player);
    }

    private bool Use(NetworkClient client, ServerPlayer player, Vector3 at)
    {
        var inbox = _server.InboxOf(client);
        _server.Send(client, WorldIntent.Use(player.Position, Vector3.Normalize(at - player.Position), null));
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the click was never answered");
        return inbox.Results[seq];
    }

    private static int MilkOf(ServerPlayer player, Animal animal)
    {
        var stack = player.Inventory.GetToolStack(player.Inventory.SelectedToolInstance)!;
        return stack.Item.CrucibleCapacityMl > 0 ? stack.Get<CrucibleComponent>().MoltenOf(animal.Milk!.Spec.MaterialId) : 0;
    }

    [Fact]
    public void AMilkingRunsWhileTheButtonIsHeldAndEverybodySeesIt()
    {
        var (client, player) = Milker("Ana");
        var (watcher, _) = _server.Mage("Bo");
        var seen = _server.InboxOf(watcher);
        var cow = (Animal)_server.Spawn(player, 2f, entity: Deer.CowName);
        cow.Tame("Ana");

        Assert.True(Use(client, player, cow.Position));
        _server.TickUntil(() => MilkOf(player, cow) > 0, "no milk ran");
        _server.TickUntil(() => seen.ListedMilked.GetValueOrDefault("Ana") != 0, "the watcher never saw the milking");
        var milked = seen.ListedMilked["Ana"];
        _server.TickUntil(() => seen.Entities.Any(e => e.Id == milked && e.Kind == NetEntityKind.Cow
                                                       && e.Bond is { Milk: < 1f }),
            "the watcher never saw the cow's milk go down");

        _server.Send(client, WorldIntent.UseRelease(player.Position, Vector3.UnitX));
        _server.TickUntil(() => seen.ListedMilked.GetValueOrDefault("Ana") == 0, "the watcher still sees a milking");
        var held = MilkOf(player, cow);
        _server.TickFor(0.5);
        Assert.Equal(held, MilkOf(player, cow));
    }

    [Fact]
    public void AWildAnimalGivesNothingAndHoldsItAgainstWhoeverTried()
    {
        var (client, player) = Milker("Ana");
        var buffalo = (Boar)_server.Spawn(player, 2f, entity: Boar.BuffaloName);

        Use(client, player, buffalo.Position);

        Assert.True(buffalo.IsProvoked);
        _server.TickFor(0.5);
        Assert.Equal("Ana", buffalo.Quarry?.Name);
        Assert.Equal(0, MilkOf(player, buffalo));
    }

    [Fact]
    public void SomebodyElsesCowKeepsItsMilk()
    {
        var (client, player) = Milker("Ana");
        var cow = (Animal)_server.Spawn(player, 2f, entity: Deer.CowName);
        cow.Tame("Bo");

        Use(client, player, cow.Position);
        _server.TickFor(0.5);

        Assert.Equal(0, MilkOf(player, cow));
        Assert.True(cow.Milk!.IsFull);
    }

    [Fact]
    public void APetMouseBringsItsOwnerADropInEverybodysSight()
    {
        var (_, player) = _server.Mage("Ana");
        player.Creative = false;
        var (watcher, _) = _server.Mage("Bo");
        // The other player well away, or the drop would be theirs
        _server.World.ServerPlayers.Single(p => p.Name == "Bo").Aim(player.Position + new Vector3(-13f, 0f, -13f), Vector3.UnitX);
        var pet = (Animal)_server.Spawn(player, 2f, entity: "mouse");
        pet.Tame("Ana");
        pet.Bond!.Staying = false;
        var plank = ContentRegistry.RequireItem("plank").Id;
        var before = player.Inventory.CountFor(plank);
        _server.World.DropSpawner.SpawnAt(plank, _server.Ahead(player, 9f), Vector3.Zero, count: 3);
        var drop = _server.World.Drops.Single(d => d.BlockId == plank);

        _server.TickUntil(() => drop.IsCarried, "the mouse never took the drop up");
        var seen = _server.InboxOf(watcher);
        var from = drop.Position;
        _server.TickUntil(() => seen.Entities.Any(e => e.Kind == NetEntityKind.Drop && e.ItemId == plank
                                                       && Vector3.Distance(e.Position, from) > 1.5f),
            "the watcher never saw the drop move with the mouse");
        _server.TickUntil(() => player.Inventory.CountFor(plank) == before + 3, "the owner never got the drop");
        Assert.DoesNotContain(_server.World.Drops, d => d.BlockId == plank);
    }
}
