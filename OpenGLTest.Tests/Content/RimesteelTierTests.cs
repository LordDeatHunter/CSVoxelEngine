using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The rimesteel tools' core rules: they open no block steel's leave shut, a blow of one strikes a mob weak to frost harder
/// than any other mob, and the blades are the best thing to bring to the Magma Elemental without making him short work.
/// </summary>
public sealed class RimesteelTierTests
{
    public RimesteelTierTests() => TestContent.EnsureLoaded();

    private static readonly string[] Blades = ["sword", "dagger", "scythe"];
    private static readonly string[] Tools = ["pickaxe", "axe", "hoe", "hammer"];
    private static readonly string[] Armor = ["cap", "tunic", "pants", "boots", "gloves"];

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);

    [Fact]
    public void TheyOpenExactlyTheBlocksSteelsOpen()
    {
        foreach (var tool in Tools)
        {
            var (steel, rime) = (ItemOf($"steel_{tool}"), ItemOf($"rimesteel_{tool}"));
            foreach (var block in BlockType.Types.Values)
                Assert.True(Mining.CanMine(block.Id, steel) == Mining.CanMine(block.Id, rime), $"{tool} on {block.Name}");
        }
    }

    // Server mode draws no sparks or damage numbers, so neither the world nor the debris is ever read
    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private static int Taken(string kind, Item with, bool thrown)
    {
        var mob = new StillMob(new Vector3(8.5f, 2f, 8.5f), kind);
        var from = mob.Position - Vector3.UnitX;
        Assert.True(thrown
            ? Strikes().StrikeMob(mob, 20, from, tool: with)
            : Strikes().StrikeMob(mob, 20, from, blow: MobBlow.Melee, tool: with));
        return mob.LastHitDamage;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABlowOfOneHurtsAMobWeakToFrostMoreThanTheSameBlowOnAnother(bool thrown)
    {
        foreach (var tool in Blades.Concat(Tools))
        {
            var rime = ItemOf($"rimesteel_{tool}");
            Assert.True(Taken("magma_elemental", rime, thrown) > Taken("hellbrute", rime, thrown), tool);
            // Another metal's blow is the same to both
            var steel = ItemOf($"steel_{tool}");
            Assert.Equal(Taken("hellbrute", steel, thrown), Taken("magma_elemental", steel, thrown));
        }
    }

    // The swings a blade makes without a break: each one's damage under the kit's damage factor, and its length
    private static (int Damage, float Seconds)[] Swings(Item blade, float factor) => blade.Attack == AttackPattern.Sword
        ? new[] { SwordSwing.Cut, SwordSwing.BackCut, SwordSwing.Chop }
            .Select(s => (Combat.SwordDamage(blade, s, factor), PlayerModel.SwordDuration(s))).ToArray()
        : [(Combat.SliceDamage(blade, false, factor), Combat.SliceSeconds(blade)),
            (Combat.SliceDamage(blade, true, factor), Combat.SliceSeconds(blade))];

    private static float RimeKitDamageFactor() => Kit.Of("rime", "steel_sword", Armor.Select(p => $"rimesteel_{p}").ToArray()).AverageHit
                                                  / WeaponPace.AverageHit(ItemOf("steel_sword"));

    // Stand and trade as the ladder's boss times are read, with the on-hit effects rolled and ticking: damage a second
    private static float DamagePerSecond(string weapon, EntityType foe)
    {
        const float minutes = 60f;
        var blade = ItemOf(weapon);
        var swings = Swings(blade, RimeKitDamageFactor());
        var random = new Random(11);
        var effects = new StatusEffectSet { ImmunityCheck = e => foe.Immune.Contains(e) || (foe.FireProof && e == RegionDanger.BurningEffect) };
        var (time, damage) = (0f, 0f);
        for (var i = 0; time < minutes * 60f; i++)
        {
            var (hit, seconds) = swings[i % swings.Length];
            time += seconds;
            for (var left = seconds; left > 0f; left -= 0.05f)
                damage += effects.Tick(MathF.Min(left, 0.05f), foe.MaxHealth, foe.WeakTo);
            damage += Combat.VersusFrost(hit, foe.WeakTo.Contains(Mob.FrostEffect), blade.OnHit);
            foreach (var onHit in blade.OnHit)
                if (random.NextSingle() < onHit.Chance) effects.Apply(StatusEffectRegistry.Require(onHit.Effect), onHit.Scale);
        }
        return damage / time;
    }

    [Theory]
    [InlineData("rimesteel_sword")]
    [InlineData("rimesteel_dagger")]
    public void TheMagmaElementalFallsFastestToRimesteelYetTakesABossesTime(string weapon)
    {
        var boss = EntityRegistry.Require(MagmaElemental.EntityName);
        var seconds = boss.MaxHealth / DamagePerSecond(weapon, boss);
        // ZoneLadderTests' boss time is 50 to 130 s; well clear of its floor
        Assert.True(seconds is >= 56f and <= 130f, $"{weapon}: {seconds:0.0} s");
        foreach (var other in new[] { "steel_sword", "bleeding_edge", "cinder_sword", "magmasteel_sword", "vulcanite_dagger", "magmasteel_dagger" })
        {
            var theirs = boss.MaxHealth / DamagePerSecond(other, boss);
            Assert.True(seconds < theirs * 0.95f, $"{weapon}: {seconds:0.0} s, {other}: {theirs:0.0} s");
        }
    }
}
