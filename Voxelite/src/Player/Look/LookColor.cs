namespace VoxelEngine.Player.Look;

/// <summary>What of a character has a color. Which slot's art it colors is <see cref="LookColors"/>.</summary>
public enum LookColor
{
    Skin,
    /// <summary>The iris of both eyes, or of the wearer's right one once the left has its own.</summary>
    Eyes,
    /// <summary>The iris of the wearer's left eye; not picked, it is in the color of the other.</summary>
    LeftEye,
    Hair,
    HairAccent,
    Beard,
    Mouth,
    Eyewear,
    EyewearAccent,
    Shirt,
    ShirtAccent,
    Waist,
    WaistAccent,
    Pants,
    PantsAccent,
    Socks,
    SocksAccent,
    Shoes,
    ShoesAccent,
}
