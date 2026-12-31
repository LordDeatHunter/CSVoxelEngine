using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>A forest ent on a loopback server: a client is shown the tree asleep, then, once it is struck, the fight with its
/// ground marks, and it leaves the list when it is dead.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ForestEntServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void AClientSeesItAsleepThenItsFightAndItsMarksThenItsEnd()
    {
        var (client, player) = _server.Mage("Forester");
        var inbox = _server.InboxOf(client);
        var feet = new Vector3(MathF.Floor(player.Position.X) + 4.5f, _server.FloorY + 1, MathF.Floor(player.Position.Z) + 0.5f);
        var ent = _server.World.Populations.ForestEntManager!.Raise(feet, 0f)!;

        _server.TickUntil(() => inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt), "nobody told the client of the ent");
        Assert.Equal(ent.PackNet(), inbox.Entities.Single(e => e.Kind == NetEntityKind.ForestEnt).ItemId);
        Assert.True(ent.Dormant);

        ent.TakeDamage(ent.ScaleDamage(10, player.Position));
        _server.TickUntil(() =>
        {
            // Its blows must not end the fight before the client has read a mark
            player.Status.Heal(player.Status.Max);
            return inbox.Entities.Exists(e => e.Kind == NetEntityKind.GardenMark);
        }, "the client never heard of a mark");
        var carried = inbox.Entities.Single(e => e.Kind == NetEntityKind.ForestEnt);
        Assert.All(inbox.Entities.Where(e => e.Kind == NetEntityKind.GardenMark), mark => Assert.Equal(carried.Id, mark.Id));

        ent.Slay();
        _server.TickUntil(() => !inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt), "the dead ent never left");
    }

    [Fact]
    public void OneSlainInItsSleepIsSeenAwakeBeforeItLeaves()
    {
        var (client, player) = _server.Mage("Reaper");
        var inbox = _server.InboxOf(client);
        var feet = new Vector3(MathF.Floor(player.Position.X) + 4.5f, _server.FloorY + 1, MathF.Floor(player.Position.Z) + 0.5f);
        var ent = _server.World.Populations.ForestEntManager!.Raise(feet, 0f)!;
        _server.TickUntil(() => inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt), "nobody told the client of the ent");
        var asleep = inbox.Entities.Single(e => e.Kind == NetEntityKind.ForestEnt);

        // A mirror takes one that leaves the list asleep for a tree set aside and shows no death
        ent.Slay();
        _server.TickUntil(() => inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt && e.ItemId != asleep.ItemId),
            "the client never heard it wake");
        _server.TickUntil(() => !inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt), "the dead ent never left");
    }
}
