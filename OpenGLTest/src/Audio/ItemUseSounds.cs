using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Audio;

/// <summary>
/// The sound an item's right-click use makes when it names none (<c>use.sfx</c>): one group per
/// <see cref="ItemUseAction"/>, so a new food or bucket sounds right without a line of JSON. The actions that set a
/// block down (a pebble pile, an ingot, a seed) are silent here: the placed block's own place sound plays.
/// GL-free and device-free.
/// </summary>
public static class ItemUseSounds
{
    /// <summary>Group played when food or a bandage heals.</summary>
    public const string EatGroup = "eat";

    /// <summary>Group played when a potion is drunk.</summary>
    public const string DrinkGroup = "drink";

    /// <summary>Group played when a bucket scoops a fluid up.</summary>
    public const string BucketFillGroup = "bucket_fill";

    /// <summary>Group played when a bucket pours its fluid out.</summary>
    public const string BucketPourGroup = "bucket_pour";

    /// <summary>Group played when a hoe tills a cell.</summary>
    public const string TillGroup = "till";

    /// <summary>Group played by each strike of a fire starter, lit or not.</summary>
    public const string StrikeGroup = "strike";

    /// <summary>Group played when a sapling or a growth item goes into the ground: the plants' place group.</summary>
    public const string PlantGroup = "place_plant";

    /// <summary>The group <paramref name="action"/> plays when its item names no <c>use.sfx</c>, null for silence.</summary>
    public static string? DefaultFor(ItemUseAction action) => action switch
    {
        ItemUseAction.Heal => EatGroup,
        ItemUseAction.RestoreMana or ItemUseAction.Drink => DrinkGroup,
        ItemUseAction.PickupFluid => BucketFillGroup,
        ItemUseAction.PlaceFluid => BucketPourGroup,
        ItemUseAction.Till => TillGroup,
        ItemUseAction.IgniteCampfire => StrikeGroup,
        ItemUseAction.PlantTree or ItemUseAction.Grow => PlantGroup,
        _ => null,
    };
}
