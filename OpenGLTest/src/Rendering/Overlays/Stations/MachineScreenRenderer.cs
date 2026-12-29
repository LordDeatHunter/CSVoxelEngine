using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Machines;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Stations;

/// <summary>
/// A machine's screen (<see cref="MachineView"/>, laid out by <see cref="MachineScreenLayout"/>): the state line, the machine
/// between the chests and pipes that really stand at its sides, joined to it by bronze-framed glass
/// (<see cref="SupplyPipeRenderer"/>), and the cards that set its sides and recipe, or the grid of its recipes. What holds the
/// machine up is red. Render thread only.
/// </summary>
internal sealed class MachineScreenRenderer(GL gl, UIRenderer ui)
{
    private const float TitleScale = 1.7f;
    private const float RecipeSlot = 68f;
    private const float ArrowWidth = 44f;

    private readonly SupplyPipeRenderer _pipes = new(gl, ui);

    private static readonly Rgba AlarmFill = Rgba.Lerp(Bevels.Inset.Outline, DangerRed, 0.55f);
    private static readonly BevelStyle AlarmCard = new(AlarmFill, Rgba.Lerp(AlarmFill, Bevels.Inset.Outline, 0.25f),
        Bevels.Inset.Outline, DangerRed, Rgba.Lerp(AlarmFill, Bevels.Inset.Outline, 0.5f));

    internal void Draw(MachineView view, float time)
    {
        if (ui.Font == null) return;
        var canvas = ui.ScreenSize;
        ui.DrawPanelFrame(MachineScreenLayout.Panel(canvas));
        var header = MachineScreenLayout.Header(canvas);
        ui.DrawBlockIcon(new Vector2(header.Left + 20f, header.Top + 20f), 38f, view.BlockId);
        using (ui.UseFont(UiFont.Display))
            ui.DrawTextCenteredY(view.Name.ToUpperInvariant(), header.Left + 50f, header.Top + 20f, ui.HeadScale, Paint);
        ui.Bevel.Button(MachineScreenLayout.CloseButton(canvas), "CLOSE", true, SlotBorderColor);
        if (view.RecipeMode)
        {
            DrawRecipeGrid(view, canvas, time);
            return;
        }

        var state = MachineStateText.Of(view);
        DrawState(canvas, state.Title, state.Hint, state.Tone switch
        {
            StateTone.Good => ReadyGreen,
            StateTone.Warning => AccentAmber,
            _ => DangerRed,
        });
        ui.Bevel.Inset(MachineScreenLayout.Stage(canvas));
        DrawLanes(view, canvas, true, time);
        DrawLanes(view, canvas, false, time);
        DrawMachine(view, canvas, state);
        DrawSides(view, canvas);
        DrawRoles(view, canvas);
        DrawRecipe(view, canvas, time);
    }

    private void DrawState(Vector2 canvas, string title, string hint, Rgba color)
    {
        var (line, note) = MachineScreenLayout.State(canvas);
        using (ui.UseFont(UiFont.Display))
        {
            var fitted = ui.FitLine(title, ui.HeadScale * TitleScale, line.Size.X);
            ui.DrawTextMiddle(fitted.Text, line.Center, fitted.Scale, color);
        }
        Body(hint, note.Center, note.Size.X, Paint);
    }

    // ---- the stage

    private void DrawLanes(MachineView view, Vector2 canvas, bool input, float time)
    {
        var lanes = view.Lanes(input);
        if (lanes.Count == 0)
        {
            DrawNoLane(MachineScreenLayout.Lane(canvas, input, 0, 1), input);
            return;
        }
        var placed = lanes.Select((face, i) => MachineScreenLayout.Lane(canvas, input, i, lanes.Count,
            face < view.Stocks.Count && view.Stocks[face].SlotCount > 0)).ToArray();
        for (var i = 0; i < placed.Length; i++)
        {
            var face = lanes[i];
            var stock = face < view.Stocks.Count ? view.Stocks[face] : SideStock.None;
            var alarm = input ? Starves(view, face, stock) : view.Status is { Wait: MachineWait.OutputFull };
            DrawLane(view, placed[i], face, stock, input, alarm, time);
        }
        _pipes.Collar(placed.Select(l => l.Glass).ToArray(), input);
    }

