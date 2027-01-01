namespace VoxelEngine.Config;

/// <summary>Tuning of the powered machines (<c>Simulation/Power/MachineManager</c>, plans/TODO.md P-21): the stamp mill, the
/// mechanical bellows and the sawmill.</summary>
public static class MachineConfig
{
    /// <summary>Most units of one input a stamp mill or a sawmill holds.</summary>
    public const int InputCap = 16;

    /// <summary>Most different ingredients a stamp mill holds at once for a mix (black powder's three): each sits in a
    /// stack of its own, up to <see cref="InputCap"/>.</summary>
    public const int MaxMixParts = 4;

    /// <summary>Seconds between two pulls of a stamp mill or a sawmill from the chests on its pulling sides.</summary>
    public const float PortSeconds = 0.5f;

    /// <summary>Seconds between two looks at a machine whose screen a player has open.</summary>
    public const float ReportSeconds = 0.2f;

    /// <summary>Seconds between two strokes of a mechanical bellows on a network turning at speed 1 (faster networks
    /// stroke sooner).</summary>
    public const float BellowsStrokeSeconds = 1.2f;

    /// <summary>The fall one stroke counts as (<c>BloomeryRules.LandingHeat</c>): about a jump onto a hand bellows.</summary>
    public const float BellowsStrokeFallBlocks = 1.5f;
}
