using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.SideConfig;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The wrench's side configuration panel (<see cref="SideConfigView"/>, laid out by <see cref="SideConfigLayout"/>), in
/// the crafting card's dress: the block's name, a hint, one row per side with its name and what stands against it, a
/// pipe's LINKED/CUT toggle and the four role buttons, the picked one lit in its EnderIO color (pull blue, push orange,
/// both green, disabled red), and CLOSE. Render thread only.
/// </summary>
internal sealed class SideConfigRenderer(UIRenderer ui)
{
    private const float Inset = 12f;

    /// <summary>The color a role is shown in (EnderIO's IO overlay: pull blue, push orange, both green, disabled red).</summary>
    internal static Rgba ColorOf(SideRole role) => role switch
    {
        SideRole.Input => LinkBlue,
        SideRole.Output => AccentGold,
        SideRole.Both => ReadyGreen,
        _ => DangerRed,
    };

    /// <summary>A role button's label.</summary>
    internal static string LabelOf(SideRole role) => role switch
    {
        SideRole.Input => "PULL",
        SideRole.Output => "PUSH",
        SideRole.Both => "BOTH",
        _ => "NONE",
    };

    internal void Draw(SideConfigView view)
    {
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(SideConfigLayout.Panel(canvas), CardBackground);
        var title = SideConfigLayout.Title(canvas);
        ui.DrawTextCenteredY(view.Title, title.Left, title.Center.Y, ui.HeadScale, AccentGold);
        var hint = SideConfigLayout.Hint(canvas);
        var hintText = view.IsPipe
            ? "Pull takes items out, push delivers them in"
            : "Pull takes input in, push hands output out";
        ui.DrawTextCenteredY(ui.FittedText(hintText, ui.CountScale, hint.Size.X), hint.Left, hint.Center.Y, ui.CountScale,
            TextDim);

        for (var face = 0; face < SideRoles.Faces.Length; face++)
            DrawRow(view, face, canvas);

        var close = SideConfigLayout.CloseButton(canvas);
        Button(close, "CLOSE", Hovered(view, close), SlotBorderColor, lit: false);
    }

    private void DrawRow(SideConfigView view, int face, Vector2 canvas)
    {
        var name = SideConfigLayout.Name(face, canvas);
        var against = view.Neighbors[face];
        ui.DrawTextCenteredY(SideRoles.FaceNames[face].ToUpperInvariant(), name.Left + Inset, name.Center.Y - 10f,
            ui.CountScale, Rgba.White);
        ui.DrawTextCenteredY(ui.FittedText(against ?? "nothing", ui.CountScale, name.Size.X - Inset), name.Left + Inset,
            name.Center.Y + 12f, ui.CountScale, against != null ? TextDim : SlotBorderColor);

        if (view.IsPipe)
        {
            var toggle = SideConfigLayout.Toggle(face, canvas);
            var linked = view.Connected[face];
            Button(toggle, linked ? "LINKED" : "CUT", Hovered(view, toggle), linked ? ReadyGreen : DangerRed, lit: true);
        }

        for (var i = 0; i < SideConfigLayout.RoleOrder.Length; i++)
        {
            var role = SideConfigLayout.RoleOrder[i];
            var rect = SideConfigLayout.RoleButton(face, i, canvas);
            var picked = view.Roles[face] == role;
            Button(rect, LabelOf(role), Hovered(view, rect), picked ? ColorOf(role) : SlotBorderColor, picked);
        }
    }

    private static bool Hovered(SideConfigView view, UiRect rect) => view.Hover is { } p && rect.Contains(p);

    // A button: a picked one filled in a dark shade of its accent, a hovered one lit, its border in the accent
    private void Button(UiRect rect, string label, bool hovered, Rgba accent, bool lit)
    {
        var fill = lit ? Shade(accent, 3) : hovered ? ButtonHover : ChipBackground;
        ui.DrawRect(rect.Center, rect.Size, hovered && lit ? Shade(accent, 2) : fill);
        ui.DrawBorder(rect.Center, rect.Size, Border.Standard, accent);
        ui.DrawTextMiddle(label, rect.Center, ui.CountScale, lit ? Rgba.White : TextDim);
    }

    // The accent darkened to a 1/divisor share, nearly opaque
    private static Rgba Shade(Rgba accent, int divisor) =>
        new((byte)(accent.R / divisor), (byte)(accent.G / divisor), (byte)(accent.B / divisor), 240);
}
