using System;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A self cast over a loopback server with two clients: the caster's intent (sneak + right-click, the self flag on the
/// wire) is decided on the server and lands on the caster there; the caster's client is told the effect and mirrors
/// what it does to the body; the other client sees the effect on the caster, the self-cast pose and the wrap. A charge
/// begun on yourself is timed by the server and lasts longer than a tap.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SelfCastServerTests : IDisposable
{
    private readonly CastingServer _s = new();
    private World? _clientWorld;

    public void Dispose()
    {
        _clientWorld?.SaveAndDispose();
        _s.Dispose();
    }

    private static StatusEffect StoneSkin => StatusEffectRegistry.Require(SelfEffects.StoneSkin);

    [Fact]
    public void ASelfCastLandsOnTheServerTheCastersClientAgreesAndTheOtherSeesIt()
    {
        var (casterClient, caster) = _s.SurvivalMage("Caster");
        var (watcherClient, _) = _s.SurvivalMage("Watcher");
        using var _1 = casterClient;
        using var _2 = watcherClient;
        CastingServer.Bind(caster, "earth:_,_,_,_");

        _s.Send(casterClient, WorldIntent.Cast(caster.Position, caster.Forward, 0, onSelf: true));
        var casterInbox = _s.InboxOf(casterClient);
        _s.TickUntil(() => casterInbox.Results.Count > 0, "the server never answered the self cast", 20);
        Assert.True(casterInbox.Results[casterInbox.Seq], "the server refused the self cast");
        Assert.True(caster.Effects.IsActive(StoneSkin), "the self cast did not land on its caster on the server");

        // The caster's client is told, and a client world mirroring that mask reads the same ward
        _s.TickUntil(() => (casterInbox.EffectMask & StoneSkin.Bit) != 0, "the caster's client was never told", 10);
        _clientWorld = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _clientWorld.GetChunkManager().Headless = true;
        _clientWorld.ClientMirror.ApplyNetworkEffects(casterInbox.EffectMask);
        var mirrored = _clientWorld.Camera.Effects!;
        Assert.Equal(caster.Effects.Ward, mirrored.Ward);
        Assert.Equal(caster.Effects.MoveFactor, mirrored.MoveFactor);
        Assert.Contains(casterInbox.SpellFx, fx => fx.Kind == SpellFxKind.Wrap && fx.CasterId == caster.Context.PlayerId);

        // The other client sees the stone skin on the caster, the pose and the wrap
        var watcherInbox = _s.InboxOf(watcherClient);
        _s.TickUntil(() => watcherInbox.ListedEffects.TryGetValue("Caster", out var mask) && (mask & StoneSkin.Bit) != 0,
            "the other client never saw the effect", 10);
        Assert.Equal(NetPlayerAction.SelfCast, watcherInbox.ListedActions["Caster"]);
        Assert.Contains(watcherInbox.SpellFx, fx => fx.Kind == SpellFxKind.Wrap && fx.CasterId == caster.Context.PlayerId);
    }

    [Fact]
    public void AChargeBegunOnYourselfIsTimedByTheServerAndLastsLonger()
    {
        var (client, caster) = _s.SurvivalMage("Caster");
        using var _1 = client;
        CastingServer.Bind(caster, "earth:_,_,_,_");

        _s.Send(client, WorldIntent.Cast(caster.Position, caster.Forward, 0, onSelf: true));
        _s.TickUntil(() => caster.Effects.IsActive(StoneSkin), "the tap never landed", 20);
        var tap = caster.Effects.RemainingSeconds(StoneSkin);
        caster.Effects.Remove(StoneSkin);
        _s.TickFor(1.0);

        _s.Send(client, WorldIntent.ChargeStart(caster.Position, caster.Forward, 0, onSelf: true));
        _s.TickUntil(() => caster.Context.Charge.IsHeld, "the server never began the charge", 10);
        Assert.True(caster.Context.Charge.OnSelf);
        _s.TickFor(2.5);
        _s.Send(client, WorldIntent.ChargeRelease(caster.Position, caster.Forward, 0));
        _s.TickUntil(() => caster.Effects.IsActive(StoneSkin), "the charged self cast never landed", 10);
        Assert.True(caster.Effects.RemainingSeconds(StoneSkin) > tap, "a full charge on yourself lasted no longer");
    }
}
