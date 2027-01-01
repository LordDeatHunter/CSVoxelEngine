namespace VoxelEngine.Player.Look;

/// <summary>Which <see cref="LookColor"/> colors what: every slot's art has a main color (its gray texels) and may have an accent
/// (its pure blue ones), see <see cref="LookTint"/>.</summary>
public static class LookColors
{
    /// <summary>The main color of a slot's art. The features of the face are skin.</summary>
    public static LookColor MainOf(LookSlot slot) => slot switch
    {
        LookSlot.Hair => LookColor.Hair,
        LookSlot.Beard => LookColor.Beard,
        LookSlot.Eyewear => LookColor.Eyewear,
        LookSlot.Shirt => LookColor.Shirt,
        LookSlot.Waist => LookColor.Waist,
        LookSlot.Pants => LookColor.Pants,
        LookSlot.Socks => LookColor.Socks,
        LookSlot.Shoes => LookColor.Shoes,
        _ => LookColor.Skin,
    };

    /// <summary>The second color of a slot's art (the iris, the lips, a trim), or null for a slot that never has one.</summary>
    public static LookColor? AccentOf(LookSlot slot) => slot switch
    {
        LookSlot.Hair => LookColor.HairAccent,
        LookSlot.Eyes => LookColor.Eyes,
        LookSlot.Mouth => LookColor.Mouth,
        LookSlot.Eyewear => LookColor.EyewearAccent,
        LookSlot.Shirt => LookColor.ShirtAccent,
        LookSlot.Waist => LookColor.WaistAccent,
        LookSlot.Pants => LookColor.PantsAccent,
        LookSlot.Socks => LookColor.SocksAccent,
        LookSlot.Shoes => LookColor.ShoesAccent,
        _ => null,
    };

    /// <summary>Whether a slot's color belongs to the piece worn, so that another piece comes in its own
    /// (<see cref="LookStyle.Color"/>). The color of hair, a beard or the skin is the character's and stays.</summary>
    public static bool ArePieces(LookSlot slot) => slot >= LookSlot.Eyewear;
}
