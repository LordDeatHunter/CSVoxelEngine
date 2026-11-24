using System;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The charged heavy blow and the quicker dagger: a tap swings the chain, a hold past the tap window charges, a full
/// charge released is the heavy blow and an early release swings the chain; a player who cannot pay never charges;
/// the blow deals its blade's factor and restarts the chain after it; the server paces it by its charge and refuses it
/// from a blade without one; and a dagger's own swing length raises its pace on the server and in its damage per second.
/// </summary>
public sealed class HeavyAttackTests
{
    public HeavyAttackTests() => TestContent.EnsureLoaded();

    private static readonly HeavyProfile Profile = new(ChargeSeconds: 0.5f, DamageFactor: 2.5f, StaminaCost: 15f);
    private const float Dt = 1f / 60f;

    // Holds the button for the given seconds after a press, returning every step that was not None
    private static HeavyChargeStep[] Hold(HeavyCharge charge, float seconds, bool canAfford = true)
    {
        var steps = new System.Collections.Generic.List<HeavyChargeStep>();
        var first = charge.Update(Dt, justPressed: true, holding: true, Profile, canAfford);
        if (first != HeavyChargeStep.None) steps.Add(first);
        for (var t = Dt; t < seconds; t += Dt)
        {
            var step = charge.Update(Dt, justPressed: false, holding: true, Profile, canAfford);
            if (step != HeavyChargeStep.None) steps.Add(step);
        }
        steps.Add(charge.Update(Dt, justPressed: false, holding: false, Profile, canAfford));
        return steps.ToArray();
    }

    [Fact]
    public void ATapSwingsTheChainWithoutCharging() =>
        Assert.Equal([HeavyChargeStep.Tap], Hold(new HeavyCharge(), CombatConfig.HeavyTapSeconds * 0.5f));

    [Fact]
    public void AFullHoldChargesAndReleasesTheHeavyBlow() =>
        Assert.Equal([HeavyChargeStep.BeginCharge, HeavyChargeStep.Heavy],
            Hold(new HeavyCharge(), CombatConfig.HeavyTapSeconds + Profile.ChargeSeconds + 0.1f));

    [Fact]
    public void AnEarlyReleaseDropsTheChargeForTheChain() =>
        Assert.Equal([HeavyChargeStep.BeginCharge, HeavyChargeStep.Early],
            Hold(new HeavyCharge(), CombatConfig.HeavyTapSeconds + Profile.ChargeSeconds * 0.4f));

    [Fact]
    public void APlayerWhoCannotPayNeverChargesAndTapsOnRelease()
    {
        var charge = new HeavyCharge();
        Assert.Equal([HeavyChargeStep.Tap], Hold(charge, CombatConfig.HeavyTapSeconds + Profile.ChargeSeconds + 0.1f, canAfford: false));
        Assert.False(charge.Charging);
    }

    [Fact]
    public void TheHeavyBlowDealsItsBladesFactorAndRestartsTheChain()
    {
        var sword = ItemRegistry.All.First(i => i.Heavy != null);
        var cut = Combat.SwordDamage(sword, SwordSwing.Cut);
        var heavy = Combat.SwordDamage(sword, SwordSwing.Heavy);
        Assert.Equal((int)MathF.Round(Mining.EntityDamage(sword) * sword.Heavy!.DamageFactor, MidpointRounding.AwayFromZero), heavy);
        Assert.True(heavy > cut);

        var combo = new SwordCombo();
        Assert.True(combo.BeginHeavy());
        Assert.Equal(SwordSwing.Heavy, combo.Swing);
        Assert.False(combo.BeginHeavy());
        Assert.False(combo.Advance());
        Assert.True(combo.Press());
        Assert.Equal(SwordSwing.Cut, combo.Swing);
    }

    [Fact]
    public void TheServerPacesAHeavyBlowByItsChargeAndRefusesOneFromABladeWithout()
    {
        var sword = ItemRegistry.All.First(i => i.Heavy != null);
        var gap = AttackPacing.MinGapSeconds(NetAttackKind.Punch, NetAttackKind.SwordHeavy, sword);
        Assert.True(gap >= sword.Heavy!.ChargeSeconds);

        var plain = ItemRegistry.All.First(i => i.Attack == AttackPattern.Slice);
        Assert.True(float.IsPositiveInfinity(AttackPacing.MinGapSeconds(NetAttackKind.Punch, NetAttackKind.SwordHeavy, plain)));
    }

    [Fact]
    public void ADaggersOwnSwingLengthQuickensItsPaceAndRaisesItsDamagePerSecond()
    {
        var dagger = ItemRegistry.All.First(i => i.SwingSeconds is { } s && s < PlayerModel.SliceDuration);
        Assert.Equal(dagger.SwingSeconds!.Value, AttackPacing.MinGapSeconds(NetAttackKind.Slice, NetAttackKind.Slice, dagger));
        var perHit = WeaponPace.AverageHit(dagger);
        Assert.True(WeaponPace.DamagePerSecond(dagger) > perHit / PlayerModel.SliceDuration);
    }

    [Fact]
    public void AHeavyAttackOrASwingLengthOnTheWrongBladeOrOutOfRangeRefusesTheItem()
    {
        var def = new ItemDefinition.HeavyDefinition { ChargeSeconds = 0.5f, DamageFactor = 2f, StaminaCost = 10f };
        Assert.NotNull(ItemLoader.ParseHeavy(def, AttackPattern.Sword, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseHeavy(def, AttackPattern.Slice, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseHeavy(
            new ItemDefinition.HeavyDefinition { ChargeSeconds = 0.5f, DamageFactor = 0.5f, StaminaCost = 10f },
            AttackPattern.Sword, "test"));
        Assert.Equal(0.5f, ItemLoader.ParseSwingSeconds(0.5f, AttackPattern.Slice, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseSwingSeconds(0.5f, AttackPattern.Sword, "test"));
        Assert.Throws<InvalidOperationException>(() => ItemLoader.ParseSwingSeconds(5f, AttackPattern.Slice, "test"));
    }
}
