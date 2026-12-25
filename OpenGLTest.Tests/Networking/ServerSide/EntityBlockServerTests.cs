using System;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Blocks and bodies over a loopback server: no player can set a solid block into another player or a mob, a player whose
/// head is stuck in one smothers, sand dropped from high up hurts the players and mobs under it, and thorns prick the player
/// walking through them.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class EntityBlockServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ushort Sand => ContentRegistry.RequireBlock("sand").Id;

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

    // The builder sets sand against the underside of a stone high over the body, so it comes down at once
    private void DropSandOver(NetworkClient client, ServerPlayer builder, Vector3 body)
    {
        var ceiling = new Vector3(MathF.Floor(body.X), _server.FloorY + 9, MathF.Floor(body.Z));
        _server.SetCell((int)ceiling.X, (int)ceiling.Y, (int)ceiling.Z, CastingServer.Stone);
        builder.Inventory.Add(Sand, 5);
        builder.Inventory.PickBlock(Sand);
        var underside = ceiling + new Vector3(0.5f, 0f, 0.5f);
        _server.Send(client, WorldIntent.Place(builder.Position, Vector3.Normalize(underside - builder.Position), ceiling, -Vector3.UnitY));
        var seq = _server.InboxOf(client).Seq;
        _server.TickUntil(() => _server.InboxOf(client).Results.ContainsKey(seq), "the placement was never answered");
        Assert.True(_server.InboxOf(client).Results[seq], "the sand was refused");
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

    [Fact]
    public void AHeadStuckInABlockSmothersAPlayer()
    {
        var (client, player) = _server.SurvivalMage("Ana");
        using var _1 = client;
        _server.TickFor(1.5);
        var before = player.Status.Health;
        var head = player.Position.Floor();
        _server.SetCell((int)head.X, (int)head.Y, (int)head.Z, CastingServer.Stone);

        _server.TickUntil(() => player.Status.Health < before, "the stuck head never smothered the player", 20);

        Assert.Equal(DamageSource.Suffocation, player.Status.LastSource);
    }

    [Fact]
    public void PoisonThornsPrickAPlayerWalkingThroughThemAndItsClientSeesThePoison()
    {
        var (client, player) = _server.SurvivalMage("Ana");
        using var _1 = client;
        _server.TickFor(1.5);
        var thorns = ContentRegistry.RequireBlock("garden_poison_thorns").Id;
        var x = (int)MathF.Floor(player.Position.X);
        var z = (int)MathF.Floor(player.Position.Z);
        for (var i = 0; i < 6; i++)
            _server.SetCell(x + i, _server.FloorY + 1, z, thorns);
        var start = new Vector3(x + 0.5f, _server.FloorY + 1 + Camera.EyeHeight, z + 0.5f);

        // Standing in them costs nothing
        player.Position = start;
        var before = player.Status.Health;
        _server.TickFor(2);
        Assert.Equal(before, player.Status.Health);

        for (var step = 0; step < 50 && player.Status.Health == before; step++)
        {
            player.Position = start + new Vector3(step * 0.1f, 0f, 0f);
            _server.Tick();
        }
        Assert.True(player.Status.Health < before, "the thorns never pricked the walking player");
        Assert.Equal(DamageSource.Cactus, player.Status.LastSource);
        var poison = StatusEffectRegistry.Require("poison").Bit;
        _server.TickUntil(() => (_server.InboxOf(client).EffectMask & poison) != 0, "the client never heard of the poison", 20);
    }

    [Fact]
    public void SandFromHighUpHurtsAPlayerAndAMobUnderIt()
    {
        var (client, player) = _server.SurvivalMage("Ana");
        using var _1 = client;
        _server.ClearMobs();
        player.Position = new Vector3(MathF.Floor(player.Position.X) + 0.5f, _server.FloorY + 1 + Camera.EyeHeight,
            MathF.Floor(player.Position.Z) + 0.5f);
        var health = player.Status.Health;
        DropSandOver(client, player, player.Position);
        _server.TickUntil(() => player.Status.Health < health, "the sand never hurt the player", 20);
        Assert.Equal(DamageSource.FallingBlock, player.Status.LastSource);

        // The mob has nobody to chase, so it stands under its own
        player.Creative = true;
        var mob = _server.Spawn(player, 4f, entity: "goblin");
        var mobHealth = mob.Health;
        DropSandOver(client, player, mob.Position);
        _server.TickUntil(() => mob.Health < mobHealth, "the sand never hurt the mob", 20);
    }
}
