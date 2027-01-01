namespace VoxelEngine.Audio;

/// <summary>
/// The sound groups a block makes when it is set down, when it breaks, when a body lands on it and when it is put
/// into a station, derived from the group it makes when hit: every hit group belongs to one material, and each
/// material has a <c>place_</c> and a <c>break_</c> group and shares a <c>land_</c> and an <c>insert_</c> group with
/// the materials that sound like it there. A block overrides each with its <c>placeSfx</c>/<c>breakSfx</c>/
/// <c>landSfx</c>/<c>stepSfx</c>/<c>insertSfx</c> JSON; this is the default for all the others, so a new block only has to name its
/// <c>sfx</c>. GL-free and device-free.
/// </summary>
public static class BlockSounds
{
    /// <summary>The material of the blocks that play <paramref name="hitGroup"/> when hit; soft (earth, sand, snow)
    /// for any group that names no harder one.</summary>
    public static string MaterialOf(string hitGroup) => hitGroup switch
    {
        SfxLibrary.StoneGroup or "hit_pottery" => "stone",
        SfxLibrary.WoodGroup => "wood",
        SfxLibrary.MetalGroup or SfxLibrary.AnvilGroup => "metal",
        SfxLibrary.GlassGroup => "glass",
        SfxLibrary.PlantGroup => "plant",
        _ => "soft",
    };

    /// <summary>The group a block with <paramref name="hitGroup"/> plays when it is placed, or lands.</summary>
    public static string PlaceGroupFor(string hitGroup) => "place_" + MaterialOf(hitGroup);

    /// <summary>The group a block with <paramref name="hitGroup"/> plays when it breaks.</summary>
    public static string BreakGroupFor(string hitGroup) => "break_" + MaterialOf(hitGroup);

    /// <summary>Group of a body landing on stone, brick or glass.</summary>
    public const string LandStoneGroup = "land_stone";

    /// <summary>Group of a body landing on wood: a hollow knock.</summary>
    public const string LandWoodGroup = "land_wood";

    /// <summary>Group of a body landing on metal: a dull clank.</summary>
    public const string LandMetalGroup = "land_metal";

    /// <summary>Group of a body landing on earth, sand, snow or plants: a soft thud.</summary>
    public const string LandSoftGroup = "land_soft";

    /// <summary>The group a body landing from a height on a block with <paramref name="hitGroup"/> plays.</summary>
    public static string LandGroupFor(string hitGroup) => MaterialOf(hitGroup) switch
    {
        "stone" or "glass" => LandStoneGroup,
        "wood" => LandWoodGroup,
        "metal" => LandMetalGroup,
        _ => LandSoftGroup,
    };

    /// <summary>The group of a footstep on a block with <paramref name="hitGroup"/>: its material's, metal ringing no more
    /// under a sole than stone, and each soft ground its own. Null for a group no ground makes.</summary>
    public static string? StepGroupFor(string hitGroup) => MaterialOf(hitGroup) switch
    {
        "stone" or "metal" => "step_stone",
        "wood" => "step_wood",
        "glass" => "step_glass",
        "plant" => "step_leaves",
        _ => hitGroup switch
        {
            "hit_grass" => "step_grass",
            "hit_gravel" => "step_gravel",
            "hit_sand" => "step_sand",
            "hit_snow" => "step_snow",
            _ => null,
        },
    };

    /// <summary>Group of fuel going into a station: wood, charcoal, anything that burns.</summary>
    public const string InsertWoodGroup = "insert_wood";

    /// <summary>Group of something hard going into a station: ore, stone, metal.</summary>
    public const string InsertStoneGroup = "insert_stone";

    /// <summary>Group of something soft going into a station: a hide, a plant, clay.</summary>
    public const string InsertSoftGroup = "insert_soft";

    /// <summary>The group a block with <paramref name="hitGroup"/> plays when it is put into a station (a log into a
    /// hearth, stone into a quern).</summary>
    public static string InsertGroupFor(string hitGroup) => MaterialOf(hitGroup) switch
    {
        "wood" => InsertWoodGroup,
        "stone" or "metal" or "glass" => InsertStoneGroup,
        _ => InsertSoftGroup,
    };

    /// <summary>The group an item that is no block plays when it is put into a station and names no
    /// <c>insertSfx</c>: a fuel (<paramref name="fuelSeconds"/> above 0: charcoal, bark) knocks like wood, anything
    /// else (ore, an ingot, a bloom) like stone.</summary>
    public static string InsertGroupForItem(float fuelSeconds) => fuelSeconds > 0f ? InsertWoodGroup : InsertStoneGroup;
}
