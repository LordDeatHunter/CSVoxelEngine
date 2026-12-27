using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The progression ladder (docs/agents/recipes-and-metalworks.md, "Progression pacing") as relations over the shipped
/// numbers, through the stand-and-trade <see cref="CombatModel"/>. Each zone names the kit it is made for; against
/// that kit the zone's common mob takes about ten of its blows to kill the player and a handful of the player's to
/// die; one kit below loses the trade clearly, two below badly; and every zone is harder than the one before it. Bosses
/// take a minute or two of hitting with their zone's kit. The best four trinkets with the best rolls lift a kit less
/// than a whole zone, and no worn regeneration lets a player stand in a zone's common mob.
/// </summary>
public sealed class ZoneLadderTests
{
    public ZoneLadderTests() => TestContent.EnsureLoaded();

    private static readonly string[] Pieces = ["cap", "tunic", "pants", "boots", "gloves"];

    private static string[] Set(string metal) => Pieces.Select(piece => $"{metal}_{piece}").ToArray();

    // A set another session adds (centipede leather, rimesteel) when it ships; until then the stand-in it is meant to
    // match (centipede leather is about iron's armor), or for rimesteel a kit halfway between steel and magmasteel
    private static Kit KitOrStandIn(string name, string weapon, string metal, Func<Kit> standIn) =>
        ContentRegistry.ItemIds.ContainsKey($"{metal}_cap") ? Kit.Of(name, weapon, Set(metal)) : standIn();

    private static Kit RimesteelStandIn()
    {
        var steel = Kit.Of("steel", "bleeding_edge", Set("steel"));
        var magmasteel = Kit.Of("magmasteel", "bleeding_edge", Set("magmasteel"));
        return steel with
        {
            Name = "rimesteel (stand-in)", Armor = (steel.Armor + magmasteel.Armor) / 2,
            Health = (steel.Health + magmasteel.Health) / 2,
        };
    }

    /// <summary>The kit each zone is made for, zone 0 (spawn) to 8 (the sky islands).</summary>
    private static Kit[] Kits() =>
    [
        Kit.Of("spawn: flint knife", "flint_knife"),
        Kit.Of("desert: dagger, some leather", "obsidian_dagger", "leather_cap", "leather_tunic"),
        Kit.Of("tower: full leather, dagger", "obsidian_dagger", Set("leather")),
        Kit.Of("pyramid: bronze", "bronze_sword", Set("bronze")),
        Kit.Of("jungle, sandworm: silver", "silver_sword", Set("silver")),
        KitOrStandIn("frost: centipede leather, iron sword", "iron_sword", "centipede",
            () => Kit.Of("frost: iron (centipede stand-in)", "iron_sword", Set("iron"))),
        Kit.Of("hell: steel", "steel_sword", Set("steel")),
        KitOrStandIn("volcano: rimesteel, vulcanite", "bleeding_edge", "rimesteel", RimesteelStandIn),
        Kit.Of("sky: magmasteel", "magmasteel_sword", Set("magmasteel")),
    ];

