using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI;
using VoxelEngine.UI.SideConfig;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// A pipe's side configuration panel (<see cref="SideConfigView"/>, laid out by <see cref="SideConfigLayout"/>), in
/// the machine screen's dress: the pipe's name, a hint, one row per side with its name and what stands against it, its
/// LINKED/CUT toggle and the four role plates, the picked one polished, and CLOSE. Render thread only.
/// </summary>
internal sealed class SideConfigRenderer(UIRenderer ui)
{
    private const float Inset = 12f;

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
        ui.DrawPanelFrame(SideConfigLayout.Panel(canvas));
        var title = SideConfigLayout.Title(canvas);
        ui.DrawTextCenteredY(view.Title.ToUpperInvariant(), title.Left, title.Center.Y, ui.HeadScale, Paint);
        var hint = SideConfigLayout.Hint(canvas);
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw("Pull takes items out, push delivers them in", hint, ui.CountScale, TextDim, middle: true);

        for (var face = 0; face < SideRoles.Faces.Length; face++)
            DrawRow(view, face, canvas);

        ui.Bevel.Button(SideConfigLayout.CloseButton(canvas), "CLOSE", true, SlotBorderColor);
    }

    private void DrawRow(SideConfigView view, int face, Vector2 canvas)
    {
        var name = SideConfigLayout.Name(face, canvas);
        var against = view.Neighbors[face];
        ui.Bevel.Tile(name, hovered: view.PortNames[face] != null && Hovered(view, name));
        ui.DrawTextCenteredY(SideRoles.FaceNames[face].ToUpperInvariant(), name.Left + Inset, name.Center.Y - 10f,
            ui.CountScale, Rgba.White);
        var below = against ?? "nothing";
        if (view.PortNames[face] is { } ports)
        {
            var port = view.Ports[face];
            // The port first: a long station name is what gets cut
            below = $"{(port >= 0 && port < ports.Length ? ports[port] : "Auto")}: {against}";
        }
        using (ui.UseFont(UiFont.Body))
            ui.DrawTextCenteredY(ui.FittedText(below, ui.CountScale, name.Size.X - 2f * Inset), name.Left + Inset,
                name.Center.Y + 12f, ui.CountScale, against != null ? TextDim : SlotBorderColor);

        var linked = view.Connected[face];
        ui.Bevel.Toggle(SideConfigLayout.Toggle(face, canvas), linked ? "LINKED" : "CUT", true, linked ? ReadyGreen : DangerRed);

        for (var i = 0; i < SideConfigLayout.RoleOrder.Length; i++)
        {
            var role = SideConfigLayout.RoleOrder[i];
            var rect = SideConfigLayout.RoleButton(face, i, canvas);
            ui.Bevel.Chip(rect, LabelOf(role), view.Roles[face] == role);
        }
    }

    private static bool Hovered(SideConfigView view, UiRect rect) => view.Hover is { } p && rect.Contains(p);
}
