namespace VoxelEngine.Player.Look;

/// <summary>What of a character has a choice of styles (<see cref="LookStyle"/>), in the order the customization page lists
/// them. The lowercase name is the slot's folder under <c>assets/data/look/</c> and its key in a saved look.</summary>
public enum LookSlot
{
    Hair,
    Beard,
    Eyes,
    Nose,
    Mouth,
    Ears,
    Eyewear,
    Shirt,
    Waist,
    Pants,
    Socks,
    Shoes,
}