    // Whether this side is why the machine waits: it wants something the side does not have
    private static bool Starves(MachineView view, int face, SideStock stock) => view.Status switch
    {
        { Wait: MachineWait.NoInput } => true,
        { Wait: MachineWait.MissingPart } status => view.Links[face].Link == SideLink.Pipe || stock.Slots.All(s => s.Id != status.ItemId),
        _ => false,
    };

    private void DrawNoLane(MachineLane lane, bool input)
    {
        ui.Bevel.Slot(lane.Picture.Inset(12f), false);
        using (ui.UseFont(UiFont.Display))
            ui.DrawTextMiddle(input ? "IN" : "OUT", lane.Picture.Center, ui.CountScale, TextDim);
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw(input ? "Nothing feeds it.\nPut a chest or a pipe at a PULL side."
                : "Nothing takes what it makes.\nPut a chest or a pipe at a PUSH side.", lane.Slots!.Value, ui.CountScale, TextDim, TextAlign.Center);
    }

    private void DrawLane(MachineView view, MachineLane lane, int face, SideStock stock, bool input, bool alarm, float time)
    {
        if (alarm) ui.Bevel.Draw(lane.Box.Inset(1f), AlarmCard);
        var side = SideRoles.FaceNames[face];
        if (lane.Heading is { } heading)
            using (ui.UseFont(UiFont.Display))
                ui.DrawTextMiddle($"{(input ? "IN" : "OUT")}: {(alarm ? input ? "EMPTY" : "FULL" : side.ToUpperInvariant())}",
                    heading.Center, ui.CountScale, alarm ? Rgba.White : TextDim);

        var (carried, flow) = input ? Feeding(view, stock, face) : Leaving(view);
        _pipes.Glass(lane.Glass, carried, flow, alarm, time);
        ui.DrawBlockIcon(lane.Picture.Center, lane.Picture.Size.X, view.Links[face].BlockId);

        if (lane.Slots is { } slots)
            for (var i = 0; i < stock.SlotCount; i++)
            {
                var cell = MachineScreenLayout.Slot(slots, i, stock.SlotCount);
                ui.Bevel.Slot(cell.Inset(1f), false);
                if (i < stock.Slots.Count) ui.DrawIdIcon(cell.Center, cell.Size.X * 0.68f, stock.Slots[i].Id, 0f, time);
            }
        var caption = Caption(view, stock, face, input, alarm);
        Body(lane.Heading == null ? $"{side}: {caption}" : caption, lane.Caption.Center, lane.Caption.Size.X, alarm ? Rgba.White : Paint);
    }

    // What runs in the glass from a side that feeds the machine
    private static (IReadOnlyList<ushort> Items, SupplyFlow Flow) Feeding(MachineView view, SideStock stock, int face)
    {
        if (view.Status is not { Wait: not MachineWait.NoInput } status) return ([], SupplyFlow.Moving);
        var items = view.Links[face].Link == SideLink.Pipe
            ? view.Held.Select(h => h.Id).ToList()
            : stock.Slots.Select(s => s.Id).Where(view.Wants).Distinct().ToList();
        return (items, status.Works ? SupplyFlow.Moving : SupplyFlow.Still);
    }

    private static (IReadOnlyList<ushort> Items, SupplyFlow Flow) Leaving(MachineView view) =>
        view is { Status: { Works: true } status, Recipe: { } recipe }
            ? status.Wait == MachineWait.OutputFull ? ([status.ItemId], SupplyFlow.Packed) : ([recipe.ResultId], SupplyFlow.Moving)
            : ([], SupplyFlow.Moving);

