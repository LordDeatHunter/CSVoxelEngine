using System;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Blocks and bodies over a loopback server.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EntityBlockServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private ushort CellAt(Vector3 cell) =>
        _server.World.GetChunkManager().GetBlockGlobal((int)cell.X, (int)cell.Y, (int)cell.Z);

    // Builder clicks the top of the floor cell under "over" with stone in hand, and the server has answered
    private void PlaceOver(NetworkClient client, ServerPlayer builder, Vector3 over)
    {
        var floor = new Vector3(MathF.Floor(over.X), _server.FloorY, MathF.Floor(over.Z));
        builder.Inventory.Add(CastingServer.Stone, 5);
        builder.Inventory.PickBlock(CastingServer.Stone);
        var top = floor + new Vector3(0.5f, 1f, 0.5f);
        _server.Send(client, WorldIntent.Place(builder.Position, Vector3.Normalize(top - builder.Position), floor, Vector3.UnitY));
        var seq = _server.InboxOf(client).Seq;
        _server.TickUntil(() => _server.InboxOf(client).Results.ContainsKey(seq), "the placement was never answered");
    }

    [Fact]
    public void NoBlockGoesIntoAnotherPlayerOrAMob()
    {
        var (client, builder) = _server.SurvivalMage("Ana");
        var (_, other) = _server.SurvivalMage("Bo");
        using var _1 = client;
        var feet = new Vector3(MathF.Floor(builder.Position.X) + 0.5f, _server.FloorY + 1, MathF.Floor(builder.Position.Z) + 0.5f);
        builder.Position = feet + new Vector3(0f, Camera.EyeHeight, 0f);
        var taken = feet + new Vector3(2f, 0f, 0f);
        other.Position = taken + new Vector3(0f, Camera.EyeHeight, 0f);

        PlaceOver(client, builder, taken);
        Assert.Equal(BlockType.Air, CellAt(taken));

        // Once they are gone the same click sets it
        other.Position = feet + new Vector3(0f, Camera.EyeHeight, 8f);
        PlaceOver(client, builder, taken);
        Assert.Equal(CastingServer.Stone, CellAt(taken));

        _server.ClearMobs();
        var mob = _server.Spawn(builder, 0f, 2f, "goblin");
        PlaceOver(client, builder, mob.Position);
        Assert.Equal(BlockType.Air, CellAt(mob.Position with { Y = _server.FloorY + 1 }));
    }
}
