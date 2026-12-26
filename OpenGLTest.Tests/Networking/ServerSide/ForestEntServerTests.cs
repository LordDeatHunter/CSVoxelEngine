using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Player;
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
        var ent = _server.World.ForestEntManager!.Raise(feet, 0f)!;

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
    public void AnAxeBitesDeeperThanItsBlowOnTheServerAndTheClientSeesThePoolItTook()
    {
        var (client, player) = _server.Mage("Woodcutter");
        var inbox = _server.InboxOf(client);
        var feet = new Vector3(MathF.Floor(player.Position.X) + 4.5f, _server.FloorY + 1, MathF.Floor(player.Position.Z) + 0.5f);
        var ent = _server.World.ForestEntManager!.Raise(feet, 0f)!;
        ent.TakeDamage(ent.ScaleDamage(1, player.Position));
        _server.TickUntil(() =>
        {
            player.Status.Heal(player.Status.Max);
            return ent.IsBoss;
        }, "it never came out of the ground");

        var factor = ent.Type.ToolFactor(ContentRegistry.RequireItem("copper_axe"));
        Assert.True(factor > 1f);
        foreach (var (name, bites) in new[] { ("copper_sword", 1f), ("copper_axe", factor) })
        {
            player.Inventory.ClearSlot(player.Inventory.SelectedIndex);
            Assert.True(player.Inventory.Add(ContentRegistry.RequireItem(name).Id));
            var held = player.Inventory.HeldItem!;
            Assert.Equal(ContentRegistry.RequireItem(name).Id, held.Id);
            var eye = new Vector3(ent.Position.X - 1.8f, _server.FloorY + 1 + Camera.EyeHeight, ent.Position.Z);
            player.Teleport(eye);
            player.Aim(eye, Vector3.Normalize(ent.Position with { Y = eye.Y } - eye));
            var before = ent.Health;

            Assert.True(_server.World.PunchFor(player.Context));

            var blow = Combat.VersusTool(Combat.PunchDamage(held, player.Inventory.Equipment.Stats.DamageFactor), bites);
            Assert.Equal(ent.ScaleDamage(blow, eye), before - ent.Health);
            _server.TickUntil(() =>
            {
                player.Status.Heal(player.Status.Max);
                return inbox.Entities.Exists(e => e.Kind == NetEntityKind.ForestEnt && e.Health == ent.Health);
            }, "the client never saw the pool drop");
        }
    }
}
