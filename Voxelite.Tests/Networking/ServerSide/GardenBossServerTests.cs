using System;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>A Lost Garden's end on a loopback server: whoever comes down to the hall is shown the boss waiting in it, and
/// once it is dead the garden is conquered and stays without one.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenBossServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void WhoeverComesToTheHallMeetsItsBossAndTheDeathOfItConquersTheGarden()
    {
        var (client, player) = _server.Mage("Gardener");
        // The hall's floor lies on the server's, a few blocks beside the player
        const ulong hash = 0x9A9Aul;
        var hall = new GardenSite(9, 9, 0, 0, 0, 0, 1, hash).Layout.BossHall;
        var (x, z) = new GardenSite(9, 9, 0, 0, 0, 0, 1, hash).ToWorld(hall.Box.CenterU, hall.Box.CenterV);
        var (atX, _, atZ) = player.Position.BlockCell();
        var record = _server.World.Landmarks.Gardens.Track(new GardenSite(9, 9, 0, atX + 8 - x, atZ - z, _server.FloorY - hall.FloorY, 1, hash));

        bool IsBoss(NetEntity entity) => entity.Kind is NetEntityKind.OldBloom or NetEntityKind.AntleredOne;
        _server.TickUntil(() => _server.InboxOf(client).Entities.Exists(IsBoss), "nobody told the client of the boss");
        var boss = Assert.Single(_server.World.Populations.GardenBosses);
        Assert.Equal(GardenHalls.BossOf(record.Site), boss.Type.Name);
        Assert.False(record.Conquered);

        boss.NetworkSetState(boss.Position, 0f, 0, Vector3.Zero);
        Assert.True(boss.IsDead);
        _server.TickUntil(() => record.Conquered, "the garden was not conquered");
        _server.TickUntil(() => !_server.InboxOf(client).Entities.Exists(IsBoss), "the dead boss never left");
        // Its own body may still be falling; another one never stands there
        for (var i = 0; i < 150; i++) _server.Tick();
        Assert.DoesNotContain(_server.World.Populations.GardenBosses, other => other != boss);
    }

    [Fact]
    public void OneSwingOfTheDeathScytheKillsTheCoveredBloomWithAllItsHeartsAndConquersTheGarden()
    {
        var (client, player) = _server.Mage("Reaper");
        var hash = 1ul;
        while (GardenHalls.BossOf(new GardenSite(9, 9, 0, 0, 0, 0, 1, hash)) != OldBloom.EntityName) hash++;
        var hall = new GardenSite(9, 9, 0, 0, 0, 0, 1, hash).Layout.BossHall;
        var (x, z) = new GardenSite(9, 9, 0, 0, 0, 0, 1, hash).ToWorld(hall.Box.CenterU, hall.Box.CenterV);
        var (atX, _, atZ) = player.Position.BlockCell();
        var record = _server.World.Landmarks.Gardens.Track(new GardenSite(9, 9, 0, atX + 4 - x, atZ - z, _server.FloorY - hall.FloorY, 1, hash));
        _server.TickUntil(() => _server.World.Populations.GardenBosses.Count > 0, "the boss was never raised");
        var bloom = Assert.IsType<OldBloom>(Assert.Single(_server.World.Populations.GardenBosses));
        bloom.TakeDamage(bloom.MaxHealth);
        Assert.Equal(bloom.MaxHealth, bloom.Health);

        var scythe = ContentRegistry.RequireItem("death_scythe").Id;
        Assert.True(player.Inventory.Add(scythe));
        for (var slot = 0; player.Inventory.SelectedBlockId != scythe; slot++) player.Inventory.Select(slot);
        _server.Send(client, WorldIntent.AttackWith(player.Position, Vector3.Normalize(bloom.Position - player.Position),
            NetAttackKind.ScytheReap));
        _server.TickUntil(() => record.Conquered, "the garden was not conquered");
        Assert.True(bloom.IsDead);
    }
}
