using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player.Riding;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>
/// A client's mounts, from the server's snapshots: another player who rides is drawn on its mount's seat, and the mount
/// the server seats this client on starts its own ride there, which ends when the server says so.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MountMirrorTests : IDisposable
{
    private const int Self = 1;
    private const int Other = 7;
    private readonly World _world;

    public MountMirrorTests()
    {
        TestContent.EnsureLoaded();
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
    }

    public void Dispose() => _world.SaveAndDispose();

    private static NetEntity Camel(int id, Vector3 center, byte flags, int rider) =>
        new(NetEntity.KindOf(WildlifeKind.Camel), id, center, 0f, 40, 0, 0, Vector3.Zero,
            Bond: new NetBond(flags, Other, 1, [rider, 0], 1f));

    private const byte Ridden = TameBond.TamedBit | TameBond.SaddledBit | TameBond.RiddenBit;

    [Fact]
    public void AnotherRiderSitsOnItsMountAsThisClientShowsIt()
    {
        var center = new Vector3(10f, 61f, 10f);
        _world.ClientMirror.ApplyNetworkEntities([Camel(3, center, Ridden, Other)], Self);
        _world.ClientMirror.SyncRemotePlayers([new RemotePlayerSnapshot(Other, "Other", center + new Vector3(4f, 0f, 0f), 0f, 0f)], Self);
        var camel = _world.Mobs.OfType<Animal>().Single();
        var remote = Assert.Single(_world.Others.Players);

        _world.Rides.PinRemoteRiders(_world.Others.Players);
        remote.Update(1.0 / 30.0);
        var seat = camel.Feet + new Vector3(0f, MountMotion.EyeOverFeet(camel.Type.Mount!), 0f);
        Assert.True(Vector3.Distance(seat, remote.Eye) < 1e-3f, $"the rider stands at {remote.Eye}, the seat is at {seat}");
        Assert.True(remote.Model.Ride.Blend > 0f);

        // Off the mount, it goes back to where the server says it is
        _world.ClientMirror.ApplyNetworkEntities([Camel(3, center, TameBond.TamedBit | TameBond.SaddledBit, 0)], Self);
        _world.Rides.PinRemoteRiders(_world.Others.Players);
        for (var i = 0; i < 30; i++) remote.Update(1.0 / 30.0);
        Assert.True(Vector3.Distance(remote.Eye, center + new Vector3(4f, 0f, 0f)) < 0.1f);
    }

    [Fact]
    public void TheMountTheServerSeatsThisClientOnStartsItsRideAndItsEndEndsIt()
    {
        var center = new Vector3(10f, 61f, 10f);
        _world.ClientMirror.ApplyNetworkEntities([Camel(3, center, Ridden, Self)], Self);
        var camel = _world.Mobs.OfType<Animal>().Single();

        Assert.True(camel.IsRidden, $"bond {camel.Bond?.NetFlags} rider {camel.Bond?.RiderId} self {_world.ClientMirror.SelfId}");
        _world.Rides.UpdateLocal(1f / 60f, playerDead: false);
        Assert.True(_world.Rides.LocalRiding);
        Assert.True(camel.IsCarriedHere);
        var seat = camel.Feet + new Vector3(0f, MountMotion.EyeOverFeet(camel.Type.Mount!), 0f);
        _world.Camera.Update(1f / 60f, null, _world.GetChunkManager());
        Assert.True(Vector3.Distance(seat, _world.Camera.Position) < 0.05f, $"camera {_world.Camera.Position} seat {seat}");

        // The snapshot that still names this client the rider no longer moves the mount it carries
        _world.ClientMirror.ApplyNetworkEntities([Camel(3, center + new Vector3(5f, 0f, 0f), Ridden, Self)], Self);
        Assert.True(Vector3.Distance(camel.Position, center) < 0.5f);

        _world.ClientMirror.ApplyNetworkEntities([Camel(3, center, TameBond.TamedBit | TameBond.SaddledBit, 0)], Self);
        _world.Rides.UpdateLocal(1f / 60f, playerDead: false);
        Assert.False(_world.Rides.LocalRiding);
        Assert.False(camel.IsCarriedHere);
    }

    [Fact]
    public void ARiderOfAMountThatNeverLandsStaysOnOverTheVoidAndGetsOffOntoGroundUnderIt()
    {
        var chunks = _world.GetChunkManager().Chunks;
        for (var cx = -1; cx <= 1; cx++)
        for (var cz = -1; cz <= 1; cz++)
            chunks[new Vector3(cx, 1, cz)] = new Chunk(null!, new Vector3(cx, 1, cz), generateBlockData: false) { IsBlockDataReady = true };
        var center = new Vector3(8.5f, Chunk.Size + 12f, 8.5f);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntity.KindOf(WildlifeKind.SkyManta), 3, center, 0f, 40, 0, 0,
            Vector3.Zero, Bond: new NetBond(Ridden, Self, 1, [Self, 0], 1f))], Self);
        _world.Rides.UpdateLocal(1f / 60f, playerDead: false);

        _world.Camera.Ride!.WantsOff = true;
        _world.Rides.UpdateLocal(1f / 60f, playerDead: false);
        Assert.True(_world.Rides.LocalRiding, "it dropped its rider into the void");

        // An island four blocks under it, no wider than its body
        const int top = Chunk.Size + 6;
        for (var x = 7; x <= 10; x++)
        for (var z = 7; z <= 10; z++)
            chunks[new Vector3(0, 1, 0)].SetBlockRaw(x, top & Chunk.SizeMask, z, ContentRegistry.RequireBlock("stone").Id, 0);
        _world.Camera.Ride!.WantsOff = true;
        _world.Rides.UpdateLocal(1f / 60f, playerDead: false);
        Assert.False(_world.Rides.LocalRiding);
        Assert.InRange(_world.Camera.Position.Y, top + 1f, top + 3f);
    }
}
