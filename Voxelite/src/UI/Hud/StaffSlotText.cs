using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// What a staff slot holds, in words: a spell circle by its name once the player has cast it (their own name for it
/// first), "an untried circle" before; else "empty". The HUD's slot line and
/// the circle screen's slot row both say it this way.
/// </summary>
public static class StaffSlotText
{
    public const string Empty = "empty";
    public const string Untried = "an untried circle";

    public static string Of(ItemStack staff, int slot, ArcanaStudy study) =>
        staff.Get<StaffCirclesComponent>().CircleAt(slot) is { } circle ? OfCircle(circle, study) : Empty;

    /// <summary>A circle's name as <paramref name="study"/> knows it.</summary>
    public static string OfCircle(SpellCircle circle, ArcanaStudy study)
    {
        if (!CircleCompiler.TryCompile(circle, out var reading, out _)) return Empty;
        if (!study.KnowsSpell(reading.Key)) return Untried;
        return study.NameOf(reading.Key) is { Length: > 0 } own ? own : SpellText.Name(reading);
    }
}
