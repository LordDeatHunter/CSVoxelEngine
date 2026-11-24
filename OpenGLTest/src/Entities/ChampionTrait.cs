namespace VoxelEngine.Entities;

/// <summary>The extra a champion mob may roll on top of its bigger body, health and damage (<see cref="RegionDanger"/>,
/// plans/COMBAT.md CB-6); <see cref="None"/> for an ordinary mob or a champion that rolled none.</summary>
public enum ChampionTrait : byte
{
    None = 0,

    /// <summary>Takes only <see cref="MobConfig.ChampionArmoredShare"/> of a blow.</summary>
    Armored = 1,

    /// <summary>Moves <see cref="MobConfig.ChampionSwiftFactor"/> times as fast.</summary>
    Swift = 2,

    /// <summary>Its hits envenom.</summary>
    Venomous = 3,

    /// <summary>Burning and lava do not hurt it.</summary>
    Fireproof = 4,

    /// <summary>Its hits set the target burning.</summary>
    Searing = 5,

    /// <summary>Its hits slow the target.</summary>
    Chilling = 6,
}
