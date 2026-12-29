using System;
using System.Numerics;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Machines;

/// <summary>
/// GL-free geometry of a machine's screen in canvas units: the state line over everything; the stage with the machine in the
/// middle, what feeds it on the left and what takes from it on the right, one lane each (<see cref="Lane"/>); and three cards:
/// a tile for each of the six sides, the role buttons of the picked one, and the recipe. The recipe grid takes the place of
/// the stage and the cards. The draw (<c>MachineScreenRenderer</c>) and the clicks read this one definition.
/// </summary>
public static class MachineScreenLayout
{
    private const float Gap = 14f;
    private const float HeaderHeight = 136f;
    private const float CardHeight = 280f;
    private const float LaneWidth = 262f;
    private const float MachineHalf = 146f;
    private const float CaptionHeight = 26f;
    private const float SidesWidth = 500f;
    private const float RolesWidth = 400f;
    private const float CardHead = 40f;
    private const float RecipeGap = 6f;
    private const float LargestCell = 80f;

    /// <summary>The side tiles row by row: the four walls beside the top and the bottom.</summary>
    public static readonly int[] TileOrder = [0, 1, 4, 2, 3, 5];

    /// <summary>The role buttons row by row.</summary>
    public static readonly SideRole[] RoleOrder = [SideRole.Input, SideRole.Output, SideRole.Both, SideRole.Disabled];

    /// <summary>The panel, a little above the middle so the hotbar stays in sight.</summary>
    public static UiRect Panel(Vector2 canvas) => new(canvas * 0.5f - new Vector2(0f, 32f), new Vector2(1400f, 896f));

    private static UiRect Content(Vector2 canvas) => PanelFrameLayout.Standard(Panel(canvas)).Content;

    private static UiRect Box(float left, float top, float width, float height) =>
        UiRect.FromTopLeft(new Vector2(left, top), new Vector2(width, height));

    public static UiRect Header(Vector2 canvas)
    {
        var content = Content(canvas);
        return Box(content.Left, content.Top, content.Size.X, HeaderHeight);
    }

    public static UiRect CloseButton(Vector2 canvas)
    {
        var content = Content(canvas);
        return Box(content.Right - 130f, content.Top, 130f, 38f);
    }

    /// <summary>The big state line, and the sentence under it.</summary>
    public static (UiRect Title, UiRect Hint) State(Vector2 canvas)
    {
        var header = Header(canvas);
        return (Box(header.Left + 60f, header.Top + 38f, header.Size.X - 120f, 48f),
            Box(header.Left + 60f, header.Top + 92f, header.Size.X - 120f, 30f));
    }

    public static UiRect Stage(Vector2 canvas)
    {
        var content = Content(canvas);
        var top = content.Top + HeaderHeight;
        return Box(content.Left, top, content.Size.X, content.Bottom - CardHeight - Gap - top);
    }

    /// <summary>The machine's picture, with the line of what drives it above, its progress and what it holds below.</summary>
    public static UiRect Machine(Vector2 canvas)
    {
        var stage = Stage(canvas);
        return new UiRect(new Vector2(stage.Center.X, stage.Top + 46f + 134f), new Vector2(268f));
    }

    public static UiRect Supplies(Vector2 canvas)
    {
        var stage = Stage(canvas);
        return new UiRect(new Vector2(stage.Center.X, stage.Top + 26f), new Vector2(560f, 36f));
    }

    public static UiRect Progress(Vector2 canvas)
    {
        var stage = Stage(canvas);
        return new UiRect(new Vector2(stage.Center.X, stage.Bottom - 66f), new Vector2(300f, 18f));
    }

    public static UiRect Holds(Vector2 canvas)
    {
        var stage = Stage(canvas);
        return new UiRect(new Vector2(stage.Center.X, stage.Bottom - 30f), new Vector2(620f, 36f));
    }

