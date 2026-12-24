using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>A connected client's HUD shows its own pickups as singleplayer does, and what it shows for a while goes again;
/// its frame also keeps track of the crafting stations near it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ClientHudTests : IDisposable
{
    private const float Dt = 1f / 60f;

    private readonly World _world;

    public ClientHudTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        _world.Camera.TestTeleport(new Vector3(0.5f, 300f, 0.5f), yaw: -90f, pitch: 0f);
    }

    public void Dispose() => _world.SaveAndDispose();

    [Fact]
    public void AClientsOwnFramesScanForTheCraftingStationsNearIt()
    {
        // Nothing stands round it, so a station it was beside is dropped by its next scan
        var near = _world.Inventory.NearStations;
        near.Add(ContentRegistry.CraftingStationIds.First());

        for (var t = 0f; t < 2f * PlayerConfig.CraftingStationScanSeconds; t += Dt) _world.Update(Dt, null);

        Assert.Empty(near);
    }

    [Fact]
    public void APickupTheServerReportsShowsAndFadesAgain()
    {
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        _world.Pickup.ShowOwn(new PickupNote(dirt, 2, 5, First: true, _world.Camera.Position));
        _world.Pickup.ShowOwn(new PickupNote(dirt, 1, 6, First: false, _world.Camera.Position));

        // One row an item, its gains added up
        Assert.Equal(1, _world.PickupFeed.Count);
        Assert.Equal(3, _world.PickupFeed.At(0).Gained);
        Assert.Equal(6, _world.PickupFeed.At(0).Total);
        Assert.True(_world.Toast.Alpha > 0f);
        Assert.True(_world.HotbarPops.Flying.Count > 0);

        for (var t = 0f; t < 10f; t += Dt) _world.Update(Dt, null);

        Assert.Equal(0, _world.PickupFeed.Count);
        Assert.Equal(0f, _world.Toast.Alpha);
        Assert.Equal(0, _world.HotbarPops.Flying.Count);
    }
}