    private static string Caption(MachineView view, SideStock stock, int face, bool input, bool alarm)
    {
        if (view.Links[face].Link == SideLink.Pipe || stock.SlotCount == 0) return NameOf(view.Links[face].BlockId);
        if (alarm && !input) return $"{stock.Slots.Count} of {stock.SlotCount} slots full";
        var wanted = input ? stock.Slots.FirstOrDefault(s => view.Wants(s.Id)).Id : view.Recipe?.ResultId ?? 0;
        if (wanted == 0) return stock.Slots.Count == 0 ? "Empty" : input ? "Nothing it can work" : $"{stock.Slots.Count} of {stock.SlotCount} slots full";
        return $"{stock.Slots.Where(s => s.Id == wanted).Sum(s => s.Count)} {Inventory.DisplayName(wanted)}";
    }

    private void DrawMachine(MachineView view, Vector2 canvas, MachineStateText state)
    {
        var works = view.Status is { Works: true };
        DrawSupplies(view, MachineScreenLayout.Supplies(canvas));
        var picture = MachineScreenLayout.Machine(canvas);
        ui.DrawBlockIcon(picture.Center, picture.Size.X, view.BlockId);
        ui.Bevel.Slider(MachineScreenLayout.Progress(canvas), works ? view.Progress : 0f, Vector2.Zero, false);
        var holds = MachineScreenLayout.Holds(canvas);
        var line = view.Status is { Wait: MachineWait.OutputFull or MachineWait.Spilling } status
            ? $"{Inventory.DisplayName(status.ItemId)} falls out on top"
            : view.Held.Count > 0 ? $"Holds {string.Join(", ", view.Held.Select(h => $"{h.Count} {Inventory.DisplayName(h.Id)}"))}"
            : MachineScreenTexts.Idle(view.Kind);
        Body(line, holds.Center, holds.Size.X, works && state.Tone != StateTone.Good ? AccentAmber : TextDim);
    }

    // What the machine runs on, each with its icon: the shaft's turn, and water where it needs some
    private void DrawSupplies(MachineView view, UiRect row)
    {
        var supplies = new List<(string Icon, string Text, bool Ok)>
        {
            ("item/bronze_gear", view.Speed > 0f ? $"Shaft turning, speed {view.Speed:0.#}" : "Shaft stands still", view.Speed > 0f),
        };
        if (view.Watered is { } watered) supplies.Add(("item/water_bucket", watered ? "Water reaches it" : "No water", watered));
        const float icon = 32f;
        const float gap = 28f;
        using var _ = ui.UseFont(UiFont.Body);
        var width = supplies.Sum(s => icon + Space.Sm + ui.TextWidth(s.Text, ui.CountScale)) + gap * (supplies.Count - 1);
        var left = row.Center.X - width * 0.5f;
        foreach (var (name, text, ok) in supplies)
        {
            ui.DrawIdIcon(new Vector2(left + icon * 0.5f, row.Center.Y), icon, HeaderIcons.IdOf(name), 0f, 0f);
            left += icon + Space.Sm;
            ui.DrawTextCenteredY(text, left, row.Center.Y, ui.CountScale, ok ? TextDim : DangerRed);
            left += ui.TextWidth(text, ui.CountScale) + gap;
        }
    }

    // ---- the cards

    private void DrawSides(MachineView view, Vector2 canvas)
    {
        var card = MachineScreenLayout.SidesCard(canvas);
        ui.Bevel.Card(card);
        Heading("SIDES", card);
        for (var i = 0; i < MachineScreenLayout.TileOrder.Length; i++)
        {
            var face = MachineScreenLayout.TileOrder[i];
            var tile = MachineScreenLayout.SideTile(canvas, i);
            var (link, block) = view.Links[face];
            ui.Bevel.Tile(tile, face == view.Selected ? Bevels.ChipOn.Light : null, ui.IsHovered(tile.Center, tile.Size));
            using (ui.UseFont(UiFont.Display))
                ui.DrawTextCenteredY(SideRoles.FaceNames[face].ToUpperInvariant(), tile.Left + 12f, tile.Top + 20f, ui.CountScale,
                    link != SideLink.None || face == view.Selected ? Paint : TextDim);
            using (ui.UseFont(UiFont.Body))
                ui.DrawTextCenteredY(SideConfigRenderer.LabelOf(view.Roles[face]), tile.Left + 12f, tile.Bottom - 20f, ui.CountScale,
                    link != SideLink.None ? AccentAmber : TextDim);
            if (block != 0 && !BlockType.IsFluid(block))
                ui.DrawBlockIcon(new Vector2(tile.Right - 34f, tile.Bottom - 36f), link != SideLink.None ? 52f : 34f, block);
        }
    }

