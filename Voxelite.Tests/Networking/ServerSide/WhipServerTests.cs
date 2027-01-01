using System;
using System.Numerics;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Whips;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>A remote player's whip over a loopback server, struck at training dummies (which count what they take), and the
/// hold that asks for it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WhipServerTests : IDisposable
{
    private readonly CastingServer _server = new();
    private readonly NetworkClient _client;
    private readonly ServerPlayer _player;
    private readonly TrainingDummy _near;
    private readonly TrainingDummy _far;
    private readonly WhipProfile _whip;

    public WhipServerTests()
    {
        (_client, _player) = _server.Mage("Ana");
        var item = ContentRegistry.RequireItem("barbed_whip");
        _whip = item.Whip!;
        Assert.True(_player.Inventory.Add(item.Id));
        Assert.True(_player.Inventory.PickBlock(item.Id));
        _near = (TrainingDummy)_server.Spawn(_player, 2f, 0f, TrainingDummy.EntityName);
        _far = (TrainingDummy)_server.Spawn(_player, 4f, 0f, TrainingDummy.EntityName);
    }

    public void Dispose() => _server.Dispose();

    private Vector3 Aim => Vector3.Normalize(_near.Position - _player.Position);

    private bool Accepted(WorldIntent intent)
    {
        var inbox = _server.InboxOf(_client);
        _server.Send(_client, intent);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the intent was never answered");
        return inbox.Results[seq];
    }

    // A whip held up for the given time, let go and landed with a claim of a full charge: what it dealt
    private int Lash(double heldSeconds)
    {
        var before = _near.TotalDamage;
        Assert.True(Accepted(WorldIntent.HeavyCharge(_player.Position, Aim, lowered: false)));
        _server.TickFor(heldSeconds);
        Accepted(WorldIntent.WhipLetGo(_player.Position, Aim));
        _server.TickFor(WhipConfig.LashSeconds);
        Accepted(WorldIntent.AttackWith(_player.Position, Aim, NetAttackKind.WhipLash, 1f));
        return _near.TotalDamage - before;
    }

    [Fact]
    public void TheServersOwnClockDecidesWhetherAndHowHardALashLands()
    {
        // Let go in the wind-up, whatever is claimed
        Assert.Equal(0, Lash(_whip.WindupSeconds * 0.4));
        _server.TickFor(1.0);

        // Let go halfway to the full charge
        var half = Lash((_whip.WindupSeconds + _whip.FullSeconds) / 2.0);
        Assert.InRange(half, 1, _whip.DamageAt(1f) - 1);
        _server.TickFor(1.0);

        Assert.Equal(_whip.DamageAt(1f), Lash(_whip.FullSeconds));

        // A hold is good for one blow
        _server.TickFor(1.0);
        Assert.False(Accepted(WorldIntent.AttackWith(_player.Position, Aim, NetAttackKind.WhipLash, 1f)));
    }

    [Fact]
    public void ALashStrikesOnlyTheNearestInLine()
    {
        Assert.True(Lash(_whip.FullSeconds) > 0);
        Assert.Equal(0, _far.TotalDamage);
    }

    [Fact]
    public void OverTheShoulderALashStrikesWhatTheCrosshairRestsOnAndIsDrawnToItsSkin()
    {
        var eye = _player.Position;
        var camera = eye - Aim * 3.5f + new Vector3(0f, 0.7f, 0f) + Vector3.Cross(Aim, Vector3.UnitY) * 0.9f;
        var view = Vector3.Normalize(_near.Position - camera);
        var chunks = _server.World.GetChunkManager();

        var way = WhipAim.WayTo(_server.World.Mobs, eye, camera, view, _whip.Range, chunks, null);
        var end = WhipAim.Find(_server.World.Mobs, eye, way, _whip.Range, chunks, null);

        Assert.Same(_near, end.Mob);
        Assert.True(Vector3.Distance(eye, end.Tip) < Vector3.Distance(eye, _near.Position));
    }

    [Fact]
    public void LettingGoInTheWindUpCancelsAndHoldingOnStrikesByItself()
    {
        const float dt = 1f / 64f;
        var charge = new WhipCharge();
        Assert.Equal(WhipStep.Raise, charge.Update(dt, holding: true, _whip));
        for (var held = dt; held < _whip.WindupSeconds * 0.9f; held += dt)
            Assert.Equal(WhipStep.None, charge.Update(dt, holding: true, _whip));
        Assert.Equal(WhipStep.Cancel, charge.Update(dt, holding: false, _whip));
        for (var after = 0f; after < _whip.CycleSeconds; after += dt)
            Assert.Equal(WhipStep.None, charge.Update(dt, holding: false, _whip));

        // Never let go: it lands at full strength, and again
        var landed = 0;
        for (var held = 0f; held < _whip.CycleSeconds * 2.2f; held += dt)
        {
            if (charge.Update(dt, holding: true, _whip) != WhipStep.Land) continue;
            landed++;
            Assert.Equal(1f, charge.Share);
        }
        Assert.Equal(2, landed);
    }
}