    /// <summary>Each zone's common hostile mobs as they meet the player there (zone 3, the pyramid's, comes
    /// with the pharaoh's rework).</summary>
    private static Dictionary<int, Foe[]> Foes() => new()
    {
        [0] = [Foe.Of("goblin", MobConfig.GoblinMeleeDamage, MobConfig.GoblinMeleeCooldownSeconds)],
        [1] =
        [
            Foe.Of("scorpion", ScorpionConfig.PinchDamage, ScorpionConfig.PinchCooldownSeconds),
            // The desert caves' giant scarab, by the snap it deals up close (its charge is a dodge, not a trade)
            Foe.Of("giant_scarab", GiantScarabConfig.SnapDamage, GiantScarabConfig.SnapCooldownSeconds),
        ],
        [2] = [Foe.Of("skeleton_warrior", MobConfig.SkeletonMeleeDamage, MobConfig.SkeletonMeleeCooldownSeconds)],
        [4] = [Foe.Of("centipede", WildlifeConfig.CentipedeBiteDamage, WildlifeConfig.CentipedeBiteCooldownSeconds)],
        [5] =
        [
            Foe.Of("yeti", YetiConfig.SwipeDamage, YetiConfig.SwipeCooldownSeconds),
            Foe.Of("frost_stalker", FrostMobConfig.StalkerPounceDamage, FrostMobConfig.StalkerPounceCooldownSeconds),
            Foe.Of("frost_wisp", FrostMobConfig.WispBoltDamage, FrostMobConfig.WispCastCooldownSeconds),
        ],
        [6] =
        [
            Foe.Of("hellbrute", MobConfig.HellbruteMeleeDamage, MobConfig.HellbruteMeleeCooldownSeconds),
            // The magma deep over the barrier, at the deepest cave tier
            Foe.Of("magmaborn", MobConfig.CaveMagmabornMeleeDamage, MobConfig.CaveMagmabornMeleeCooldownSeconds,
                CaveDifficulty.Multiplier(MobConfig.CaveMaxTier)),
        ],
        [7] = [Foe.Of("cinder_knight", MobConfig.CinderKnightMeleeDamage, MobConfig.CinderKnightMeleeCooldownSeconds)],
        // The golem walks only the islands' outer, tier-two zones, where the galeraptor is at its strongest too
        [8] =
        [
            Foe.Of("cloudgolem", MobConfig.CloudgolemSlamDamage, MobConfig.CloudgolemSlamCooldownSeconds,
                SkyDifficulty.Multiplier(SkyZone.BigTier)),
            BigZoneRaptor(),
            // The Lost Garden's rooms: the two that stand alone, and the fragile ones as the group they come in
            Foe.Of(WokenStatue.EntityName, GardenMobConfig.StatueMeleeDamage, GardenMobConfig.StatueMeleeCooldownSeconds),
            Foe.Of(MossBoar.EntityName, GardenMobConfig.BoarGoreDamage, GardenMobConfig.BoarGoreCooldownSeconds),
            Group(Thornling.EntityName, 4, GardenMobConfig.ThornlingHitDamage, GardenMobConfig.ThornlingMeleeCooldownSeconds),
            Group(DriftSpore.EntityName, 4, GardenMobConfig.SporeShotDamage, GardenMobConfig.SporeShotCooldownSeconds),
            Group(SpitterBloom.EntityName, 2, GardenMobConfig.BloomSeedDamage, GardenMobConfig.BloomSpitCooldownSeconds,
                BloomExposure),
        ],
    };

    // The share of a blow a bloom takes, averaged over a spit's cycle: whole while open, little while shut
    private const float BloomExposure = 1f - GardenMobConfig.BloomShutSeconds / GardenMobConfig.BloomSpitCooldownSeconds
        * (1f - GardenMobConfig.BloomShutDamageShare);

    // A group of a fragile kind as one trade: all its pools (stretched by the share of a blow each takes), and a blow as
    // often as the group lands one, averaged over its members falling one by one
    private static Foe Group(string entity, int count, int hit, float cooldown, float exposure = 1f)
    {
        var pool = (int)MathF.Round(EntityRegistry.Require(entity).MaxHealth * count / exposure);
        return new Foe($"{entity} x{count}", pool, hit, cooldown * 2f / (count + 1));
    }

    // The galeraptor of a big zone as it is spawned there: its pool, and its rake every swoop it lands (the rest after
    // a hit, the tell at a calm raptor's pace, the folded hold and the rush from the ring it circles at)
    private static Foe BigZoneRaptor()
    {
        var big = SkyZoneFinder.Center(zone => zone.Tier == SkyZone.BigTier);
        var type = EntityRegistry.Require(Galeraptor.EntityName);
        var raptor = new Galeraptor(type, new System.Numerics.Vector3(big.X, WorldGenerationConfig.SkyIslandBottomY + 30f, big.Y));
        var tell = raptor.Animation.Find(Galeraptor.DiveClip)!.Events.First(e => e.Name == Galeraptor.LockEvent).Time
                   * GaleraptorConfig.CalmTellStretch;
        var rush = GaleraptorConfig.StandoffBlocks / GaleraptorConfig.SwoopSpeed;
        return new Foe(Galeraptor.EntityName, raptor.MaxHealth, raptor.RakeDamage,
            GaleraptorConfig.RestAfterHitSeconds + tell + GaleraptorConfig.SwoopLockSeconds + rush);
    }

    private static string Read(Kit kit, Foe foe) =>
        $"{foe.Name} vs {kit.Name}: {CombatModel.HitsToDie(kit, foe)} hits to die, {CombatModel.BlowsToKill(kit, foe)} blows "
        + $"to kill, edge {CombatModel.Edge(kit, foe):0.00}";