    private void DrawRoles(MachineView view, Vector2 canvas)
    {
        var card = MachineScreenLayout.RolesCard(canvas);
        ui.Bevel.Card(card);
        Heading($"{SideRoles.FaceNames[view.Selected]} side", card);
        var note = MachineScreenLayout.RolesNote(canvas);
        var block = view.Links[view.Selected].BlockId;
        Body(block == 0 ? "Nothing stands there" : NameOf(block), note.Center, note.Size.X, TextDim);
        for (var i = 0; i < MachineScreenLayout.RoleOrder.Length; i++)
        {
            var role = MachineScreenLayout.RoleOrder[i];
            ui.Bevel.Chip(MachineScreenLayout.RoleButton(canvas, i), SideConfigRenderer.LabelOf(role), view.Roles[view.Selected] == role);
        }
        var hint = MachineScreenLayout.RoleHint(canvas);
        Body(view.Roles[view.Selected] switch
        {
            SideRole.Input => "Pull takes input in",
            SideRole.Output => "Push hands it out",
            SideRole.Both => "Takes input in and hands output out",
            _ => "Nothing goes through this side",
        }, hint.Center, hint.Size.X, TextDim);
    }

    private void DrawRecipe(MachineView view, Vector2 canvas, float time)
    {
        var card = MachineScreenLayout.RecipeCard(canvas);
        ui.Bevel.Card(card);
        Heading(view.Picked < 0 && view.Kind != MachineKind.Assemble ? "RECIPE: AUTO" : "RECIPE", card);
        var row = MachineScreenLayout.RecipeRow(canvas);
        if (view.Recipe is { } recipe) DrawParts(view, recipe, row, time);
        else
            Body(view.Kind == MachineKind.Assemble ? "Nothing picked yet" : "Works whatever it is fed", row.Center, row.Size.X, TextDim);
        var unpicked = view.Status is { Wait: MachineWait.NoRecipe };
        ui.Bevel.Button(MachineScreenLayout.RecipeButton(canvas, false), "CHANGE RECIPE", true, unpicked ? ReadyGreen : SlotBorderColor);
    }

    // The parts of a unit in one row or two, an arrow and the result, the names under them
    private void DrawParts(MachineView view, MachineRecipe recipe, UiRect row, float time)
    {
        var parts = view.Parts();
        var rows = parts.Count > 4 ? 2 : 1;
        var columns = (int)MathF.Ceiling(parts.Count / (float)rows);
        var named = 28f;
        var size = MathF.Min(RecipeSlot, MathF.Min((row.Size.X - ArrowWidth) / (columns + 1) - 6f, (row.Size.Y - named) / rows - 6f));
        var step = size + 6f;
        var left = row.Center.X - (columns * step + ArrowWidth + size) * 0.5f;
        var middle = row.Top + (row.Size.Y - named) * 0.5f;
        for (var i = 0; i < parts.Count; i++)
        {
            var (id, need, have) = parts[i];
            var center = new Vector2(left + i % columns * step + size * 0.5f, middle + (i / columns - (rows - 1) * 0.5f) * step);
            DrawItem(center, size, id, need, have >= need ? Rgba.White : AccentAmber, time);
        }
        var arrow = left + columns * step - 6f + ArrowWidth * 0.5f;
        using (ui.UseFont(UiFont.Display))
            ui.DrawTextMiddle(">", new Vector2(arrow, middle), ui.HeadScale * 1.3f, AccentAmber);
        var result = arrow + ArrowWidth * 0.5f + size * 0.5f;
        DrawItem(new Vector2(result, middle), size, recipe.ResultId, recipe.ResultCount, Rgba.White, time);
        var names = parts.Count == 1
            ? $"{Inventory.DisplayName(parts[0].Id)} into {Inventory.DisplayName(recipe.ResultId)}"
            : Inventory.DisplayName(recipe.ResultId);
        Body(names, new Vector2(row.Center.X, row.Bottom - named * 0.5f), row.Size.X, Paint);
    }

