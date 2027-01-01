using System;

namespace VoxelEngine.Items;

/// <summary>The JSON names and display labels of the <see cref="GearAbility"/> flags (GL-free).</summary>
public static class GearAbilities
{
    /// <summary>Every single ability flag, in display order.</summary>
    public static readonly GearAbility[] All =
        [GearAbility.AirJump, GearAbility.NoFallDamage, GearAbility.ExtraAir, GearAbility.Magnet,
            GearAbility.BoneShrapnel, GearAbility.ClearWaterSight, GearAbility.WispFriend, GearAbility.LedgeClimb,
            GearAbility.SpringJump, GearAbility.NightVision];

    /// <summary>Parses a JSON ability name (snake_case, case-insensitive, trimmed); false with None when unknown.</summary>
    public static bool TryParse(string? text, out GearAbility ability)
    {
        ability = text?.Trim().ToLowerInvariant() switch
        {
            "air_jump" => GearAbility.AirJump,
            "no_fall_damage" => GearAbility.NoFallDamage,
            "extra_air" => GearAbility.ExtraAir,
            "magnet" => GearAbility.Magnet,
            "bone_shrapnel" => GearAbility.BoneShrapnel,
            "clear_water_sight" => GearAbility.ClearWaterSight,
            "wisp_friend" => GearAbility.WispFriend,
            "ledge_climb" => GearAbility.LedgeClimb,
            "spring_jump" => GearAbility.SpringJump,
            "night_vision" => GearAbility.NightVision,
            _ => GearAbility.None,
        };
        return ability != GearAbility.None;
    }

    /// <summary>The snake_case JSON name of one ability flag.</summary>
    public static string Name(GearAbility ability) => ability switch
    {
        GearAbility.AirJump => "air_jump",
        GearAbility.NoFallDamage => "no_fall_damage",
        GearAbility.ExtraAir => "extra_air",
        GearAbility.Magnet => "magnet",
        GearAbility.BoneShrapnel => "bone_shrapnel",
        GearAbility.ClearWaterSight => "clear_water_sight",
        GearAbility.WispFriend => "wisp_friend",
        GearAbility.LedgeClimb => "ledge_climb",
        GearAbility.SpringJump => "spring_jump",
        GearAbility.NightVision => "night_vision",
        _ => throw new ArgumentOutOfRangeException(nameof(ability), ability, "Not a single ability flag."),
    };

    /// <summary>The display text of one ability flag.</summary>
    public static string Label(GearAbility ability) => ability switch
    {
        GearAbility.AirJump => "Double jump",
        GearAbility.NoFallDamage => "No fall damage",
        GearAbility.ExtraAir => "Longer breath",
        GearAbility.Magnet => "Item magnet",
        GearAbility.BoneShrapnel => "Bone shrapnel",
        GearAbility.ClearWaterSight => "Clear sight under water",
        GearAbility.WispFriend => "Fire wisps leave you be",
        GearAbility.LedgeClimb => "Climb ledges",
        GearAbility.SpringJump => "Higher jumps, no stamina",
        GearAbility.NightVision => "See in the dark",
        _ => throw new ArgumentOutOfRangeException(nameof(ability), ability, "Not a single ability flag."),
    };
}
