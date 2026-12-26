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
/// The charged heavy blow and the quicker dagger: a tap swings the chain, a hold past the tap window charges, and a
/// release then is the heavy blow, stronger the longer it charged; a hold that may not charge yet waits;
/// the full blow deals its blade's factor and restarts the chain after it; the server caps the charge a client claims by
/// its own clock and refuses the blow from a blade without one; and a dagger's own swing length raises its pace on the server and in its damage per second.
/// </summary>
public sealed class HeavyAttackTests
{
    public HeavyAttackTests() => TestContent.EnsureLoaded();

    private static readonly HeavyProfile Profile = new(ChargeSeconds: 0.5f, DamageFactor: 2.5f, StaminaCost: 15f);
    private const float Dt = 1f / 60f;

    // Holds the button for the given seconds after a press, returning every step that was not None
    private static HeavyChargeStep[] Hold(HeavyCharge charge, float seconds, bool canCharge = true)
    {
        var steps = new System.Collections.Generic.List<HeavyChargeStep>();
        var first = charge.Update(Dt, justPressed: true, holding: true, Profile, canCharge);
        if (first != HeavyChargeStep.None) steps.Add(first);
        for (var t = Dt; t < seconds; t += Dt)
        {
            var step = charge.Update(Dt, justPressed: false, holding: true, Profile, canCharge);
            if (step != HeavyChargeStep.None) steps.Add(step);
        }
        steps.Add(charge.Update(Dt, justPressed: false, holding: false, Profile, canCharge));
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
    public void ALongerChargeNeverReleasesAWeakerBlowAndAFullOneIsWhole()
    {
        var last = -1f;
        for (var charged = 0.05f; charged < Profile.ChargeSeconds * 1.5f; charged += 0.05f)
        {
            var charge = new HeavyCharge();
            Assert.Equal([HeavyChargeStep.BeginCharge, HeavyChargeStep.Heavy], Hold(charge, CombatConfig.HeavyTapSeconds + charged));
            Assert.InRange(charge.Share, last, 1f);
            if (charged < Profile.ChargeSeconds * 0.9f) Assert.True(charge.Share < 1f, $"{charged} s already charged in full");
            last = charge.Share;
        }
        Assert.Equal(1f, last);
    }

    [Fact]
    public void AHoldThatMayNotChargeNeverDoesAndIsNoTapEither()
    {
        var charge = new HeavyCharge();
        Assert.Equal([HeavyChargeStep.Late], Hold(charge, CombatConfig.HeavyTapSeconds + Profile.ChargeSeconds + 0.1f, canCharge: false));
        Assert.False(charge.Charging);
    }

    [Fact]
    public void AHoldBeganDuringASwingChargesInFullOnceItMay()
    {
        var charge = new HeavyCharge();
        charge.Update(Dt, justPressed: true, holding: true, Profile, canCharge: false);
        for (var t = 0f; t < CombatConfig.HeavyTapSeconds + Profile.ChargeSeconds * 2f; t += Dt)
            Assert.Equal(HeavyChargeStep.None, charge.Update(Dt, justPressed: false, holding: true, Profile, canCharge: false));

        // The time held while it could not go up counts for nothing
        Assert.Equal(HeavyChargeStep.BeginCharge, charge.Update(Dt, justPressed: false, holding: true, Profile, canCharge: true));
        charge.Update(Profile.ChargeSeconds * 0.5f, justPressed: false, holding: true, Profile, canCharge: true);
        Assert.Equal(HeavyChargeStep.Heavy, charge.Update(Dt, justPressed: false, holding: false, Profile, canCharge: true));
        Assert.InRange(charge.Share, 0.01f, 0.99f);
    }

    [Fact]
    public void ABladeWithoutAHeavyBlowNeverCharges()
    {
        var charge = new HeavyCharge();
        charge.Update(Dt, justPressed: true, holding: true, heavy: null, canCharge: true);
        Assert.Equal(HeavyChargeStep.None, charge.Update(5f, justPressed: false, holding: true, heavy: null, canCharge: true));
        Assert.Equal(HeavyChargeStep.Late, charge.Update(Dt, justPressed: false, holding: false, heavy: null, canCharge: true));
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
        Assert.True(combo.Click());
        Assert.Equal(SwordSwing.Cut, combo.Swing);
    }

    [Fact]
    public void MoreChargeNeverDealsLessShovesLessOrCostsLessAndTheWeakestBlowIsNoBetterThanACut()
    {
        foreach (var sword in ItemRegistry.All.Where(i => i.Heavy != null))
        {
            var heavy = sword.Heavy!;
            var full = Combat.SwordDamage(sword, SwordSwing.Heavy);
            Assert.InRange(Combat.SwordDamage(sword, SwordSwing.Heavy, charge: 0f), 1, Combat.SwordDamage(sword, SwordSwing.Cut));
            Assert.True(Combat.SwordDamage(sword, SwordSwing.Heavy, charge: 0.5f) < full, $"half a charge of {sword.Name} deals it all");
            for (var share = 0f; share < 1f; share += 0.1f)
            {
                var more = MathF.Min(1f, share + 0.1f);
                Assert.True(Combat.SwordDamage(sword, SwordSwing.Heavy, charge: more) >= Combat.SwordDamage(sword, SwordSwing.Heavy, charge: share));
                Assert.True(SwordSwings.ShoveFactor(SwordSwing.Heavy, more) >= SwordSwings.ShoveFactor(SwordSwing.Heavy, share));
                Assert.True(SwordSwings.HitStopWeight(SwordSwing.Heavy, more) >= SwordSwings.HitStopWeight(SwordSwing.Heavy, share));
                Assert.True(heavy.StaminaCostAt(more) >= heavy.StaminaCostAt(share));
            }
            Assert.Equal(heavy.StaminaCost, heavy.StaminaCostAt(1f));
        }
    }

    [Fact]
    public void ABlowIsOnlyAsChargedAsTheServersOwnClockAllows()
    {
        var swords = ItemRegistry.All.Where(i => i.Heavy != null).Take(2).ToArray();
        var (sword, other) = (swords[0], swords[1]);
        var rise = PlayerModel.SwordImpactProgress(SwordSwing.Heavy) * PlayerModel.SwordDuration(SwordSwing.Heavy);
        var strike = rise - PlayerModel.SwordChargeHoldProgress * PlayerModel.SwordDuration(SwordSwing.Heavy);
        var charge = sword.Heavy!.ChargeSeconds;
        var blade = new BladeCharge();

        // A blade never seen going up, whatever the client says of it
        Assert.Equal(0f, blade.ShareAt(sword, 1f, 100.0, 0.0));

        // An honest blow lands a strike after its release: its own share stands, full or not, and less is never raised
        blade.Raise(sword, 100.0);
        Assert.Equal(1f, blade.ShareAt(sword, 1f, 100.01 + charge + strike, 0.0));
        Assert.Equal(0.5f, blade.ShareAt(sword, 0.5f, 100.01 + charge * 0.5f + strike, 0.0));
        Assert.Equal(0.2f, blade.ShareAt(sword, 0.2f, 200.0, 0.0));

        // A claim there was no time for is cut down, further the less time there was
        var half = blade.ShareAt(sword, 1f, 100.0 + charge * 0.5f + strike, 0.0);
        Assert.InRange(half, 0.01f, 0.99f);
        Assert.True(blade.ShareAt(sword, 1f, 100.0 + charge * 0.25f + strike, 0.0) < half);

        // Another blade, or a lowered one, has charged nothing
        Assert.Equal(0f, blade.ShareAt(other, 1f, 200.0, 0.0));
        blade.Lower();
        Assert.Equal(0f, blade.ShareAt(sword, 1f, 200.0, 0.0));
    }

    [Fact]
    public void TheServerTakesAnEarlyBlowAsSoonAsABladeCanFallAndRefusesOneFromABladeWithout()
    {
        var sword = ItemRegistry.All.First(i => i.Heavy != null);
        var player = new ServerPlayer(1, "Alice", System.Numerics.Vector3.Zero);
        var rise = PlayerModel.SwordImpactProgress(SwordSwing.Heavy) * PlayerModel.SwordDuration(SwordSwing.Heavy);
        Assert.True(player.TryAttack(NetAttackKind.SwordCut, sword, 10.0, 0.0));
        Assert.False(player.TryAttack(NetAttackKind.SwordHeavy, sword, 10.0 + rise * 0.5, 0.0));
        player.BladeCharge.Raise(sword, 10.0);
        Assert.True(player.TryAttack(NetAttackKind.SwordHeavy, sword, 10.01 + rise, 0.0));
        // The blow spent the charge: a second one needs the blade raised again
        Assert.Equal(0f, player.BladeCharge.ShareAt(sword, 1f, 100.0, 0.0));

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
