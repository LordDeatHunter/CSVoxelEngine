using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>Whether what a character wears hides one of its scars, told from the paints as <see cref="LookSkin"/> lays them. The
/// underwear, which is always worn, does not count. GL-free.</summary>
public static class ScarCover
{
    // The order the paints are laid in
    private static readonly LookSlot[] Over = [LookSlot.Socks, LookSlot.Pants, LookSlot.Shoes, LookSlot.Shirt, LookSlot.Waist, LookSlot.Beard];

    // A scar with less than one in this many of its texels in sight is hidden
    private const int SeenShare = 4;

    /// <summary>The slot whose piece hides <paramref name="scar"/> on <paramref name="look"/>, or null while enough of it
    /// shows.</summary>
    public static LookSlot? Of(PlayerLook look, Scar scar)
    {
        if (scar.Region == ScarRegion.Legs && LookStyles.Of(look, LookSlot.Pants).CoversLegs) return LookSlot.Pants;
        var hidden = new int[PlayerLook.Slots.Length];
        var all = 0;
        var seen = 0;
        for (var i = 0; i < scar.Paint.Pixels.Length; i += 4)
        {
            if (scar.Paint.Pixels[i + 3] == 0) continue;
            all++;
            if (TopAt(look, i) is { } slot) hidden[(int)slot]++;
            else seen++;
        }
        if (seen * SeenShare >= all) return null;
        var most = 0;
        for (var slot = 1; slot < hidden.Length; slot++)
            if (hidden[slot] > hidden[most]) most = slot;
        return (LookSlot)most;
    }

    // What lies on top at a texel (its first byte); where a paint is bare only a sock is left
    private static LookSlot? TopAt(PlayerLook look, int texel)
    {
        LookSlot? top = null;
        LookSlot? sock = null;
        foreach (var slot in Over)
        {
            var style = LookStyles.Of(look, slot);
            if (style.Paint is not { } paint || style == LookStyles.Underwear(look, slot) || paint.Pixels[texel + 3] <= byte.MaxValue / 2) continue;
            var bare = paint.Pixels[texel] == 0 && paint.Pixels[texel + 1] != 0 && paint.Pixels[texel + 2] == 0;
            top = bare ? sock : slot;
            if (slot == LookSlot.Socks) sock = top;
        }
        return top;
    }
}