    [Fact]
    public void AZonesKitSurvivesAboutTenBlowsAndKillsInAHandful()
    {
        var kits = Kits();
        foreach (var (zone, foes) in Foes())
        foreach (var foe in foes)
        {
            var kit = kits[zone];
            Assert.True(CombatModel.HitsToDie(kit, foe) is >= 7 and <= 14, Read(kit, foe));
            Assert.True(CombatModel.BlowsToKill(kit, foe) is >= 3 and <= 8, Read(kit, foe));
            Assert.True(CombatModel.Edge(kit, foe) > 1f, Read(kit, foe));
        }
    }

    [Fact]
    public void OneKitBelowLosesMuchOfTheEdgeAndTwoBelowFallsInAFewBlows()
    {
        var kits = Kits();
        foreach (var (zone, foes) in Foes())
        foreach (var foe in foes)
        {
            var made = kits[zone];
            var edge = CombatModel.Edge(made, foe);
            if (zone >= 1)
            {
                var below = kits[zone - 1];
                Assert.True(CombatModel.HitsToDie(below, foe) < CombatModel.HitsToDie(made, foe), Read(below, foe));
                Assert.True(edge / CombatModel.Edge(below, foe) >= 1.5f, $"{Read(made, foe)} / {Read(below, foe)}");
            }
            if (zone < 2) continue;
            var twoBelow = kits[zone - 2];
            Assert.True(CombatModel.HitsToDie(twoBelow, foe) <= 5, Read(twoBelow, foe));
            Assert.True(edge / CombatModel.Edge(twoBelow, foe) >= 2f, $"{Read(made, foe)} / {Read(twoBelow, foe)}");
        }
    }

    [Fact]
    public void EachZoneIsHarderThanTheOneBeforeIt()
    {
        var kits = Kits();
        var zones = Foes().OrderBy(z => z.Key).ToList();
        for (var i = 1; i < zones.Count; i++)
        {
            var (lowerZone, lower) = (zones[i - 1].Key, zones[i - 1].Value);
            var (upperZone, upper) = (zones[i].Key, zones[i].Value);
            // Against the lower zone's kit and the upper's own, every upper mob gives less edge than every lower one
            foreach (var kit in new[] { kits[lowerZone], kits[upperZone] })
            foreach (var hard in upper)
            foreach (var easy in lower)
                Assert.True(CombatModel.Edge(kit, hard) < CombatModel.Edge(kit, easy), $"{Read(kit, hard)} / {Read(kit, easy)}");
        }
    }

    [Fact]
    public void TheTowerFallsToFullLeatherAndAnyPrimitiveDagger()
    {
        var leather = Set("leather");
        var warrior = Foe.Of("skeleton_warrior", MobConfig.SkeletonMeleeDamage, MobConfig.SkeletonMeleeCooldownSeconds);
        var archer = Foe.Of("skeleton", MobConfig.SkeletonArcherPunchDamage, MobConfig.SkeletonArcherPunchCooldownSeconds);
        foreach (var dagger in new[] { "flint_knife", "obsidian_dagger", "sharp_crab_claw" })
        {
            var kit = Kit.Of(dagger, dagger, leather);
            foreach (var foe in new[] { warrior, archer })
            {
                Assert.True(CombatModel.Edge(kit, foe) > 1f, Read(kit, foe));
                Assert.True(CombatModel.BlowsToKill(kit, foe) <= 9, Read(kit, foe));
            }
        }
    }

    // What a kit's armor and weapon came from, so the trinket search can wear more on it
    private static readonly (string Weapon, string[] Wear)[] KitParts =
    [
        ("flint_knife", []),
        ("obsidian_dagger", ["leather_cap", "leather_tunic"]),
        ("obsidian_dagger", Set("leather")),
        ("bronze_sword", Set("bronze")),
        ("silver_sword", Set("silver")),
        ("iron_sword", ContentRegistry.ItemIds.ContainsKey("centipede_cap") ? Set("centipede") : Set("iron")),
        ("steel_sword", Set("steel")),
        ("bleeding_edge", ContentRegistry.ItemIds.ContainsKey("rimesteel_cap") ? Set("rimesteel") : Set("steel")),
        ("magmasteel_sword", Set("magmasteel")),
    ];

