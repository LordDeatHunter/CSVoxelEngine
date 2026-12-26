using System;
using VoxelEngine.Networking.Client;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The Field Guide over a loopback server: the server decides what a player discovered, and that player's client, and no
/// other, is sent it with the inventory it mirrors.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FieldGuideServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void WhatThePlayerHitsAndObtainsReachesTheirClientAlone()
    {
        var (ana, anaPlayer) = _server.Mage("Ana");
        var (bo, _) = _server.Mage("Bo");
        var mob = _server.Spawn(anaPlayer, 3f);
        var kind = mob.Type.Name;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;

        // The mirror a client keeps: its own inventory, filled by the server's snapshots
        Inventory? Mirror(Inventory into, NetworkClient client)
        {
            if (_server.InboxOf(client).Inventory is not { } data) return null;
            into.Import(data);
            return into;
        }

        _server.World.Strikes.StrikeMob(mob, 1, anaPlayer.Position, anaPlayer.Status);
        anaPlayer.Inventory.Add(dirt);
        anaPlayer.InventoryChanged = true;

        var mirror = Inventory.Empty();
        _server.TickUntil(() => Mirror(mirror, ana)?.Creatures.Contains(kind) == true && mirror.Knows(dirt),
            "Ana's client never heard of what they discovered");
        var other = Mirror(Inventory.Empty(), bo);
        Assert.False(other?.Creatures.Contains(kind) == true);
        Assert.False(other?.Knows(dirt) == true);
    }
}
