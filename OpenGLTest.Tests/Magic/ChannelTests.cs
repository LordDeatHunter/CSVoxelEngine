using System;
using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>A channeled shape (the beam).</summary>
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
}
