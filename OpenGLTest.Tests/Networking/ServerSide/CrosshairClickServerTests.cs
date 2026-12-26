using System;
using System.Numerics;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Whom a remote player's swing strikes, over a loopback server: the server casts the crosshair ray the client sent, so
/// a swing aimed at a rock never reaches the body showing behind it, and the same swing aimed at that body does.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CrosshairClickServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Theory]
    [InlineData(NetAttackKind.Punch, "copper_pickaxe")]
    [InlineData(NetAttackKind.Slice, "obsidian_dagger")]
    [InlineData(NetAttackKind.SwordCut, "iron_sword")]
    public void ASwingAimedAtARockNeverStrikesTheBodyBehindIt(NetAttackKind kind, string held)
    {
        var (client, player) = _server.Mage("Ana");
        var weapon = ContentRegistry.RequireItem(held).Id;
        Assert.True(player.Inventory.Add(weapon));
        Assert.True(player.Inventory.PickBlock(weapon));

        // The rock in the next cell, a dummy (which stands still) right behind it, showing over its top
        var eye = player.Position;
        var (x, y, z) = ((int)MathF.Floor(eye.X) + 1, _server.FloorY + 1, (int)MathF.Floor(eye.Z));
        _server.SetCell(x, y, z, CastingServer.Stone);
        var rockTop = new Vector3(x + 0.5f, y + 1f, z + 0.5f);
        var dummy = (TrainingDummy)_server.Spawn(player, rockTop.X + 1f - eye.X, rockTop.Z - eye.Z, TrainingDummy.EntityName);

        Swing(rockTop);
        Assert.Equal(0, dummy.TotalDamage);
        // Past the swing's own pace
        _server.TickFor(2.0);
        Swing(dummy.Position + new Vector3(0f, dummy.BodyHalfHeight * 0.5f, 0f));
        Assert.True(dummy.TotalDamage > 0, "the swing missed the body under the crosshair");

        void Swing(Vector3 at)
        {
            var inbox = _server.InboxOf(client);
            _server.Send(client, WorldIntent.AttackWith(player.Position, Vector3.Normalize(at - player.Position), kind));
            var seq = inbox.Seq;
            _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the swing was never answered");
            Assert.True(inbox.Results[seq], "the swing was refused");
        }
    }
}