    // Every accessory that changes the trade (armor, health, regeneration, damage, swing pace) plus one that does not,
    // each with the best rolls a legendary accessory can carry on those stats (its first roll at the top of health, the
    // next two at the top of a secondary roll of damage and swing pace)
    private static List<GearItem> TradeTrinkets()
    {
        GearStat[] trade = [GearStat.Armor, GearStat.MaxHealth, GearStat.HealthRegen, GearStat.AttackDamage, GearStat.AttackSpeed];
        var accessories = ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot == GearSlot.Accessory).ToList();
        var trading = accessories.Where(g => g.Info.Modifiers.Any(m => trade.Contains(m.Stat) && m.Value > 0f)).ToList();
        trading.Add(accessories.First(g => !trading.Contains(g)));
        return trading;
    }

    private static ItemStack BestRolled(GearItem trinket, int instance)
    {
        var stack = new ItemStack(instance, trinket);
        GearStat[] best = [GearStat.MaxHealth, GearStat.AttackDamage, GearStat.AttackSpeed];
        stack.Set(new ModifiersComponent(Rarity.Legendary, best.Select((stat, i) => new GearModifier(stat,
            GearRoller.MaxModifierValue(stat, GearSlot.Accessory) * (i == 0 ? 1f : GearConfig.SecondaryRollShare))).ToArray()));
        return stack;
    }

    // Every kit of zone's armor and weapon with four of the trade trinkets worn (repeats allowed: two plain rings)
    private static IEnumerable<Kit> WithTrinkets(int zone)
    {
        var (weapon, wear) = KitParts[zone];
        var trinkets = TradeTrinkets();
        var n = trinkets.Count;
        for (var a = 0; a < n; a++)
        for (var b = a; b < n; b++)
        for (var c = b; c < n; c++)
        for (var d = c; d < n; d++)
        {
            var worn = wear.Select((piece, i) => new ItemStack(i + 1, ContentRegistry.RequireItem(piece))).ToList();
            var next = worn.Count + 1;
            foreach (var t in new[] { a, b, c, d })
                worn.Add(BestRolled(trinkets[t], next++));
            yield return Kit.Of($"zone {zone} kit + {trinkets[a].Name}, {trinkets[b].Name}, {trinkets[c].Name}, {trinkets[d].Name}",
                weapon, worn);
        }
    }

    [Fact]
    public void TheBestFourTrinketsLiftAKitLessThanAWholeZone()
    {
        var kits = Kits();
        var failures = new List<string>();
        foreach (var (zone, foes) in Foes())
        {
            if (zone < 1) continue;
            var below = WithTrinkets(zone - 1).ToList();
            foreach (var foe in foes)
            {
                var best = below.MaxBy(kit => CombatModel.Edge(kit, foe))!;
                if (CombatModel.Edge(best, foe) >= CombatModel.Edge(kits[zone], foe))
                    failures.Add($"{Read(best, foe)} / {Read(kits[zone], foe)}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [Fact]
    public void NoWornRegenerationLetsAPlayerStandInAZonesCommonMob()
    {
        foreach (var (zone, foes) in Foes())
        foreach (var kit in WithTrinkets(zone))
        foreach (var foe in foes)
        {
            // The mob still wins a trade it is left to, and the regeneration claws back a small share of what it deals
            Assert.True(CombatModel.HitsToDie(kit, foe) < int.MaxValue, Read(kit, foe));
            Assert.True(kit.HealthRegen <= 0.25f * CombatModel.DamagePerSecond(kit, foe),
                $"{kit.Name}: {kit.HealthRegen:0.00}/s against {foe.Name}'s {CombatModel.DamagePerSecond(kit, foe):0.00}/s");
        }
    }

    [Fact]
    public void EveryBlowOfTheGardenBossesHurtsThroughTheirZonesKitAndOnlyTheWhipTakesHalfItsPool()
    {
        var kit = Kits()[8];
        float Share(GardenMarkKind kind) =>
            ArmorRules.Reduce(GardenBlows.Of(kind).Damage, kit.Armor, DamageSource.Mob) / kit.Health;
        foreach (var kind in Enum.GetValues<GardenMarkKind>())
        {
            // Standing thorns prick again and again, so one prick may be less
            var least = kind == GardenMarkKind.ThornPatch ? 0.05f : 0.1f;
            // The Old Bloom's whip is quick and small and meant to be feared: one may take more than half, never two thirds
            var most = kind == GardenMarkKind.RootWhip ? 2f / 3f : 0.5f;
            Assert.True(Share(kind) >= least, $"{kind} takes {Share(kind):P0} of {kit.Name}'s pool");
            Assert.True(Share(kind) < most, $"{kind} takes {Share(kind):P0} of {kit.Name}'s pool");
        }
    }

    [Fact]
    public void TheForestEntComesBeforeTheSkeletonKing()
    {
        // Fought with the tower's own kit: a shorter fight than the roof's, and no blow as hard as the king's slam
        var kit = Kits()[2];
        Assert.True(EntityRegistry.Require("forest_ent").MaxHealth < EntityRegistry.Require("skeleton_king").MaxHealth);
        foreach (var kind in EntBlows.Kinds)
        {
            var damage = EntBlows.Of(kind).Damage;
            var share = ArmorRules.Reduce(damage, kit.Armor, DamageSource.Mob) / kit.Health;
            Assert.True(share is >= 0.1f and < 0.5f, $"{kind} takes {share:P0} of {kit.Name}'s pool");
            Assert.True(damage < MobConfig.SkeletonKingSlamDamage, $"{kind} hits as hard as the king");
        }
    }

    [Fact]
    public void TheForestEntIsAFairFightInCopperGearAndItsDropIsOfThatTier()
    {
        // Copper has no armor of its own: its tier wears the leather under it
        var copper = Kit.Of("copper: leather, copper sword", "copper_sword", Set("leather"));
        var ent = EntityRegistry.Require("forest_ent");
        foreach (var kind in EntBlows.Kinds)
        {
            var hits = CombatModel.HitsToDie(copper, Foe.Of("forest_ent", EntBlows.Of(kind).Damage, 1f));
            Assert.True(hits >= 3, $"{kind} kills {copper.Name} in {hits}");
        }
        float Seconds(string weapon)
        {
            var item = ContentRegistry.RequireItem(weapon);
            return ent.MaxHealth / (item.Attack == AttackPattern.Punch
                ? Combat.VersusTool(Combat.PunchDamage(item), ent.ToolFactor(item)) / Mining.PunchGapSeconds(item, 1f)
                : WeaponPace.DamagePerSecond(item) * ent.ToolFactor(item));
        }
        // Hitting without a pause; the axe is the answer to a tree, yet still no matter of a few blows
        Assert.True(Seconds("copper_sword") is >= 25f and <= 100f, $"copper sword: {Seconds("copper_sword"):0} s");
        Assert.True(Seconds("copper_axe") >= 15f, $"copper axe: {Seconds("copper_axe"):0} s");
        Assert.True(Seconds("copper_axe") < Seconds("copper_sword"), $"copper axe: {Seconds("copper_axe"):0} s");

        var drop = WeaponPace.DamagePerSecond(ContentRegistry.RequireItem("heartwood_cudgel"));
        Assert.True(drop < WeaponPace.DamagePerSecond(ContentRegistry.RequireItem("bronze_sword")));
        Assert.InRange(drop / WeaponPace.DamagePerSecond(ContentRegistry.RequireItem("copper_sword")), 0.75f, 1.1f);
    }

    [Fact]
    public void BossesTakeAMinuteOrTwoOfHittingWithTheirZonesKit()
    {
        var kits = Kits();
        var bosses = new (string Entity, int Zone)[] { ("forest_ent", 2), ("skeleton_king", 2), ("sandworm", 4), ("magma_elemental", 7), ("old_bloom", 8), ("antlered_one", 8) };
        foreach (var (entity, zone) in bosses)
        {
            var seconds = EntityRegistry.Require(entity).MaxHealth / kits[zone].DamagePerSecond;
            Assert.True(seconds is >= 50f and <= 130f, $"{entity}: {seconds:0} s with {kits[zone].Name}");
            // A kit above the zone finishes it clearly faster; the last zone has none above it
            if (zone + 1 >= kits.Length) continue;
            var above = EntityRegistry.Require(entity).MaxHealth / kits[zone + 1].DamagePerSecond;
            Assert.True(above < seconds * 0.9f, $"{entity}: {above:0} s with {kits[zone + 1].Name}");
        }
    }
}