    /// <summary>Lane <paramref name="index"/> of <paramref name="count"/> on the left (<paramref name="input"/>) or right: one
    /// alone stands large with its slots under it, more share the column.</summary>
    /// <param name="slotted">Whether a lane alone has slots to show; without them its caption moves up to the picture.</param>
    public static MachineLane Lane(Vector2 canvas, bool input, int index, int count, bool slotted = true)
    {
        var stage = Stage(canvas);
        var height = (stage.Size.Y - 16f) / count;
        var box = Box(input ? stage.Left + 12f : stage.Right - 12f - LaneWidth, stage.Top + 8f + index * height, LaneWidth, height);
        var headed = height >= 130f;
        var top = box.Top + (headed ? 34f : 2f);
        var alone = count == 1;
        var size = alone ? 140f : MathF.Min(120f, box.Bottom - top - CaptionHeight - 4f);
        var picture = new UiRect(new Vector2(box.Center.X, top + size * 0.5f), new Vector2(size));
        UiRect? slots = alone && slotted ? Box(box.Left + 5f, picture.Bottom + 10f, 252f, 126f) : null;
        var caption = Box(box.Left, (slots?.Bottom ?? picture.Bottom) + 4f, LaneWidth, CaptionHeight - 2f);
        var pipe = MathF.Min(60f, size * 0.6f);
        // The glass runs in behind the picture, whose drawing leaves its box's edge empty
        var behind = size * 0.2f;
        var (from, to) = input
            ? (picture.Right - behind, stage.Center.X - MachineHalf)
            : (stage.Center.X + MachineHalf, picture.Left + behind);
        return new MachineLane(box, headed ? Box(box.Left, box.Top + 2f, LaneWidth, 28f) : null, picture, slots, caption,
            Box(from, picture.Center.Y - pipe * 0.5f, to - from, pipe));
    }

    /// <summary>The cell of slot <paramref name="index"/> in a chest of <paramref name="count"/> slots, as large as lets them
    /// all into <paramref name="slots"/>.</summary>
    public static UiRect Slot(UiRect slots, int index, int count)
    {
        var columns = 6;
        while (MathF.Ceiling(count / (float)columns) * slots.Size.X / columns > slots.Size.Y + 0.01f) columns++;
        var cell = slots.Size.X / columns;
        return Box(slots.Left + index % columns * cell, slots.Top + index / columns * cell, cell, cell);
    }

    private static UiRect Card(Vector2 canvas, float left, float width)
    {
        var content = Content(canvas);
        return Box(content.Left + left, content.Bottom - CardHeight, width, CardHeight);
    }

    public static UiRect SidesCard(Vector2 canvas) => Card(canvas, 0f, SidesWidth);

    public static UiRect RolesCard(Vector2 canvas) => Card(canvas, SidesWidth + Gap, RolesWidth);

    public static UiRect RecipeCard(Vector2 canvas) =>
        Card(canvas, SidesWidth + RolesWidth + 2f * Gap, Content(canvas).Size.X - SidesWidth - RolesWidth - 2f * Gap);

    /// <summary>A card's heading line.</summary>
    public static UiRect CardHeading(UiRect card) => Box(card.Left + 12f, card.Top + 6f, card.Size.X - 24f, CardHead - 8f);

    // Cell index of a grid of columns by rows filling the card between top and bottom margins
    private static UiRect CardCell(UiRect card, float top, float bottom, int columns, int rows, int index)
    {
        const float pad = 12f;
        const float gap = 10f;
        var width = (card.Size.X - 2f * pad - (columns - 1) * gap) / columns;
        var height = (card.Size.Y - top - bottom - (rows - 1) * gap) / rows;
        return Box(card.Left + pad + index % columns * (width + gap), card.Top + top + index / columns * (height + gap), width, height);
    }

    /// <summary>Tile <paramref name="index"/> into <see cref="TileOrder"/>.</summary>
    public static UiRect SideTile(Vector2 canvas, int index) => CardCell(SidesCard(canvas), CardHead + 4f, 12f, 3, 2, index);

    /// <summary>The line under the picked side's name: what stands there.</summary>
    public static UiRect RolesNote(Vector2 canvas)
    {
        var card = RolesCard(canvas);
        return Box(card.Left + 12f, card.Top + CardHead, card.Size.X - 24f, 26f);
    }

