using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// Gloves make a bare fist worth using (docs/agents/player-systems.md, "Gear"): every pair adds to a punch with an empty
/// main hand and nothing held gets it; a special material's effect lands with a bare blow and never with a weapon, and a
/// mob's own immunity still holds; silver hurts the undead more; on blocks the gloves' share counts for everything that
/// mines like a hand, a wrong tool included, never lets the hand beat a right tool, and is felt on some block.
/// </summary>
public sealed class FistGlovesTests
{
    public FistGlovesTests() => TestContent.EnsureLoaded();

    // Server mode draws no sparks or damage numbers, so neither the world nor the debris is ever read
    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private static IEnumerable<GearItem> Gloves =>
        ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot == GearSlot.Gloves);

    private static FistProfile FistsOf(string name) =>
        Assert.IsType<GearItem>(ContentRegistry.RequireItem(name)).Info.Fists!;

    // The same profile with every effect certain, so a single strike shows whether it fires
    private static FistProfile Certain(FistProfile fists) =>
        fists with { OnHit = [.. fists.OnHit.Select(p => p with { Chance = 1f })] };

    private static IEnumerable<BlockType> Breakable =>
        BlockType.Types.Values.Where(b => b is { Fluid: false, Unbreakable: false });

    private static double Seconds(ushort block, Item? held, float handBonus) => BreakProgress.RequiredSeconds(
        Mining.HardnessOf(block, Mining.FullCubeState), Mining.BlockDamage(held, block, handBonus),
        Mining.BlockHitGapSeconds(held, block, 1f));

    [Fact]
    public void EveryPairOfGlovesHitsHarderBareHandedAndNoOtherGearCarriesFists()
    {
        foreach (var gloves in Gloves)
        {
            var fists = gloves.Info.Fists;
            Assert.True(fists != null, $"{gloves.Name} adds nothing to a bare fist");
            // Whatever the damage stat makes of it, the bonus survives the rounding to whole points
            foreach (var factor in new[] { 1f, 1.12f, 1.5f })
                Assert.True(Combat.PunchDamage(null, factor, fists) > Combat.PunchDamage(null, factor), gloves.Name);
        }
        foreach (var gear in ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot != GearSlot.Gloves))
            Assert.Null(gear.Info.Fists);
    }

    [Fact]
    public void OnlyAnEmptyMainHandIsABareFist()
    {
        var inventory = Inventory.Empty();
        var gloves = Assert.IsType<GearItem>(ContentRegistry.RequireItem("magmasteel_gloves"));
        Assert.Null(inventory.Equipment.BareFists);
        Assert.True(inventory.Equipment.TryEquipAuto(SyntheticGear.Own(inventory, gloves)));
        Assert.Same(gloves.Info.Fists, inventory.Equipment.BareFists);

        // A held block, food or tool is no bare fist, though the gloves stay worn and keep their block share
        foreach (var name in new[] { "bread", "primitive_pickaxe" })
        {
            var held = ContentRegistry.RequireItem(name);
            Assert.True(inventory.Add(held.Id, 1, autoEquip: false));
            Assert.True(inventory.PickBlock(held.Id));
            Assert.Null(inventory.Equipment.BareFists);
            Assert.NotNull(inventory.Equipment.Fists);
            Assert.True(inventory.Equipment.HandBlockBonus > 0f);
        }
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        Assert.True(inventory.Add(dirt, 1, autoEquip: false));
        Assert.True(inventory.PickBlock(dirt));
        Assert.Null(inventory.Equipment.BareFists);
    }

    [Fact]
    public void ASpecialMaterialsEffectLandsOnABareBlowOnlyAndImmunityHolds()
    {
        foreach (var gloves in Gloves.Where(g => g.Info.Fists!.OnHit.Count > 0))
        {
            var fists = Certain(gloves.Info.Fists!);
            var bare = NewSkeleton();
            Assert.True(Strikes().StrikeMob(bare, 1, bare.Position - Vector3.UnitX, blow: MobBlow.Melee, fists: fists));
            // A punch with something in hand passes no fists, as the punch path does for a non-empty hand
            var armed = NewSkeleton();
            Assert.True(Strikes().StrikeMob(armed, 1, armed.Position - Vector3.UnitX, blow: MobBlow.Melee));
            foreach (var onHit in fists.OnHit)
            {
                var effect = StatusEffectRegistry.Require(onHit.Effect);
                Assert.True(bare.Effects.IsActive(effect), $"{gloves.Name}'s {onHit.Effect} never landed");
                Assert.False(armed.Effects.IsActive(effect), $"{gloves.Name}'s {onHit.Effect} landed without its fists");
            }
        }

        // A hell mob shrugs off the burning fists as it shrugs off any fire
        var burning = StatusEffectRegistry.Require("burning");
        var brute = NewBrute();
        Assert.Contains("burning", brute.Type.Immune);
        Strikes().StrikeMob(brute, 1, brute.Position - Vector3.UnitX, blow: MobBlow.Melee,
            fists: Certain(FistsOf("magmasteel_gloves")));
        Assert.False(brute.Effects.IsActive(burning));
    }

    [Fact]
    public void FistsWithAnUndeadShareHitTheUndeadHarderAndTheLivingAsHard()
    {
        var holy = Gloves.Select(g => g.Info.Fists!).First(f => f.UndeadDamage > 0);
        int LostTo(Mob mob, FistProfile? fists)
        {
            var before = mob.Health;
            Strikes().StrikeMob(mob, 2, mob.Position - Vector3.UnitX, blow: MobBlow.Melee, fists: fists);
            return before - mob.Health;
        }
        Assert.True(LostTo(NewSkeleton(), holy) > LostTo(NewSkeleton(), null));
        Assert.Equal(LostTo(NewBrute(), null), LostTo(NewBrute(), holy));
    }

    [Fact]
    public void AGlovedHandNeverBeatsARightToolAndAWrongToolMinesLikeTheGlovedHand()
    {
        var held = ItemRegistry.All.Where(i => i is not BlockItem).ToList();
        var strongest = Gloves.Max(g => g.Info.Fists!.BlockDamage);
        foreach (var block in Breakable)
        foreach (var item in held)
        {
            if (Mining.IsRightTool(item, block.Id))
                Assert.True(Seconds(block.Id, item, strongest) <= Seconds(block.Id, null, strongest),
                    $"a gloved hand beats {item.Name} on {block.Name}");
            else
                Assert.Equal(Mining.BlockDamage(null, block.Id, strongest), Mining.BlockDamage(item, block.Id, strongest));
        }
    }

    [Fact]
    public void EveryPairOfGlovesDigsSomeBlockFasterThanABareHand()
    {
        var handMined = Breakable.Where(b => Mining.CanMine(b.Id, null)).ToList();
        foreach (var gloves in Gloves)
        {
            var bonus = gloves.Info.Fists!.BlockDamage;
            Assert.Contains(handMined, b => Seconds(b.Id, null, bonus) < Seconds(b.Id, null, 0f));
            // Never slower anywhere
            Assert.All(handMined, b => Assert.True(Seconds(b.Id, null, bonus) <= Seconds(b.Id, null, 0f)));
        }
    }

    [Fact]
    public void FistsAreRefusedOffTheGlovesSlotAndWhenTheyAddNothing()
    {
        var fists = new ItemDefinition.FistsDefinition { Damage = 1 };
        Assert.NotNull(FistsParser.Parse(fists, GearSlot.Gloves, "items/a.json"));
        Assert.Throws<InvalidOperationException>(() => FistsParser.Parse(fists, GearSlot.Chest, "items/a.json"));
        Assert.Throws<InvalidOperationException>(() =>
            FistsParser.Parse(new ItemDefinition.FistsDefinition(), GearSlot.Gloves, "items/a.json"));
        Assert.Throws<InvalidOperationException>(() =>
            FistsParser.Parse(new ItemDefinition.FistsDefinition { Damage = -1 }, GearSlot.Gloves, "items/a.json"));
    }

    private static Skeleton NewSkeleton() =>
        new(EntityRegistry.Require(Skeleton.EntityName), new Vector3(8.5f, 2f, 8.5f), spawnIn: false);

    private static Hellbrute NewBrute() =>
        new(EntityRegistry.Require(Hellbrute.EntityName), new Vector3(8.5f, 2f, 8.5f), spawnIn: false);
}
