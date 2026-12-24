using System;
using System.Diagnostics;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The spell forms of forms-a over a loopback server with two clients: a thrown form (the volley), a ground form
/// (the spikes) and a held form (the jet) each hurt a mob on the server from the caster's intents alone, and the
/// other client is shown them (the bodies with their shapes, the jet on the caster's staff). A charge is timed by
/// the server from the two intents that begin and end it, shown to the others while it is held, costs more the
/// longer the server saw it held, and a hard blow breaks it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FormsALoopbackTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static Vector3 AimAt(ServerPlayer player, Mob mob) =>
        Vector3.Normalize(mob.Position + new Vector3(0f, 0.3f, 0f) - player.Position);

    // Sends the cast intent, as a held button does, until `done`
    private void CastUntil(NetworkClient client, ServerPlayer player, Mob target, Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 60)
        {
            _s.Send(client, WorldIntent.Cast(player.Position, AimAt(player, target), 0));
            _s.Tick();
        }
        Assert.True(done(), what);
    }

    [Theory]
    [InlineData("metal:_,_,_,_", SpellBodyShape.Shard)]
    [InlineData("frost:_,_,_,_", SpellBodyShape.Spike)]
    public void AFormCastOnceHurtsAMobOnTheServerAndTheWatcherIsShownItsBodies(string circle, SpellBodyShape shape)
    {
        using var watcher = _s.Connect("Watcher");
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        var reading = CastingServer.Bind(mage, circle);
        var slime = _s.Spawn(mage, 4f, size: 6);
        var health = slime.Health;
        var watching = _s.InboxOf(watcher);

        CastUntil(client, mage, slime, () => slime.Health < health, "the form never hurt the slime");
        // What the watcher draws them with is the spell's own look
        SpellBodyView shown = default;
        CastUntil(client, mage, slime, () =>
        {
            var at = watching.Bodies.FindIndex(b => b.Shape == shape);
            if (at >= 0) shown = watching.Bodies[at];
            return at >= 0;
        }, $"the watcher was never shown a {shape}");
        Assert.Equal(SpellLook.SpriteOf(reading), shown.Sprite);
        Assert.True(Vector3.Distance(SpellLook.ColorOf(reading), shown.ColorSrgb) < 0.01f);
        Assert.True(shown.Radius > 0f);

        // And they go again for it when the casting stops
        _s.TickUntil(() => watching.Bodies.Count == 0, "the watcher still holds bodies after the casting stopped", 30);
    }

    [Fact]
    public void AHeldJetHurtsAMobOnTheServerAndTheWatcherIsShownItOnTheCastersStaff()
    {
        using var watcher = _s.Connect("Watcher");
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        var reading = CastingServer.Bind(mage, "water:_,_,_,_");
        var slime = _s.Spawn(mage, 4f, size: 6);
        var health = slime.Health;
        var watching = _s.InboxOf(watcher);

        CastUntil(client, mage, slime, () => slime.Health < health, "the jet never hurt the slime");
        CastUntil(client, mage, slime,
            () => watching.ListedStaff.TryGetValue("Mage", out var staff) && staff.Channel.Form == ChannelForm.Jet,
            "the watcher was never shown the jet");
        var shown = watching.ListedStaff["Mage"].Channel;
        Assert.Equal(SpellLook.SpriteOf(reading), shown.Sprite);
        Assert.True(shown.Spread > 0f && shown.Range > 0f);

        _s.Send(client, WorldIntent.UseRelease(mage.Position, Vector3.UnitX));
        _s.TickUntil(() => !watching.ListedStaff["Mage"].Channel.IsHeld, "the released jet is still listed");
    }

    // Begins a charge, lets the server see it held for `seconds`, releases it, and returns the mana it cost
    private float ChargedCastCost(NetworkClient client, ServerPlayer mage, double seconds)
    {
        mage.Status.Mana.Restore(1000f);
        var before = mage.Status.Mana.Current;
        var aim = Vector3.UnitX;
        _s.Send(client, WorldIntent.ChargeStart(mage.Position, aim, 0));
        _s.TickUntil(() => mage.Context.Charge.IsHeld, "the server never began the charge");
        _s.TickFor(seconds);
        _s.Send(client, WorldIntent.ChargeRelease(mage.Position, aim, 0));
        _s.TickUntil(() => !mage.Context.Charge.IsHeld, "the server never ended the charge");
        _s.Tick();
        return before - mage.Status.Mana.Current;
    }

    [Fact]
    public void TheServerTimesAChargeShowsItToTheOthersAndChargesMoreForALongerHold()
    {
        using var watcher = _s.Connect("Watcher");
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        var reading = CastingServer.Bind(mage, "frost:_,_,_,_");
        Assert.True(reading.Chargeable);
        var watching = _s.InboxOf(watcher);

        // A tap is the plain cast at the plain price
        var tap = ChargedCastCost(client, mage, 0.0);
        Assert.InRange(tap, reading.ManaCost - 1.01f, reading.ManaCost + 0.01f);
        _s.TickFor(1.5);

        // Held, the others see the orbs fill; the release names no time, so the price is the server's own measure
        mage.Status.Mana.Restore(1000f);
        var before = mage.Status.Mana.Current;
        _s.Send(client, WorldIntent.ChargeStart(mage.Position, Vector3.UnitX, 0));
        _s.TickUntil(() => watching.ListedStaff.TryGetValue("Mage", out var staff) && staff.Charge.IsHeld,
            "the watcher was never shown the charge");
        var early = watching.ListedStaff["Mage"].Charge;
        _s.TickFor(SpellChargeConfig.FullSeconds + 0.5);
        var late = watching.ListedStaff["Mage"].Charge;
        Assert.Equal(early.Orbs, late.Orbs);
        Assert.True(late.Level > early.Level, "the charge the watcher sees does not fill");
        _s.Send(client, WorldIntent.ChargeRelease(mage.Position, Vector3.UnitX, 0));
        _s.TickUntil(() => !watching.ListedStaff["Mage"].Charge.IsHeld, "the released charge is still shown");
        var full = before - mage.Status.Mana.Current;

        Assert.True(full > tap + 0.5f, $"a full charge cost {full}, a tap {tap}");
        Assert.True(full <= reading.ManaCost * SpellCharge.CostFactor(1f) + 1f);
    }

    [Fact]
    public void AHardBlowBreaksAChargeAndItsReleaseCastsNothing()
    {
        var (client, mage) = _s.Mage("Mage");
        using var session = client;
        CastingServer.Bind(mage, "frost:_,_,_,_");
        mage.Status.Mana.Restore(1000f);

        _s.Send(client, WorldIntent.ChargeStart(mage.Position, Vector3.UnitX, 0));
        _s.TickUntil(() => mage.Context.Charge.IsHeld, "the server never began the charge");
        // A scratch does not break it
        mage.Status.TakeDamage(1);
        _s.TickFor(0.3);
        Assert.True(mage.Context.Charge.IsHeld);
        mage.Status.TakeDamage(SpellChargeConfig.InterruptDamage);
        _s.TickUntil(() => !mage.Context.Charge.IsHeld, "a hard blow did not break the charge", 10);

        var mana = mage.Status.Mana.Current;
        _s.Send(client, WorldIntent.ChargeRelease(mage.Position, Vector3.UnitX, 0));
        _s.TickFor(0.5);
        Assert.True(mage.Status.Mana.Current >= mana, "the release of a broken charge still cast");
        Assert.Empty(_s.Bodies);
    }
}