    /// <summary>Role button <paramref name="index"/> into <see cref="RoleOrder"/>.</summary>
    public static UiRect RoleButton(Vector2 canvas, int index) => CardCell(RolesCard(canvas), CardHead + 34f, 48f, 2, 2, index);

    /// <summary>The line under the role buttons: what the picked role does.</summary>
    public static UiRect RoleHint(Vector2 canvas)
    {
        var card = RolesCard(canvas);
        return Box(card.Left + 12f, card.Bottom - 40f, card.Size.X - 24f, 30f);
    }

    /// <summary>Where the recipe's parts, arrow and result go.</summary>
    public static UiRect RecipeRow(Vector2 canvas)
    {
        var card = RecipeCard(canvas);
        return Box(card.Left + 12f, card.Top + CardHead + 4f, card.Size.X - 24f, card.Size.Y - CardHead - 78f);
    }

    /// <summary>CHANGE RECIPE; on the recipe grid it is BACK, beside CLOSE.</summary>
    public static UiRect RecipeButton(Vector2 canvas, bool grid)
    {
        if (grid)
        {
            var close = CloseButton(canvas);
            return Box(close.Left - 140f, close.Top, 130f, close.Size.Y);
        }
        var card = RecipeCard(canvas);
        return Box(card.Left + 12f, card.Bottom - 66f, card.Size.X - 24f, 54f);
    }

    /// <summary>The well the recipe grid lies in.</summary>
    public static UiRect RecipeWell(Vector2 canvas)
    {
        var content = Content(canvas);
        return Box(content.Left, content.Top + HeaderHeight, content.Size.X, content.Size.Y - HeaderHeight);
    }

    /// <summary>Cell <paramref name="index"/> of the grid of <paramref name="count"/> recipes: 0 is auto, 1 + i recipe i. The
    /// cells shrink until every one fits.</summary>
    public static UiRect RecipeCell(Vector2 canvas, int index, int count)
    {
        var well = RecipeWell(canvas).Inset(10f);
        var size = LargestCell;
        while (size > 20f && Columns(well, size) * (int)((well.Size.Y + RecipeGap) / (size + RecipeGap)) < count + 1) size -= 2f;
        var columns = Columns(well, size);
        return Box(well.Left + index % columns * (size + RecipeGap), well.Top + index / columns * (size + RecipeGap), size, size);
    }

    private static int Columns(UiRect well, float size) => (int)((well.Size.X + RecipeGap) / (size + RecipeGap));

    /// <summary>What <paramref name="point"/> lands on.</summary>
    public static MachineHit HitAt(Vector2 point, Vector2 canvas, MachineView view)
    {
        if (!Panel(canvas).Contains(point)) return new MachineHit(MachineHitKind.None);
        if (CloseButton(canvas).Contains(point)) return new MachineHit(MachineHitKind.Close);
        if (RecipeButton(canvas, view.RecipeMode).Contains(point)) return new MachineHit(MachineHitKind.Recipes);
        if (view.RecipeMode)
        {
            for (var index = 0; index <= view.Recipes.Count; index++)
                if (RecipeCell(canvas, index, view.Recipes.Count).Contains(point))
                    return new MachineHit(MachineHitKind.RecipeCell, Pick: index - 1);
            return new MachineHit(MachineHitKind.Panel);
        }
        for (var i = 0; i < TileOrder.Length; i++)
            if (SideTile(canvas, i).Contains(point)) return new MachineHit(MachineHitKind.Side, TileOrder[i]);
        for (var i = 0; i < RoleOrder.Length; i++)
            if (RoleButton(canvas, i).Contains(point)) return new MachineHit(MachineHitKind.Role, view.Selected, RoleOrder[i]);
        foreach (var input in new[] { true, false })
        {
            var lanes = view.Lanes(input);
            for (var i = 0; i < lanes.Count; i++)
                if (Lane(canvas, input, i, lanes.Count).Picture.Contains(point)) return new MachineHit(MachineHitKind.Side, lanes[i]);
        }
        return new MachineHit(MachineHitKind.Panel);
    }
}
