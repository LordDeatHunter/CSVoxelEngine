using System;
using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// A channeled shape (the beam): held, it is delivered once per tick and drains its cost a second rather than a
/// cost per delivery; only its first delivery starts the channel; each delivery deals less than a cast; and
/// only the stage the caster holds is channeled, never a payload.
/// </summary>
public sealed class ChannelTests
{
    private const double Start = 50.0;

    public ChannelTests() => TestContent.EnsureLoaded();

    private static SpellPart Part(SpellPartKind kind, bool channeled) =>
        SpellPartRegistry.All.OrderBy(p => p.Key, StringComparer.Ordinal)
            .First(p => p.Kind == kind && p.Channeled == channeled && p.Tags.Contains("basic"));

    private static SpellPart[] Channel => [Part(SpellPartKind.Element, false), Part(SpellPartKind.Shape, true)];

    private static PlayerContext Holding(SpellPart[] parts, out SpellStats stats)
    {
        var inventory = StaffFixture.Holding("wooden_staff", out var staff, out var stack);
        stats = StaffFixture.Bind(staff, stack, 0, parts);
        return StaffFixture.Player(inventory);
    }

    private static CastVerdict Cast(PlayerContext player, CastPacing pacing, double now, out SpellCast cast) =>
        CastRules.TryCast(player, 0, pacing, now, 0.0, spend: true, out cast);

    [Fact]
    public void AHeldChannelIsDeliveredOncePerTickAndDrainsItsCostASecond()
    {
        var player = Holding(Channel, out var stats);
        Assert.True(stats.Channeled);
        var pacing = new CastPacing();
        var mana = player.Health!.Mana;
        var before = mana.Current;
        var tick = (double)SpellConfig.ChannelTickSeconds;
        Assert.True(stats.IntervalSeconds <= tick && tick < SpellConfig.CastCooldownSeconds);

        // Asked twice a tick for a second: every other ask is too soon
        var delivered = 0;
        var asks = (int)Math.Round(1.0 / tick) * 2;
        for (var i = 0; i < asks; i++)
        {
            var verdict = Cast(player, pacing, Start + i * tick * 0.5, out _);
            Assert.Equal(i % 2 == 0 ? CastVerdict.Cast : CastVerdict.Cooldown, verdict);
            if (verdict == CastVerdict.Cast) delivered++;
        }

        Assert.Equal(asks / 2, delivered);
        Assert.Equal(stats.Cost, before - mana.Current, 0.05f);
        Assert.True(stats.TickCost < stats.Cost);
    }

    [Fact]
    public void ACastSpellStillBillsItsWholeCostPerCast()
    {
        var player = Holding(StaffFixture.ValidRecipe(StaffFixture.Staff("wooden_staff")), out var stats);
        Assert.False(stats.Channeled);
        var before = player.Health!.Mana.Current;

        Assert.Equal(CastVerdict.Cast, Cast(player, new CastPacing(), Start, out _));

        Assert.Equal(stats.Cost, stats.TickCost);
        Assert.Equal(stats.Cost, before - player.Health.Mana.Current, 4);
    }

    [Fact]
    public void AChannelRunsDryInsteadOfOverdrawing()
    {
        var player = Holding(Channel, out var stats);
        var pacing = new CastPacing();
        var mana = player.Health!.Mana;
        var now = Start;

        var delivered = 0;
        while (Cast(player, pacing, now, out _) == CastVerdict.Cast)
        {
            delivered++;
            now += SpellConfig.ChannelTickSeconds;
            Assert.True(delivered < 10_000);
        }

        Assert.True(delivered > 1);
        Assert.True(mana.Current >= 0f && mana.Current < stats.TickCost);
        Assert.Equal(CastVerdict.NoMana, Cast(player, pacing, now, out _));
    }

    [Fact]
    public void OnlyTheFirstDeliveryStartsTheChannel()
    {
        var player = Holding(Channel, out var stats);
        var pacing = new CastPacing();
        var tick = (double)SpellConfig.ChannelTickSeconds;
        Assert.True(stats.Channeled);

        Assert.Equal(CastVerdict.Cast, Cast(player, pacing, Start, out var first));
        Assert.False(first.Continuing);
        Assert.Equal(CastVerdict.Cast, Cast(player, pacing, Start + tick, out var second));
        Assert.True(second.Continuing);

        // Letting go for longer than the lapse starts a new one
        var later = Start + tick + SpellConfig.ChannelLapseSeconds * 2;
        Assert.Equal(CastVerdict.Cast, Cast(player, pacing, later, out var again));
        Assert.False(again.Continuing);
    }

    [Fact]
    public void ACastNeverContinuesAnything()
    {
        var pacing = new CastPacing();

        pacing.Mark(Start, channeled: true);
        pacing.Mark(Start + 0.01);
        Assert.False(pacing.Continued);
        pacing.Mark(Start + 0.02, channeled: true);
        Assert.False(pacing.Continued);
        pacing.Mark(Start + 0.03, channeled: true);
        Assert.True(pacing.Continued);
    }

    [Fact]
    public void OneDeliveryDealsLessThanACastAndNeverNothing()
    {
        var cast = new SpellRecipe([Part(SpellPartKind.Element, false), Part(SpellPartKind.Shape, false)]).Compile();
        foreach (var factor in new[] { 0.01f, 1f, 3f, 20f })
        {
            var whole = SpellImpactRules.DamageFor(cast with { DamageFactor = factor });
            var tick = SpellImpactRules.DamageFor(cast with { DamageFactor = factor, Channeled = true });
            Assert.InRange(tick, 1, whole);
        }
        Assert.True(SpellImpactRules.DamageFor(cast with { DamageFactor = 20f, Channeled = true })
                    < SpellImpactRules.DamageFor(cast with { DamageFactor = 20f }));
    }

    [Fact]
    public void OnlyTheStageTheCasterHoldsIsChanneled()
    {
        var payload = SpellPartRegistry.All.First(p => p.OnHit == SpellOnHit.Payload);
        SpellPart[] cast = [Part(SpellPartKind.Element, false), Part(SpellPartKind.Shape, false)];
        var player = StaffFixture.Player(Inventory());

        var held = new SpellRun(player, new SpellDesign([[.. Channel, payload], Channel]));
        Assert.True(held.StatsOf(0).Channeled);
        Assert.False(held.StatsOf(1).Channeled);
        Assert.True(held.Design.Compile().Channeled);

        var carried = new SpellRun(player, new SpellDesign([[.. cast, payload], Channel]));
        Assert.False(carried.StatsOf(0).Channeled);
        Assert.False(carried.StatsOf(1).Channeled);
        Assert.False(carried.Design.Compile().Channeled);
    }

    private static VoxelEngine.UI.InventoryPanel.Inventory Inventory() => VoxelEngine.UI.InventoryPanel.Inventory.Empty();
}
