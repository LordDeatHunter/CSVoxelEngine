using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Magic;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The Lost Garden's room mobs over a loopback server: every kind reaches a client as itself, a statue nobody woke stands
/// hidden there too and wakes there when it is struck here, a bloom grows there from the face it grows from here, and an
/// arcana spell of fire does a statue nothing where one of frost hurts it. The batches a garden boss calls reach it too.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenMobServerTests : IDisposable
{
    private readonly CastingServer _server = new();
    private World? _mirror;

    public void Dispose()
    {
        _mirror?.SaveAndDispose();
        _server.Dispose();
    }

    private World Mirror(NetworkClient client)
    {
        if (_mirror == null)
        {
            _mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            _mirror.GetChunkManager().Headless = true;
        }
        _mirror.ClientMirror.ApplyNetworkEntities(_server.InboxOf(client).Entities);
        return _mirror;
    }

    [Fact]
    public void EveryKindReachesAClientAsItselfAndAWokenStatueWakesThereToo()
    {
        // A creative player, whom no hidden mob comes out for
        var (client, player) = _server.Mage("Ana");
        player.Creative = true;
        var statue = (WokenStatue)_server.Spawn(player, 6f, entity: WokenStatue.EntityName);
        var thornling = _server.Spawn(player, 6f, 3f, Thornling.EntityName);
        _server.Spawn(player, 6f, -3f, MossBoar.EntityName);
        _server.Spawn(player, 8f, 5f, DriftSpore.EntityName);
        // A bloom on the side of a pillar rather than on the floor
        var (px, pz) = ((int)MathF.Floor(player.Position.X) - 6, (int)MathF.Floor(player.Position.Z));
        _server.SetCell(px, _server.FloorY + 3, pz, CastingServer.Stone);
        Assert.True(_server.World.GardenMobs.TrySpawn(SpitterBloom.EntityName,
            new Vector3(px + 1.5f, _server.FloorY + 3f, pz + 0.5f), new GardenMobState(Face: GardenFace.WallEast), out _));

        NetEntityKind[] kinds = [NetEntityKind.WokenStatue, NetEntityKind.Thornling, NetEntityKind.SpitterBloom,
            NetEntityKind.MossBoar, NetEntityKind.DriftSpore];
        bool Listed() => kinds.All(k => _server.InboxOf(client).Entities.Any(e => e.Kind == k));
        _server.TickUntil(Listed, "a garden mob never reached the client");

        var mirrored = Mirror(client).GardenMobs.Mobs;
        Assert.Equal(kinds.Length, mirrored.Count);
        var seen = Assert.Single(mirrored.OfType<WokenStatue>());
        Assert.True(seen.IsConcealed);
        Assert.True(Assert.Single(mirrored.OfType<Thornling>()).IsConcealed);
        Assert.Equal(GardenFace.WallEast, Assert.Single(mirrored.OfType<SpitterBloom>()).Face);

        _server.World.Strikes.StrikeMob(statue, 5, player.Position, player.Status);
        Assert.False(statue.IsDormant);
        _server.TickUntil(() => _server.InboxOf(client).Entities.Any(e =>
            e.Kind == NetEntityKind.WokenStatue && !GardenMob.IsHiddenIn(e.ItemId)), "the client never saw it wake");
        Assert.Same(seen, Assert.Single(Mirror(client).GardenMobs.Mobs.OfType<WokenStatue>()));
        Assert.False(seen.IsConcealed);
        Assert.Equal(statue.Health, seen.Health);
        // The statue's waking is no thornling's business
        Assert.True(((Thornling)thornling).IsDormant);
    }

    [Fact]
    public void ASpellLedByFireDoesAStatueNothingAndOneLedByFrostHurtsIt()
    {
        var (_, player) = _server.Mage("Ana");
        player.Creative = true;
        var statue = (WokenStatue)_server.Spawn(player, 5f, entity: WokenStatue.EntityName);

        Assert.True(CastingServer.Bind(player, "storm:fire,_,_,_").StrengthOf("burn") > 0);
        Assert.Equal(CastVerdict.Cast, _server.Cast(player, statue.SightOrigin));
        _server.TickUntil(() => !statue.IsDormant, "the fire spell never reached the statue", 10);
        _server.TickFor(1);
        Assert.Equal(statue.MaxHealth, statue.Health);

        Assert.True(CastingServer.Bind(player, "storm:frost,_,_,_").StrengthOf("chill") > 0);
        Assert.Equal(CastVerdict.Cast, _server.Cast(player, statue.SightOrigin));
        _server.TickUntil(() => statue.Health < statue.MaxHealth, "the frost spell never hurt the statue", 10);
    }

    [Fact]
    public void TheMobsABossCallsReachAClientAndAreNotTheWorldsToSave()
    {
        // Creative: the stag still fights the only one there, who cannot fall before the batch comes
        var (client, player) = _server.Mage("Ana");
        player.Creative = true;
        var middle = new Vector3(MathF.Floor(player.Position.X) + 8.5f, _server.FloorY + 1f, MathF.Floor(player.Position.Z) + 0.5f);
        var bosses = _server.World.GardenBossManager!;
        Assert.True(bosses.TryRaise(AntleredOne.EntityName, new GardenArena(middle, 14f, 14f, (int)middle.Y + 17, [])));

        bool Listed(NetEntityKind kind) => _server.InboxOf(client).Entities.Any(e => e.Kind == kind);
        _server.TickUntil(() => Listed(NetEntityKind.MossBoar) && Listed(NetEntityKind.DriftSpore), "its batch never reached the client");
        var mirrored = Mirror(client).GardenMobs.Mobs;
        Assert.Contains(mirrored, mob => mob is MossBoar);
        Assert.Contains(mirrored, mob => mob is DriftSpore);
        Assert.All(_server.World.GardenMobs.Mobs, mob => Assert.True(bosses.Owns(mob)));
    }
}
