namespace VoxelEngine.Config;

/// <summary>Gear and equipment tuning: how many pieces a player carries and wears, and how armor reduces damage.</summary>
public static class GearConfig
{
    /// <summary>Gear instances a player can carry (their own pool, apart from the tools).</summary>
    public const int GearCapacity = 64;

    /// <summary>Armor slots: head, chest, legs, feet, gloves, in that order.</summary>
    public const int ArmorSlotCount = 5;

    /// <summary>Accessory slots; rings, charms, amulets and belts all share them.</summary>
    public const int AccessorySlotCount = 4;

    /// <summary>The grappling hook's slot, after the accessory slots (so older saves keep their slot order).</summary>
    public const int GrappleSlotIndex = ArmorSlotCount + AccessorySlotCount;

    /// <summary>The slot of gliders and parachutes, after the grappling hook's for the same reason.</summary>
    public const int GliderSlotIndex = GrappleSlotIndex + 1;

    /// <summary>Every equipment slot: the armor slots, the accessory slots, the grappling hook's, then the glider's.</summary>
    public const int EquipmentSlotCount = GliderSlotIndex + 1;

    /// <summary>How much higher than a plain jump one in spring boots rises (<c>spring_jump</c>), in blocks.</summary>
    public const float SpringJumpExtraBlocks = 1f;

    /// <summary>The most extra max health gear may grant, so a status packet can bound it.</summary>
    public const int MaxHealthBonusCap = 300;

    /// <summary>The most extra max mana gear may grant.</summary>
    public const int MaxManaBonusCap = 300;

    /// <summary>The most health a second worn gear may heal (<c>healthRegen</c>), in and out of a fight: well under
    /// what a zone's common mob deals, so it never lets a player stand in one (ZoneLadderTests).</summary>
    public const float HealthRegenCap = 1f;

    /// <summary>The fractional bonuses (speed, regen, mining, attack) are clamped to this much more than normal,
    /// and the speed penalties to this much less.</summary>
    public const float FactorBonusCap = 1f;

    /// <summary>Armor points cap: a worn set can never reduce a blow by more than this (a full magmasteel set with
    /// rolled pieces and rings sits under it).</summary>
    public const int ArmorCap = 80;

    /// <summary>How many modifiers loot gear rolls at each rarity, common to legendary.</summary>
    public static readonly int[] ModifiersPerRarity = [0, 1, 2, 3, 4];

    /// <summary>Loot weight of each rarity, common to legendary: the rarer, the less likely.</summary>
    public static readonly int[] LootWeightPerRarity = [60, 25, 10, 4, 1];

    // --- Rolled modifiers (GearRoller, GearStatsCalculator): an accessory rolls this share of what an armor piece
    // rolls; every modifier after a piece's first rolls SecondaryRollShare of its range; the percent damage and attack
    // speed are picked DamageRollWeight times as often as any other stat (rarest) from the smallest ranges. Worn
    // together, the rolls of one stat stack with falloff: the biggest counts whole, the next RollStackFalloff of
    // itself, the next that squared, and their sum never passes the stat's RolledCap. ---
    public const float AccessoryRollShare = 0.6f;
    public const float SecondaryRollShare = 0.6f;
    public const int CommonStatRollWeight = 4;
    public const int DamageRollWeight = 1;
    public const float RollStackFalloff = 0.5f;
    public const int RolledArmorCap = 8;
    public const int RolledMaxHealthCap = 50;
    public const int RolledMaxManaCap = 75;
    public const float RolledAttackDamageCap = 0.12f;
    public const float RolledAttackSpeedCap = 0.12f;
    public const float RolledMoveSpeedCap = 0.15f;
    public const float RolledOtherFactorCap = 0.25f;

    // --- The trinket budget (GearStatsCalculator.TrinketBudget): what every worn accessory together adds to a stat that
    // decides a fight, its strongest fixed bonus (accessories never stack one) plus the accessories' stacked rolls. The
    // best four trinkets with the best rolls lift a kit less than a zone of armor does (ZoneLadderTests). ---
    public const int TrinketArmorBudget = 2;
    public const int TrinketMaxHealthBudget = 25;
    public const float TrinketHealthRegenBudget = 0.3f;
    public const float TrinketAttackDamageBudget = 0.04f;
    public const float TrinketAttackSpeedBudget = 0.05f;

    /// <summary>The most a wearer at death's door may gain by <see cref="Items.GearStat.WoundedDamage"/>, from everything worn: past
    /// the plain damage budget, since it is paid for in health and gone with the first bandage.</summary>
    public const float TrinketWoundedDamageBudget = 0.16f;

    /// <summary>How far from the wearer an on-damaged or low-health passive reaches, in blocks.</summary>
    public const float PassiveAuraRadiusBlocks = 5f;

    /// <summary>Seconds a low-health passive waits after it fired.</summary>
    public const float PassiveLowHealthCooldownSeconds = 8f;

    /// <summary>Minimum damage a blow keeps through armor when its source names no value of its own.</summary>
    public const int UniversalMinDamage = 1;

    /// <summary>How many times a full lung the extra_air ability holds (the gill charm).</summary>
    public const float ExtraAirFactor = 2f;

    /// <summary>How many times further the underwater fog reaches with the clear_water_sight ability (the goggles).</summary>
    public const float WaterSightFogFarFactor = 4f;

    /// <summary>The share of the deep-water darkness the clear_water_sight ability leaves (the goggles).</summary>
    public const float WaterSightDepthDimFactor = 0.3f;

    /// <summary>How many times <c>DropManager.PickupRange</c> the magnet ability attracts drops from (the lodestone charm).</summary>
    public const float MagnetRangeFactor = 3f;
}
