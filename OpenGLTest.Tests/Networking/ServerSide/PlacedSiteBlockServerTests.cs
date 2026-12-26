using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Breaking inside a dungeon that still stands, over a loopback server: a block of the dungeon's own kind that a player
/// placed there comes loose for any player, every client is told whose it is, and the dungeon's own blocks stay locked.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PlacedSiteBlockServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public PlacedSiteBlockServerTests() =>
        // The whole world stands in for the locked inside of a garden or a pyramid
        _server.World.GetChunkManager().SiteLock = (_, _, _) => true;

    public void Dispose() => _server.Dispose();

    private static ushort Turf => ContentRegistry.RequireBlock("garden_turf").Id;

    private ushort IdAt(Vector3 cell) =>
        _server.World.GetChunkManager().GetBlockGlobal((int)cell.X, (int)cell.Y, (int)cell.Z);

    private bool Answer(NetworkClient client, WorldIntent intent)
    {
        _server.Send(client, intent);
        var inbox = _server.InboxOf(client);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), $"no answer to {intent.Kind}");
        return inbox.Results[seq];
    }

    private bool Break(NetworkClient client, ServerPlayer player, Vector3 cell) =>
        Answer(client, WorldIntent.BreakComplete(player.Position,
            Vector3.Normalize(cell + new Vector3(0.5f) - player.Position), cell));

    [Fact]
    public void AnyPlayerMayBreakWhatAPlayerPlacedAndNobodyWhatTheDungeonWasBuiltOf()
    {
        var (builderClient, builder) = _server.Mage("Ana");
        var (otherClient, other) = _server.Mage("Bo");
        builder.Creative = other.Creative = true;
        var floor = new Vector3(MathF.Floor(builder.Position.X) + 2, _server.FloorY, MathF.Floor(builder.Position.Z));
        var placed = floor + Vector3.UnitY;
        var built = placed + Vector3.UnitZ;
        _server.SetCell((int)built.X, (int)built.Y, (int)built.Z, Turf);

        Assert.True(builder.Inventory.Add(Turf));
        Assert.True(builder.Inventory.PickBlock(Turf));
        Assert.True(Answer(builderClient, WorldIntent.Place(builder.Position,
            Vector3.Normalize(floor + new Vector3(0.5f, 1f, 0.5f) - builder.Position), floor, Vector3.UnitY)));
        Assert.Equal(Turf, IdAt(placed));

        Assert.False(Break(otherClient, other, built));
        Assert.Equal(Turf, IdAt(built));

        // The refusal answers with the cells round it: which of them the lock does not hold
        bool Told(Vector3 cell, bool byPlayer) => _server.InboxOf(otherClient).Cells.Any(c =>
            (c.X, c.Y, c.Z) == ((int)cell.X, (int)cell.Y, (int)cell.Z) && c.Id == Turf && c.Placed == byPlayer);
        _server.TickUntil(() => Told(placed, true) && Told(built, false), "the other player was not told whose blocks they are");

        Assert.True(Break(otherClient, other, placed));
        Assert.Equal(BlockType.Air, IdAt(placed));
    }

    [Fact]
    public void AFlowerAPlayerPlantsReachesEveryClientOpenAndComesLooseForAnyOfThem()
    {
        var (builderClient, builder) = _server.Mage("Ana");
        var (otherClient, other) = _server.Mage("Bo");
        builder.Creative = other.Creative = true;
        var flower = BlockType.Types.Values.First(t =>
            t.SiteLocked && t.UpperHalfId != 0 && BlockType.ById[t.UpperHalfId]!.PlacedStage != 0);
        var floor = new Vector3(MathF.Floor(builder.Position.X) + 2, _server.FloorY, MathF.Floor(builder.Position.Z));
        var stem = floor + Vector3.UnitY;
        var blossom = stem + Vector3.UnitY;

        Assert.True(builder.Inventory.Add(flower.Id));
        Assert.True(builder.Inventory.PickBlock(flower.Id));
        Assert.True(Answer(builderClient, WorldIntent.Place(builder.Position,
            Vector3.Normalize(floor + new Vector3(0.5f, 1f, 0.5f) - builder.Position), floor, Vector3.UnitY)));

        var open = BlockType.ById[flower.UpperHalfId]!.PlacedStage;
        _server.TickUntil(() => _server.InboxOf(otherClient).Cells.Any(c =>
            (c.X, c.Y, c.Z) == ((int)blossom.X, (int)blossom.Y, (int)blossom.Z) && c.Id == flower.UpperHalfId && c.State == open),
            "the other player does not see the flower open");

        Assert.True(Break(otherClient, other, blossom));
        Assert.Equal((BlockType.Air, BlockType.Air), (IdAt(stem), IdAt(blossom)));
    }
}
