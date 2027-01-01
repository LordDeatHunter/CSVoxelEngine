using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Player.Look;

/// <summary>What of the socks' model (a cuff, folds) shows beside the rest of a look. The paint of a sock lies on the skin, so
/// pants and shoes cover it by themselves; what stands off the leg would go through them. GL-free.</summary>
internal static class SockFit
{
    /// <summary>The height (blocks, model space) from which socks are free: the top of the shoes, or none under pants that cover
    /// the legs.</summary>
    internal static float FreeFrom(PlayerLook look)
    {
        if (LookStyles.Of(look, LookSlot.Pants).CoversLegs) return float.PositiveInfinity;
        return LookStyles.Of(look, LookSlot.Shoes).Model is { } shoes ? shoes.Parts.Values.Max(part => part.Top) : 0f;
    }

    /// <summary>The parts of <paramref name="socks"/> with only the elements that begin at <paramref name="free"/> or
    /// higher; a part without any is left out.</summary>
    internal static Dictionary<string, PlayerRig.RigPart> Shown(PlayerRig socks, float free)
    {
        var shown = new Dictionary<string, PlayerRig.RigPart>();
        foreach (var (name, part) in socks.Parts)
            if (part.Above(free) is { } rest) shown[name] = rest;
        return shown;
    }
}
