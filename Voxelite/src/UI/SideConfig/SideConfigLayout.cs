using System.Numerics;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.SideConfig;

/// <summary>
/// GL-free geometry of a pipe's side configuration panel in canvas units, centered on the canvas, after EnderIO's
/// conduit screen (one row per side): a title row, a hint line, then one row per side (<see cref="SideRoles.Faces"/>
/// order) holding the side's name and what stands against it, its connection toggle, and the four role buttons in
/// <see cref="RoleOrder"/>, and a CLOSE button at the bottom. The draw (<c>SideConfigRenderer</c>) and the
/// clicks (<c>SideConfigInput</c>) read this one definition through <see cref="HitAt"/>.
/// </summary>
public static class SideConfigLayout
{
    public const float PanelWidth = 960f;
    public const float PanelHeight = 600f;
    public const float TitleHeight = 40f;
    public const float HintHeight = 28f;
    public const float RowHeight = 54f;
    public const float Gap = 8f;
    public const float NameWidth = 330f;
    public const float ToggleWidth = 144f;
    public const float ButtonWidth = 200f;
    public const float ButtonHeight = 44f;

    /// <summary>The role buttons left to right: EnderIO's pull, push, both and disabled.</summary>
    public static readonly SideRole[] RoleOrder = [SideRole.Input, SideRole.Output, SideRole.Both, SideRole.Disabled];

    /// <summary>The panel.</summary>
    public static UiRect Panel(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight));

    private static UiRect Content(Vector2 canvas) => PanelFrameLayout.Standard(Panel(canvas)).Content;

    /// <summary>The title row.</summary>
    public static UiRect Title(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
    }

    /// <summary>The hint line under the title.</summary>
    public static UiRect Hint(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top + TitleHeight), new Vector2(content.Size.X, HintHeight));
    }

    /// <summary>Side <paramref name="face"/>'s row.</summary>
    public static UiRect Row(int face, Vector2 canvas)
    {
        var content = Content(canvas);
        var top = content.Top + TitleHeight + HintHeight + Gap + face * (RowHeight + Gap);
        return UiRect.FromTopLeft(new Vector2(content.Left, top), new Vector2(content.Size.X, RowHeight));
    }

    /// <summary>The name cell of side <paramref name="face"/>'s row.</summary>
    public static UiRect Name(int face, Vector2 canvas)
    {
        var row = Row(face, canvas);
        return UiRect.FromTopLeft(new Vector2(row.Left, row.Top), new Vector2(NameWidth, RowHeight));
    }

    /// <summary>The connection toggle of side <paramref name="face"/>'s row.</summary>
    public static UiRect Toggle(int face, Vector2 canvas)
    {
        var row = Row(face, canvas);
        return UiRect.FromTopLeft(new Vector2(row.Left + NameWidth + Gap, row.Top), new Vector2(ToggleWidth, RowHeight));
    }

    /// <summary>Role button <paramref name="index"/> (into <see cref="RoleOrder"/>) of side <paramref name="face"/>'s row.</summary>
    public static UiRect RoleButton(int face, int index, Vector2 canvas)
    {
        var row = Row(face, canvas);
        var left = row.Left + NameWidth + Gap + ToggleWidth + Gap;
        var width = (row.Right - left - Gap * (RoleOrder.Length - 1)) / RoleOrder.Length;
        return UiRect.FromTopLeft(new Vector2(left + index * (width + Gap), row.Top), new Vector2(width, RowHeight));
    }

    /// <summary>The CLOSE button, centered at the bottom of the panel.</summary>
    public static UiRect CloseButton(Vector2 canvas)
    {
        var content = Content(canvas);
        return new UiRect(new Vector2(content.Center.X, content.Bottom - ButtonHeight * 0.5f),
            new Vector2(ButtonWidth, ButtonHeight));
    }

    /// <summary>What <paramref name="point"/> lands on; <paramref name="face"/> and <paramref name="role"/> name the side
    /// and role of a <see cref="SideConfigHitKind.Connection"/>, <see cref="SideConfigHitKind.Role"/> or
    /// <see cref="SideConfigHitKind.Port"/> hit. Only a side facing a station (<paramref name="ports"/>, per side)
    /// cycles a port on its name cell.</summary>
    public static SideConfigHitKind HitAt(Vector2 point, Vector2 canvas, out int face, out SideRole role, bool[] ports)
    {
        face = -1;
        role = SideRole.Disabled;
        if (!Panel(canvas).Contains(point)) return SideConfigHitKind.None;
        if (CloseButton(canvas).Contains(point)) return SideConfigHitKind.Close;
        for (var side = 0; side < SideRoles.Faces.Length; side++)
        {
            if (!Row(side, canvas).Contains(point)) continue;
            face = side;
            if (Toggle(side, canvas).Contains(point)) return SideConfigHitKind.Connection;
            if (ports[side] && Name(side, canvas).Contains(point)) return SideConfigHitKind.Port;
            for (var i = 0; i < RoleOrder.Length; i++)
            {
                if (!RoleButton(side, i, canvas).Contains(point)) continue;
                role = RoleOrder[i];
                return SideConfigHitKind.Role;
            }
            return SideConfigHitKind.Panel;
        }
        return SideConfigHitKind.Panel;
    }
}
