namespace VoxelEngine.Audio;

/// <summary>
/// The sound groups a block makes when it is set down and when it breaks, derived from the group it makes when hit:
/// every hit group belongs to one material, and each material has a <c>place_</c> and a <c>break_</c> group. A block
/// overrides either with its <c>placeSfx</c>/<c>breakSfx</c> JSON; this is the default for all the others, so a new
/// block only has to name its <c>sfx</c>. GL-free and device-free.
/// </summary>
public static class BlockSounds
{
    /// <summary>The material of the blocks that play <paramref name="hitGroup"/> when hit; soft (earth, sand, snow)
    /// for any group that names no harder one.</summary>
    public static string MaterialOf(string hitGroup) => hitGroup switch
    {
        SfxLibrary.StoneGroup => "stone",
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
}
