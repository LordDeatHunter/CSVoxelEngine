using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI;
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
        SideRole.Output => AccentAmber,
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
        ui.DrawPanelFrame(SideConfigLayout.Panel(canvas));
        var title = SideConfigLayout.Title(canvas);
        ui.DrawTextCenteredY(view.Title, title.Left, title.Center.Y, ui.HeadScale, AccentAmber);
        var hint = SideConfigLayout.Hint(canvas);
        var hintText = view.RecipeMode ? RecipeHint(view, canvas)
            : view.IsPipe ? "Pull takes items out, push delivers them in"
            : "Pull takes input in, push hands output out";
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw(hintText, hint, ui.CountScale, TextDim, middle: true);

        if (view.RecipeMode)
            DrawRecipes(view, canvas, timeSeconds);
        else
            for (var face = 0; face < SideRoles.Faces.Length; face++)
                DrawRow(view, face, canvas);

        if (view.Recipes.Count > 0)
        {
            var recipe = SideConfigLayout.RecipeButton(canvas);
            var picked = view.Picked >= 0 && view.Picked < view.Recipes.Count ? view.Recipes[view.Picked].Name : "AUTO";
            ui.Bevel.Toggle(recipe, view.RecipeMode ? "SIDES" : $"RECIPE: {picked}", view.RecipeMode, LinkBlue);
        }

        ui.Bevel.Button(SideConfigLayout.CloseButton(canvas), "CLOSE", true, SlotBorderColor);
    }

    private void DrawRow(SideConfigView view, int face, Vector2 canvas)
    {
        var name = SideConfigLayout.Name(face, canvas);
        var against = view.Neighbors[face];
        ui.Bevel.Tile(name, hovered: view.IsPipe && view.PortNames[face] != null && Hovered(view, name));
        ui.DrawTextCenteredY(SideRoles.FaceNames[face].ToUpperInvariant(), name.Left + Inset, name.Center.Y - 10f,
            ui.CountScale, Rgba.White);
        var below = against ?? "nothing";
        if (view.IsPipe && view.PortNames[face] is { } ports)
        {
            var port = view.Ports[face];
            // The port first: a long station name is what gets cut
            below = $"{(port >= 0 && port < ports.Length ? ports[port] : "Auto")}: {against}";
        }
        using (ui.UseFont(UiFont.Body))
            ui.DrawTextCenteredY(ui.FittedText(below, ui.CountScale, name.Size.X - 2f * Inset), name.Left + Inset,
                name.Center.Y + 12f, ui.CountScale, against != null ? TextDim : SlotBorderColor);

        if (view.IsPipe)
        {
            var toggle = SideConfigLayout.Toggle(face, canvas);
            var linked = view.Connected[face];
            ui.Bevel.Toggle(toggle, linked ? "LINKED" : "CUT", true, linked ? ReadyGreen : DangerRed);
        }

        for (var i = 0; i < SideConfigLayout.RoleOrder.Length; i++)
        {
            var role = SideConfigLayout.RoleOrder[i];
            var rect = SideConfigLayout.RoleButton(face, i, canvas);
            var picked = view.Roles[face] == role;
            ui.Bevel.Toggle(rect, LabelOf(role), picked, ColorOf(role));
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
            ui.Bevel.Toggle(rect, index == 0 ? "AUTO" : "", picked, ReadyGreen);
            if (index == 0) continue;
            var (resultId, count, _) = view.Recipes[index - 1];
            ui.DrawIdIcon(rect.Center, rect.Size.X - 18f, resultId, 0f, timeSeconds);
            if (count > 1)
                ui.DrawTextCenteredY(count.ToString(), rect.Left + 4f, rect.Bottom - 10f, ui.CountScale, Rgba.White);
        }
    }

    private static bool Hovered(SideConfigView view, UiRect rect) => view.Hover is { } p && rect.Contains(p);
}