    private void DrawItem(Vector2 center, float size, ushort id, int count, Rgba color, float time)
    {
        ui.Bevel.Slot(new UiRect(center, new Vector2(size)), false);
        ui.DrawIdIcon(center, size * 0.66f, id, 0f, time);
        if (count <= 1 && color == Rgba.White) return;
        var text = count.ToString();
        ui.DrawTextCenteredY(text, center.X + size * 0.5f - 6f - ui.TextWidth(text, ui.CountScale), center.Y + size * 0.5f - 13f, ui.CountScale, color);
    }

    // ---- the recipe grid

    private void DrawRecipeGrid(MachineView view, Vector2 canvas, float time)
    {
        var hovered = ui.Pointer is { } pointer ? MachineScreenLayout.HitAt(pointer, canvas, view) : default;
        var hint = hovered.Kind != MachineHitKind.RecipeCell ? "What should it make?"
            : hovered.Pick >= 0 ? MachineScreenTexts.Describe(view.Recipes[hovered.Pick])
            : view.Kind == MachineKind.Assemble ? "Nothing: it stands idle" : "Auto: the first recipe that takes what it holds";
        DrawState(canvas, "PICK A RECIPE", hint, Paint);
        ui.Bevel.Button(MachineScreenLayout.RecipeButton(canvas, true), "BACK", true, SlotBorderColor);
        ui.Bevel.Inset(MachineScreenLayout.RecipeWell(canvas));
        for (var index = 0; index <= view.Recipes.Count; index++)
        {
            var cell = MachineScreenLayout.RecipeCell(canvas, index, view.Recipes.Count);
            var picked = view.Picked == index - 1;
            if (index == 0)
            {
                ui.Bevel.Chip(cell, view.Kind == MachineKind.Assemble ? "NONE" : "AUTO", picked, UiFont.Body);
                continue;
            }
            ui.Bevel.Slot(cell, picked);
            if (hovered.Kind == MachineHitKind.RecipeCell && hovered.Pick == index - 1)
                ui.DrawRect(cell.Center, cell.Inset(Bevel.PixelSize).Size, HoverBackground.WithAlpha(0.6f));
            var recipe = view.Recipes[index - 1];
            ui.DrawIdIcon(cell.Center, cell.Size.X * 0.68f, recipe.ResultId, 0f, time);
            if (recipe.ResultCount > 1)
                ui.DrawTextCenteredY(recipe.ResultCount.ToString(), cell.Left + 5f, cell.Bottom - 11f, ui.CountScale, Rgba.White);
        }
    }

    // ---- the letters

    private static string NameOf(ushort block) => BlockType.ById[block]?.DisplayName ?? "";

    private void Heading(string text, UiRect card)
    {
        using var _ = ui.UseFont(UiFont.Display);
        ui.DrawTextMiddle(text.ToUpperInvariant(), MachineScreenLayout.CardHeading(card).Center, ui.CountScale, Paint);
    }

    private void Body(string text, Vector2 center, float width, Rgba color)
    {
        using var _ = ui.UseFont(UiFont.Body);
        var fitted = ui.FitLine(text, ui.CountScale, width);
        ui.DrawTextMiddle(fitted.Text, center, fitted.Scale, color);
    }
}
