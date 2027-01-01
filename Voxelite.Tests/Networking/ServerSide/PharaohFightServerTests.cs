using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The fight for a burial chamber on a loopback server with several players: one enters and the far one is brought in and
/// told so, both are spared while they watch, the slab holds, and it opens when the pharaoh dies or when all of them have.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PharaohFightServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private int Slab(PyramidRecord record) => BurialChambers.SlabCells(record, _server.World.GetChunkManager());

    // A pyramid whose chamber lies on the server's floor, the player waiting in the hall before it until the pharaoh sits
    private PyramidRecord PyramidRound(ServerPlayer player)
    {
        var (x, _, z) = player.Position.BlockCell();
        var record = _server.World.Landmarks.Pyramids.Track(BurialChambers.SiteAt(x, _server.FloorY, z));
        BurialChambers.Quiet(record);
        player.Teleport(BurialChambers.EyeAt(record, -8f));
        _server.TickUntil(() => record is { Pharaoh: not null, Seal.IsLoaded: true }, "no pharaoh was raised");
        return record;
    }

    private static Vector3 Outside(PyramidRecord record, ServerPlayer player) =>
        new(record.Site.MaxX + 24f, player.Position.Y, record.Site.CenterZ);

    private void Skip(NetworkClient client, ServerPlayer player)
    {
        _server.Send(client, WorldIntent.SceneSkip(player.Position, Vector3.UnitX));
        _server.TickUntil(() => !player.InScene, "a skip was never taken");
    }

    [Fact]
    public void OneEntersAndAllInsideAreBroughtInAndSparedUntilItsDeathOpensTheSlab()
    {
        var (entrantClient, entrant) = _server.SurvivalMage("Entrant");
        var (farClient, far) = _server.SurvivalMage("Far");
        var (outsideClient, outside) = _server.Mage("Outside");
        var record = PyramidRound(entrant);
        far.Teleport(BurialChambers.EyeAt(record, -9f, 3f));
        outside.Teleport(Outside(record, outside));
        _server.Tick();
        Assert.False(entrant.InScene || far.InScene);

        entrant.Teleport(BurialChambers.EyeAt(record, 2.5f));
        _server.TickUntil(() => entrant.InScene && far.InScene, "no scene began");
        _server.TickUntil(() => Slab(record) == record.Chamber.SlabCells.Count, "the slab never came down");
        Assert.True(record.Chamber.IsWellInside(entrant.Position) && record.Chamber.IsWellInside(far.Position));
        Assert.False(outside.InScene || record.Chamber.Holds(outside.Position));
        // The far one's client is put where the server has it, turned to the throne
        _server.TickUntil(() => _server.InboxOf(farClient).Corrections.Exists(c =>
            record.Chamber.IsWellInside(c.Eye) && float.IsFinite(c.Yaw)), "the far one's client was never told");

        var pharaoh = record.Pharaoh!;
        foreach (var player in new[] { entrant, far })
        {
            var health = player.Status.Health;
            Assert.False(player.TakeHit(6, HitKind.Melee, Vector3.UnitX, 5f, 3f));
            player.Status.TakeDamage(6);
            Assert.Equal(health, player.Status.Health);
        }
        Skip(entrantClient, entrant);
        _server.Tick();
        Assert.True(far.InScene && pharaoh.IsHeld);
        Skip(farClient, far);
        _server.TickUntil(() => !pharaoh.IsHeld && !pharaoh.IsSeated, "it never rose");
        Assert.Empty(_server.InboxOf(outsideClient).Scenes);

        // No way out while it lives, and none in
        far.Teleport(Outside(record, far));
        outside.Teleport(BurialChambers.EyeAt(record, 6f, 4f));
        _server.TickUntil(() => record.Chamber.IsWellInside(far.Position) && !record.Chamber.Holds(outside.Position),
            "the slab was no obstacle");
        Assert.Equal(record.Chamber.SlabCells.Count, Slab(record));

        pharaoh.TakeDamage(int.MaxValue);
        _server.TickUntil(() => Slab(record) == 0, "its death never opened the slab");
        Assert.True(record.Conquered);
        outside.Teleport(BurialChambers.EyeAt(record, 6f, 4f));
        _server.TickFor(0.2);
        Assert.True(record.Chamber.Holds(outside.Position));
    }

    [Fact]
    public void WithAllOfThemDeadTheSlabOpensAndTheNextOneInHasItAllAgain()
    {
        var (firstClient, first) = _server.SurvivalMage("First");
        var (secondClient, second) = _server.SurvivalMage("Second");
        var (_, next) = _server.SurvivalMage("Next");
        var record = PyramidRound(first);
        second.Teleport(BurialChambers.EyeAt(record, -9f, 3f));
        next.Teleport(Outside(record, next));
        _server.Tick();

        first.Teleport(BurialChambers.EyeAt(record, 2.5f));
        _server.TickUntil(() => Slab(record) == record.Chamber.SlabCells.Count, "the slab never came down");
        Skip(firstClient, first);
        Skip(secondClient, second);
        var fought = record.Pharaoh!;

        // It still fights the second one when the first is dead
        first.Status.TakeDamage(int.MaxValue);
        _server.TickFor(0.2);
        Assert.True(first.IsDead && record.Fight is { IsSealed: true });
        second.Status.TakeDamage(int.MaxValue);
        _server.TickUntil(() => Slab(record) == 0 && record.Seal!.IsOpen, "the slab stayed shut on the dead");
        Assert.False(record.Conquered);

        next.Teleport(BurialChambers.EyeAt(record, -8f));
        _server.TickUntil(() => record.Pharaoh is { IsSeated: true }, "it never went back to its throne");
        next.Teleport(BurialChambers.EyeAt(record, 2.5f));
        _server.TickUntil(() => next.InScene && Slab(record) == record.Chamber.SlabCells.Count, "it did not start over");
        Assert.NotSame(fought, record.Pharaoh);
        Assert.Equal(record.Pharaoh!.MaxHealth, record.Pharaoh.Health);
    }

    [Fact]
    public void ItsFightReachesTheClientWhoseMirrorShowsTheSameStateAndMarksAndNothingOnceItIsOver()
    {
        var (client, player) = _server.SurvivalMage("Watcher");
        var record = PyramidRound(player);
        player.Teleport(BurialChambers.EyeAt(record, 2.5f));
        _server.TickUntil(() => player.InScene, "no scene began");
        Skip(client, player);
        var pharaoh = record.Pharaoh!;
        List<NetEntity> Marks() => _server.InboxOf(client).Entities.FindAll(e => e.Kind == NetEntityKind.PharaohMark);
        _server.TickUntil(() =>
        {
            // His blows would end the fight before the first mark is read
            player.Status.Heal(player.Status.Max);
            return Marks().Count > 0;
        }, "the client never heard of a mark");

        var carried = Assert.Single(_server.InboxOf(client).Entities, e => e.Kind == NetEntityKind.Pharaoh);
        var marks = Marks();
        Assert.All(marks, mark => Assert.Equal(carried.Id, mark.Id));
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            mirror.ClientMirror.ApplyNetworkEntities([carried, .. marks]);
            var copy = Assert.IsType<Pharaoh>(Assert.Single(mirror.Populations.CaveMobs));
            Assert.Equal(carried.ItemId, copy.PackNet());
            Assert.Equal(carried.Ammo, copy.AttackCount);
            Assert.Equal(carried.Health, copy.Health);
            // What the client draws covers the ground the server will strike
            Assert.Equal(marks.Select(mark => NetPharaohMark.Unpack(mark)), copy.Marks);
        }
        finally
        {
            mirror.SaveAndDispose();
        }

        pharaoh.TakeDamage(int.MaxValue);
        _server.TickUntil(() => Marks().Count == 0, "the marks outlived him");
    }
}
