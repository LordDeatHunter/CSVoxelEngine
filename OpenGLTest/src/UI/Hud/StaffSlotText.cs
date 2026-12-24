using System.Collections.Generic;
using System.Text;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// What a staff slot holds, in words: a spell circle by its name once the player has cast it (their own name for it
/// first), "an untried circle" before; an old rune spell by its parts' names; else "empty". The HUD's slot line and
/// the circle screen's slot row both say it this way.
/// </summary>
public static class StaffSlotText
{
    public const string Empty = "empty";
    public const string Untried = "an untried circle";

    public static string Of(ItemStack staff, int slot, ArcanaStudy study)
    {
        if (staff.Get<StaffCirclesComponent>().CircleAt(slot) is { } circle)
            return OfCircle(circle, study);
        return OfParts(staff.Get<StaffComponent>().PartsAt(slot));
    }

    /// <summary>A circle's name as <paramref name="study"/> knows it.</summary>
    public static string OfCircle(SpellCircle circle, ArcanaStudy study)
    {
        if (!CircleCompiler.TryCompile(circle, out var reading, out _)) return Empty;
        if (!study.KnowsSpell(reading.Key)) return Untried;
        return study.NameOf(reading.Key) is { Length: > 0 } own ? own : SpellText.Name(reading);
    }

    private static string OfParts(IReadOnlyList<string> parts)
    {
        if (parts.Count == 0) return Empty;
        var text = new StringBuilder();
        for (var i = 0; i < parts.Count; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(SpellPartRegistry.TryGetByKey(parts[i])?.DisplayName ?? parts[i]);
        }
        return text.ToString();
    }
}
