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
/// both green, disabled red), and CLOSE; on a machine with recipes also RECIPE, which swaps the rows for a grid of its
/// recipes' results (auto first, the picked one lit, the hovered one named in the hint line). Render thread only.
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

    internal void Draw(SideConfigView view, float timeSeconds)
    {
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(SideConfigLayout.Panel(canvas), CardBackground);
        var title = SideConfigLayout.Title(canvas);
        ui.DrawTextCenteredY(view.Title, title.Left, title.Center.Y, ui.HeadScale, AccentGold);
        var hint = SideConfigLayout.Hint(canvas);
        var hintText = view.RecipeMode ? RecipeHint(view, canvas)
            : view.IsPipe ? "Pull takes items out, push delivers them in"
            : "Pull takes input in, push hands output out";
        ui.DrawTextCenteredY(ui.FittedText(hintText, ui.CountScale, hint.Size.X), hint.Left, hint.Center.Y, ui.CountScale,
            TextDim);

        if (view.RecipeMode)
            DrawRecipes(view, canvas, timeSeconds);
        else
            for (var face = 0; face < SideRoles.Faces.Length; face++)
                DrawRow(view, face, canvas);

        if (view.Recipes.Count > 0)
        {
            var recipe = SideConfigLayout.RecipeButton(canvas);
            var picked = view.Picked >= 0 && view.Picked < view.Recipes.Count ? view.Recipes[view.Picked].Name : "AUTO";
            var label = view.RecipeMode ? "SIDES" : ui.FittedText($"RECIPE: {picked}", ui.CountScale, recipe.Size.X - Inset);
            Button(recipe, label, Hovered(view, recipe), LinkBlue, lit: view.RecipeMode);
        }

        var close = SideConfigLayout.CloseButton(canvas);
        Button(close, "CLOSE", Hovered(view, close), SlotBorderColor, lit: false);
    }

    private void DrawRow(SideConfigView view, int face, Vector2 canvas)
    {
        var name = SideConfigLayout.Name(face, canvas);
        var against = view.Neighbors[face];
        ui.DrawTextCenteredY(SideRoles.FaceNames[face].ToUpperInvariant(), name.Left + Inset, name.Center.Y - 10f,
            ui.CountScale, Rgba.White);
        var below = against ?? "nothing";
        if (view.IsPipe && view.PortNames[face] is { } ports)
        {
            var port = view.Ports[face];
            // The port first: a long station name is what gets cut
            below = $"{(port >= 0 && port < ports.Length ? ports[port] : "Auto")}: {against}";
            if (Hovered(view, name)) ui.DrawRect(name.Center, name.Size, ButtonHover);
        }
        ui.DrawTextCenteredY(ui.FittedText(below, ui.CountScale, name.Size.X - Inset), name.Left + Inset,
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

    // The recipe under the pointer, or what the grid is for
    private static string RecipeHint(SideConfigView view, Vector2 canvas)
    {
        if (view.Hover is not { } pointer
            || SideConfigLayout.RecipeHitAt(pointer, canvas, view.Recipes.Count, out var pick) != SideConfigHitKind.RecipeCell)
            return "Pick what the machine makes; auto works whatever it is fed";
        return pick < 0 ? "Auto: the first recipe that takes what it holds" : view.Recipes[pick].Name;
    }

    // Auto, then one cell per recipe with its result's icon and count; the picked one lit
    private void DrawRecipes(SideConfigView view, Vector2 canvas, float timeSeconds)
    {
        for (var index = 0; index <= view.Recipes.Count; index++)
        {
            var rect = SideConfigLayout.RecipeCell(index, canvas);
            var picked = view.Picked == index - 1;
            var hovered = Hovered(view, rect);
            ui.DrawRect(rect.Center, rect.Size, picked ? Shade(ReadyGreen, 3) : hovered ? ButtonHover : ChipBackground);
            ui.DrawBorder(rect.Center, rect.Size, Border.Standard, picked ? ReadyGreen : SlotBorderColor);
            if (index == 0)
            {
                ui.DrawTextMiddle("AUTO", rect.Center, ui.CountScale, picked ? Rgba.White : TextDim);
                continue;
            }
            var (resultId, count, _) = view.Recipes[index - 1];
            ui.DrawIdIcon(rect.Center, rect.Size.X - 18f, resultId, 0f, timeSeconds);
            if (count > 1)
                ui.DrawTextCenteredY(count.ToString(), rect.Left + 4f, rect.Bottom - 10f, ui.CountScale, Rgba.White);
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
