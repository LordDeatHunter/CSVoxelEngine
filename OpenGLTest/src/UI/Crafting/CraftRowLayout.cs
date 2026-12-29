using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Crafting;

/// <summary>
/// GL-free geometry of one crafting row in canvas units: the item's icon, two lines of text, the [?] button, the parts right-aligned and,
/// for a row that opens, its toggle at the end: a small arrow, or the wide "3 WAYS" button (<see cref="Wide"/>) while the
/// row asks or is open, which takes the parts' place. The draw and the hit-test read this one definition.
/// </summary>
public readonly record struct CraftRowLayout(UiRect Row, int Parts, bool Openable, bool Wide)
{
    public const float Height = 50f;
    public const float IconSize = 40f;

    // The room of the row's [?] button (the steps to its item), left of the parts
    private const float HelpRoom = 34f;
    private const float HelpSize = 26f;
    private const float PartPitch = 46f;
    private const float PartIcon = 34f;
    private const float PartGap = 6f;
    private const float TextMinWidth = 130f;
    private const float WideToggle = 122f;
    private const float ToggleSize = 32f;
    private const float LineOffset = 11f;

    /// <summary>The layout of a row that stands as <paramref name="pick"/> says.</summary>
    public static CraftRowLayout Of(UiRect row, in CraftPick pick, bool open) =>
        new(row, pick.Shown.Members.Length, pick.Openable, open || pick.State == CraftPickState.Ask);

    public UiRect Icon => new(new Vector2(Row.Left + UiTheme.Space.Sm + IconSize * 0.5f, Row.Center.Y), new Vector2(IconSize));

    public float TextLeft => Icon.Right + UiTheme.Space.Md;

    /// <summary>The name's middle, and the line's under it.</summary>
    public float NameY => Row.Center.Y - LineOffset;

    public float LineY => Row.Center.Y + LineOffset;

    /// <summary>The button that opens and closes the row; nothing on a row that does not open.</summary>
    public UiRect? Toggle
    {
        get
        {
            if (!Openable) return null;
            var width = Wide ? WideToggle : ToggleSize;
            return new UiRect(new Vector2(Row.Right - UiTheme.Space.Sm - width * 0.5f, Row.Center.Y), new Vector2(width, ToggleSize));
        }
    }

    private float PartsRight => (Toggle?.Left ?? Row.Right) - UiTheme.Space.Sm;

    // The parts close up when there are many, so the name keeps its room
    private float Pitch => Math.Clamp((PartsRight - TextLeft - TextMinWidth - HelpRoom) / Math.Max(1, Parts), PartGap * 3f, PartPitch);

    /// <summary>The width a part's count may take.</summary>
    public float PartWidth => Pitch - 2f;

    /// <summary>Part <paramref name="index"/>'s icon, in the recipe's order.</summary>
    public UiRect Part(int index)
    {
        var size = MathF.Min(PartIcon, Pitch - PartGap * 0.5f);
        return new UiRect(new Vector2(PartsRight - (Parts - index - 0.5f) * Pitch, Row.Center.Y), new Vector2(size));
    }

    private float PartsLeft => PartsRight - (Wide ? 0f : Parts * Pitch);

    /// <summary>The [?] button, which shows the steps to the row's item.</summary>
    public UiRect Help => new(new Vector2(PartsLeft - HelpRoom * 0.5f, Row.Center.Y), new Vector2(HelpSize));

    /// <summary>The width the row's two lines of text may take.</summary>
    public float TextWidth => MathF.Max(0f, PartsLeft - HelpRoom - TextLeft);

    /// <summary>The part under <paramref name="point"/>, or -1.</summary>
    public int PartAt(Vector2 point)
    {
        if (Wide) return -1;
        for (var i = 0; i < Parts; i++)
            if (new UiRect(Part(i).Center, new Vector2(Pitch, Row.Size.Y)).Contains(point))
                return i;
        return -1;
    }
}
