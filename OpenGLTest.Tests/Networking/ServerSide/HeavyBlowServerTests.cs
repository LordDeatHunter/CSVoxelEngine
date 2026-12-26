using System;
using System.Numerics;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A remote player's heavy blow over a loopback server, struck on a training dummy (which counts what it takes): one let
/// go early lands for less than a full one, a full one for all of it, and a client that claims a charge its blade was
/// not up long enough for, or never raised at all, gets only what the server's clock saw.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HeavyBlowServerTests : IDisposable
{
    private readonly CastingServer _server = new();
    private readonly NetworkClient _client;
    private readonly ServerPlayer _player;
    private readonly TrainingDummy _dummy;
    private readonly Item _sword;

    public HeavyBlowServerTests()
    {
        (_client, _player) = _server.Mage("Ana");
        _sword = ContentRegistry.RequireItem("iron_sword");
        Assert.True(_player.Inventory.Add(_sword.Id));
        Assert.True(_player.Inventory.PickBlock(_sword.Id));
        _dummy = (TrainingDummy)_server.Spawn(_player, 2f, 0f, TrainingDummy.EntityName);
    }

    public void Dispose() => _server.Dispose();

    private Vector3 Aim => Vector3.Normalize(_dummy.Position - _player.Position);

    private static float LandSeconds =>
        PlayerModel.SwordImpactProgress(SwordSwing.Heavy) * PlayerModel.SwordDuration(SwordSwing.Heavy);

    private int Full => Combat.SwordDamage(_sword, SwordSwing.Heavy);

    private void Answered(WorldIntent intent)
    {
        var inbox = _server.InboxOf(_client);
        _server.Send(_client, intent);
        var seq = inbox.Seq;
        _server.TickUntil(() => inbox.Results.ContainsKey(seq), "the intent was never answered");
        Assert.True(inbox.Results[seq], $"the {intent.Kind} was refused");
    }

    private void Raise() => Answered(WorldIntent.HeavyCharge(_player.Position, Aim, lowered: false));

    // The damage a blow claiming the given charge dealt
    private int Blow(float claimed)
    {
        var before = _dummy.TotalDamage;
        Answered(WorldIntent.AttackWith(_player.Position, Aim, NetAttackKind.SwordHeavy, claimed));
        return _dummy.TotalDamage - before;
    }

    [Fact]
    public void AnEarlyBlowLandsForLessThanAFullOne()
    {
        Raise();
        _server.TickFor(LandSeconds);
        var early = Blow(0.3f);
        Assert.Equal(Combat.SwordDamage(_sword, SwordSwing.Heavy, charge: 0.3f), early);
        Assert.InRange(early, 1, Full - 1);

        _server.TickFor(PlayerModel.SwordDuration(SwordSwing.Heavy));
        Raise();
        _server.TickFor(_sword.Heavy!.ChargeSeconds + LandSeconds);
        Assert.Equal(Full, Blow(1f));
    }

    [Fact]
    public void AFullChargeClaimedWithoutTheTimeForItIsCutDown()
    {
        // Raised and struck in the same breath
        Raise();
        Assert.InRange(Blow(1f), 1, Full - 1);

        // Never raised, however long ago the last blow was
        _server.TickFor(5.0);
        Assert.Equal(Combat.SwordDamage(_sword, SwordSwing.Heavy, charge: 0f), Blow(1f));

        // Raised, lowered unstruck, and struck all the same
        _server.TickFor(1.0);
        Raise();
        _server.TickFor(2.0);
        Answered(WorldIntent.HeavyCharge(_player.Position, Aim, lowered: true));
        Assert.Equal(Combat.SwordDamage(_sword, SwordSwing.Heavy, charge: 0f), Blow(1f));
    }
}
