using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The Lost Garden's room mobs over a loopback server.</summary>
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
    public void TheMobsABossCallsReachAClientAndAreNotTheWorldsToSave()
    {
        // Creative: the stag still fights the only one there, who cannot fall before the batch comes
        var (client, player) = _server.Mage("Ana");
        player.Creative = true;
        var middle = new Vector3(MathF.Floor(player.Position.X) + 8.5f, _server.FloorY + 1f, MathF.Floor(player.Position.Z) + 0.5f);
        var bosses = _server.World.Populations.GardenBossManager!;
        Assert.True(bosses.TryRaise(AntleredOne.EntityName, new GardenArena(middle, 14f, 14f, (int)middle.Y + 17, [])));

        bool Listed(NetEntityKind kind) => _server.InboxOf(client).Entities.Any(e => e.Kind == kind);
        _server.TickUntil(() => Listed(NetEntityKind.MossBoar) && Listed(NetEntityKind.DriftSpore), "its batch never reached the client");
        var mirrored = Mirror(client).Populations.GardenMobs.Mobs;
        Assert.Contains(mirrored, mob => mob is MossBoar);
        Assert.Contains(mirrored, mob => mob is DriftSpore);
        Assert.All(_server.World.Populations.GardenMobs.Mobs, mob => Assert.True(bosses.Owns(mob)));
    }
}
