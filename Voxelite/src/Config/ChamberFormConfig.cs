namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the chamber landforms (<see cref="VoxelEngine.WorldGen.Chambers.Forms"/>): how many themes and forms a
/// room takes, the pillars' proportions and the room every form leaves free.
/// </summary>
public static class ChamberFormConfig
{
    /// <summary>A chamber this wide (radius) or more takes a second theme, this wide a third, this wide a fourth.</summary>
    public const float SecondThemeRadius = 12f;
    public const float ThirdThemeRadius = 20f;
    public const float FourthThemeRadius = 30f;

    /// <summary>A great hall or any chamber this wide always takes a pillar theme.</summary>
    public const float AlwaysPillarRadius = 16f;

    /// <summary>
    /// The share of the room's radius inside which a pillar may stand on a passage's line: one can walk round it there,
    /// so only the lanes' outer ends, at the mouths, stay clear.
    /// </summary>
    public const float PillarOpenLaneShare = 0.6f;

    /// <summary>Forms per theme: one per this much floor area (blocks squared) at a density of 1, and the most.</summary>
    public const float FormArea = 260f;
    public const int MaxFormsPerTheme = 12;

    /// <summary>A chamber this wide (radius) or more gets a form in every quarter of its floor the themes left bare.</summary>
    public const float BareQuarterRadius = 18f;

    /// <summary>A great room whose floor lies under this depth takes its forced pillar theme broken half the time.</summary>
    public const float BrokenHallBelowY = -300f;

    /// <summary>A chamber this wide (radius) or more keeps a patch of its floor clear of standing forms.</summary>
    public const float ClearPatchRadius = 14f;

    /// <summary>The weight a theme keeps when a neighboring chamber already leads with it (its own lead never repeats).</summary>
    public const float NeighborThemeWeight = 0.15f;

    /// <summary>Pillar waist radius (3 to 12 blocks through) as a share of the span floor to roof, and its limits.</summary>
    public const float PillarMinWaist = 1.5f;
    public const float PillarMaxWaist = 6f;
    public const float PillarMinWaistShare = 0.08f;
    public const float PillarMaxWaistShare = 0.19f;

    /// <summary>How much a pillar swells into the floor and the roof, as a share of its waist.</summary>
    public const float PillarMinFlare = 0.55f;
    public const float PillarMaxFlare = 1.15f;

    /// <summary>The most a leaning pillar's axis moves per block of height.</summary>
    public const float PillarMaxLean = 0.16f;

    /// <summary>The share of a pillar's local radius its outline noise moves it by.</summary>
    public const float PillarRoughness = 0.16f;

    /// <summary>The thinnest a spire, a shard or a tooth gets before its tip ends, radius in blocks (a cell or more).</summary>
    public const float MinTipRadius = 0.6f;

    /// <summary>The narrowest a bridge deck is, blocks each side of its middle, so it stays a walk.</summary>
    public const float BridgeMinHalfWidth = 1.5f;

    /// <summary>The least headroom a hanging form leaves over the floor under it.</summary>
    public const float MinHeadroom = 4f;
}
