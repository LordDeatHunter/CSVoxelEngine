using System.Collections.Generic;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>The colors the player gave each piece of clothing during a visit to the character page, so that a piece taken off comes
/// back in them; one never colored comes in its own. GL-free.</summary>
public sealed class PieceColors
{
    private readonly Dictionary<(LookSlot Slot, string Style), (Rgba? Main, Rgba? Accent)> _given = [];

    public void Clear() => _given.Clear();

    /// <summary>Notes the colors of every piece <paramref name="look"/> wears.</summary>
    public void Remember(PlayerLook look)
    {
        foreach (var slot in PlayerLook.Slots)
            if (LookColors.ArePieces(slot))
                _given[(slot, look.Style(slot))] = (look.Picked(LookColors.MainOf(slot)), look.Picked(LookColors.AccentOf(slot)!.Value));
    }

    /// <summary><paramref name="look"/> with the piece <paramref name="style"/> on, in the colors noted for it.</summary>
    public PlayerLook PutOn(PlayerLook look, LookSlot slot, string style)
    {
        if (style == look.Style(slot)) return look;
        var (main, accent) = _given.GetValueOrDefault((slot, style));
        return look.With(slot, style).With(LookColors.MainOf(slot), main).With(LookColors.AccentOf(slot)!.Value, accent);
    }
}
