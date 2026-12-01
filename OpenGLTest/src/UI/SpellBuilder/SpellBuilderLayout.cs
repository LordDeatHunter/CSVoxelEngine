using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.SpellBuilder;

/// <summary>
/// GL-free geometry of the spell workbench in canvas units (see <see cref="UiCanvas"/>): a fixed-size panel
/// centered on the canvas. On the left the rune shelves (<see cref="SpellBuilderCatalog.Shelves"/>, each a
/// caption over two columns of tiles); in the middle the spell circle with the stage chips above it and the
/// held reagents below; on the right the staff slots, the spell read out, its numbers and the CLEAR and BIND
/// buttons. The circle holds the element in its middle, the form on top of the inner ring, the on-hit rune at
/// its bottom, the modifiers at its sides, and the reagents on the outer ring. Every method takes the canvas
/// size, so the draw and the pointer handling read one definition.
/// </summary>
public static class SpellBuilderLayout
{
    public const float PanelWidth = 1300f;
    public const float PanelHeight = 660f;
    public const float Pad = 20f;
    public const float TitleHeight = 46f;

    public const float ShelfWidth = 300f;
    public const float ShelfHeaderHeight = 26f;
    public const float ShelfTileHeight = 30f;
    public const float ShelfTileGap = 4f;
    public const float ShelfGap = 10f;

    /// <summary>How many tiles one shelf shows at once, two a row; a shelf with more scrolls by rows.</summary>
    public const int TilesPerShelf = 6;

    /// <summary>Tiles a shelf row holds.</summary>
    public const int TilesPerRow = 2;

    /// <summary>The rows a shelf shows at once.</summary>
    public const int ShelfRows = (TilesPerShelf + TilesPerRow - 1) / TilesPerRow;

    /// <summary>Side of the colored dot at a shelf tile's left, and the room it keeps before the name.</summary>
    public const float TileDot = 14f;
    private const float TileDotInset = 15f;
    private const float TileNameInset = 28f;

    public const float SideWidth = 380f;
    public const float SlotHeight = 36f;
    public const float SlotGap = 6f;
    public const float ButtonWidth = 146f;
    public const float ButtonHeight = 44f;

    public const float InnerRadius = 112f;
    public const float OuterRadius = 188f;
    public const float ElementSocket = 78f;
    public const float RuneSocket = 62f;
    public const float ReagentSocket = 50f;

    /// <summary>How far past the outer ring a drop still lands on the circle.</summary>
    public const float DropMargin = 34f;

    /// <summary>The most modifiers the circle has sockets for.</summary>
    public const int ModifierSockets = 4;

    public const float StageChipWidth = 54f;
    public const float StageChipHeight = 30f;
    public const float ReagentTile = 50f;
    public const float ReagentTileGap = 8f;

    /// <summary>The most held reagents the strip under the circle shows.</summary>
    public const int MaxReagentTiles = 8;

    // The inner ring's modifier sockets, in degrees clockwise from the right (screen y runs down)
    private static readonly float[] ModifierAngles = [205f, 335f, 155f, 25f];

    private static float Left(Vector2 canvas) => canvas.X * 0.5f - PanelWidth * 0.5f;
    private static float Top(Vector2 canvas) => canvas.Y * 0.5f - PanelHeight * 0.5f;
    private static float Right(Vector2 canvas) => Left(canvas) + PanelWidth;
    private static float Bottom(Vector2 canvas) => Top(canvas) + PanelHeight;

    /// <summary>The whole panel.</summary>
    public static UiRect PanelRect(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight));

    /// <summary>Top-left corner of the title text.</summary>
    public static Vector2 TitleOrigin(Vector2 canvas) => new(Left(canvas) + Pad, Top(canvas) + Pad);

    private static float BodyTop(Vector2 canvas) => Top(canvas) + Pad + TitleHeight;

    // ---- the rune shelves --------------------------------------------------------------

    private static float ShelfHeight =>
        ShelfHeaderHeight + (TilesPerShelf + 1) / 2 * (ShelfTileHeight + ShelfTileGap) + ShelfGap;

    private static float ShelfTop(int shelf, Vector2 canvas) => BodyTop(canvas) + shelf * ShelfHeight;

    /// <summary>Top-left corner of the caption of shelf <paramref name="shelf"/>.</summary>
    public static Vector2 ShelfHeaderOrigin(int shelf, Vector2 canvas) => new(Left(canvas) + Pad, ShelfTop(shelf, canvas));

    /// <summary>The tile in visible place <paramref name="index"/> (0 to <see cref="TilesPerShelf"/>) of shelf
    /// <paramref name="shelf"/>, two a row; which part it shows depends on the shelf's scroll.</summary>
    public static UiRect ShelfTileRect(int shelf, int index, Vector2 canvas)
    {
        var width = (ShelfWidth - ShelfTileGap) * 0.5f;
        return UiRect.FromTopLeft(
            new Vector2(Left(canvas) + Pad + index % TilesPerRow * (width + ShelfTileGap),
                ShelfTilesTop(shelf, canvas) + index / TilesPerRow * ShelfRowHeight),
            new Vector2(width, ShelfTileHeight));
    }

    private static float ShelfTilesTop(int shelf, Vector2 canvas) => ShelfTop(shelf, canvas) + ShelfHeaderHeight;

    /// <summary>The pitch of one shelf row (a tile and the gap under it), what one wheel notch scrolls a shelf by.</summary>
    public const float ShelfRowHeight = ShelfTileHeight + ShelfTileGap;

    /// <summary>The area shelf <paramref name="shelf"/>'s visible tiles fill (the wheel scrolls the shelf there).</summary>
    public static UiRect ShelfBody(int shelf, Vector2 canvas) =>
        UiRect.FromTopLeft(new Vector2(Left(canvas) + Pad, ShelfTilesTop(shelf, canvas)),
            new Vector2(ShelfWidth, ShelfRows * ShelfRowHeight - ShelfTileGap));

    /// <summary>The thin scrollbar track in the gap right of shelf <paramref name="shelf"/>.</summary>
    public static UiRect ShelfTrack(int shelf, Vector2 canvas)
    {
        var body = ShelfBody(shelf, canvas);
        return UiRect.FromTopLeft(new Vector2(body.Right + (Pad - UiConfig.ScrollbarWidth) * 0.5f, body.Top),
            new Vector2(UiConfig.ScrollbarWidth, body.Size.Y));
    }

    /// <summary>The shelf whose tiles (or track) are under <paramref name="point"/>, if any.</summary>
    public static int? ShelfAt(Vector2 point, Vector2 canvas)
    {
        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        {
            var body = ShelfBody(shelf, canvas);
            if (body.Contains(point) || ShelfTrack(shelf, canvas).Contains(point)) return shelf;
        }
        return null;
    }

    /// <summary>The furthest row a shelf of <paramref name="tiles"/> tiles scrolls to (0 when they all fit).</summary>
    public static int MaxShelfRow(int tiles) =>
        Math.Max(0, (tiles + TilesPerRow - 1) / TilesPerRow - ShelfRows);

    /// <summary>The first tile shown with the shelf scrolled to row <paramref name="firstRow"/>.</summary>
    public static int FirstShelfTile(int firstRow) => firstRow * TilesPerRow;

    /// <summary>Center of the colored dot at the left of a shelf tile.</summary>
    public static Vector2 TileDotCenter(UiRect tile) => new(tile.Left + TileDotInset, tile.Center.Y);

    /// <summary>Left edge of a shelf tile's name, past its dot.</summary>
    public static float TileNameLeft(UiRect tile) => tile.Left + TileNameInset;

    /// <summary>The width a shelf tile's name may use.</summary>
    public static float TileNameWidth(UiRect tile) => MathF.Max(0f, tile.Right - UiTheme.Space.Xs - TileNameLeft(tile));

    // ---- the spell circle ----------------------------------------------------------------

    private static float MiddleLeft(Vector2 canvas) => Left(canvas) + Pad + ShelfWidth + Pad;
    private static float MiddleRight(Vector2 canvas) => Right(canvas) - Pad - SideWidth - Pad;

    /// <summary>The center of the spell circle.</summary>
    public static Vector2 CircleCenter(Vector2 canvas) =>
        new((MiddleLeft(canvas) + MiddleRight(canvas)) * 0.5f, BodyTop(canvas) + StageChipHeight + 14f + OuterRadius + ReagentSocket * 0.5f);

    /// <summary>Whether <paramref name="point"/> is on the circle: within <see cref="DropMargin"/> of its outer ring.</summary>
    public static bool OnCircle(Vector2 point, Vector2 canvas) =>
        Vector2.Distance(point, CircleCenter(canvas)) <= OuterRadius + DropMargin;

    /// <summary>
    /// The center of socket <paramref name="index"/> of <paramref name="kind"/>; <paramref name="reagentSockets"/>
    /// is how many reagent sockets the staff gives the outer ring, spread over its top.
    /// </summary>
    public static Vector2 SocketCenter(SpellSocketKind kind, int index, int reagentSockets, Vector2 canvas)
    {
        var center = CircleCenter(canvas);
        return kind switch
        {
            SpellSocketKind.Element => center,
            SpellSocketKind.Shape => center + OnRing(270f, InnerRadius),
            SpellSocketKind.Trigger => center + OnRing(90f, InnerRadius),
            SpellSocketKind.Modifier => center + OnRing(ModifierAngles[Math.Clamp(index, 0, ModifierSockets - 1)], InnerRadius),
            _ => center + OnRing(270f + (index - (reagentSockets - 1) * 0.5f) * 34f, OuterRadius),
        };
    }

    /// <summary>The diameter of a socket of <paramref name="kind"/>.</summary>
    public static float SocketSize(SpellSocketKind kind) => kind switch
    {
        SpellSocketKind.Element => ElementSocket,
        SpellSocketKind.Reagent => ReagentSocket,
        _ => RuneSocket,
    };

    /// <summary>How many sockets of <paramref name="kind"/> the circle draws for a staff with <paramref name="reagentSockets"/>.</summary>
    public static int SocketCount(SpellSocketKind kind, int reagentSockets) => kind switch
    {
        SpellSocketKind.Modifier => ModifierSockets,
        SpellSocketKind.Reagent => reagentSockets,
        _ => 1,
    };

    private static Vector2 OnRing(float degrees, float radius)
    {
        var radians = degrees * MathF.PI / 180f;
        return new Vector2(MathF.Cos(radians), MathF.Sin(radians)) * radius;
    }

    /// <summary>Chip <paramref name="index"/> of <paramref name="count"/> stage chips, centered over the circle.</summary>
    public static UiRect StageChipRect(int index, int count, Vector2 canvas)
    {
        var total = count * StageChipWidth + (count - 1) * SlotGap;
        var left = CircleCenter(canvas).X - total * 0.5f;
        return UiRect.FromTopLeft(new Vector2(left + index * (StageChipWidth + SlotGap), BodyTop(canvas)),
            new Vector2(StageChipWidth, StageChipHeight));
    }

    private static float ReagentsTop(Vector2 canvas) => Bottom(canvas) - Pad - ReagentTile;

    /// <summary>Top-left corner of the caption over the held reagents.</summary>
    public static Vector2 ReagentsLabelOrigin(Vector2 canvas) => new(MiddleLeft(canvas), ReagentsTop(canvas) - 28f);

    /// <summary>Tile <paramref name="index"/> of the held reagents, left to right under the circle.</summary>
    public static UiRect ReagentTileRect(int index, Vector2 canvas) => UiRect.FromTopLeft(
        new Vector2(MiddleLeft(canvas) + index * (ReagentTile + ReagentTileGap), ReagentsTop(canvas)),
        new Vector2(ReagentTile));

    // ---- the side: slots, the spell read out, the buttons -----------------------------------

    private static float SideLeft(Vector2 canvas) => Right(canvas) - Pad - SideWidth;

    /// <summary>The button of staff slot <paramref name="slot"/> in a row of <paramref name="slotCount"/>.</summary>
    public static UiRect SlotRect(int slot, int slotCount, Vector2 canvas)
    {
        var n = Math.Max(1, slotCount);
        var width = MathF.Min(64f, (SideWidth - SlotGap * (n - 1)) / n);
        return UiRect.FromTopLeft(new Vector2(SideLeft(canvas) + slot * (width + SlotGap), BodyTop(canvas)),
            new Vector2(width, SlotHeight));
    }

    /// <summary>Top-left corner of the spell's sentence, under the slots; it wraps to <see cref="SideWidth"/>.</summary>
    public static Vector2 DescriptionOrigin(Vector2 canvas) => new(SideLeft(canvas), BodyTop(canvas) + SlotHeight + 18f);

    /// <summary>The most lines the spell's sentence takes before the numbers.</summary>
    public const int DescriptionLines = 7;

    /// <summary>Top-left corner of the numbers (cost, fizzle, factors, the verdict, what a bind spends).</summary>
    public static Vector2 StatsOrigin(Vector2 canvas) => DescriptionOrigin(canvas) + new Vector2(0f, DescriptionLines * 24f + 10f);

    /// <summary>Top-left corner of the lines that explain the rune under the pointer, over the buttons.</summary>
    public static Vector2 HintOrigin(Vector2 canvas) =>
        new(SideLeft(canvas), Bottom(canvas) - Pad - ButtonHeight - 12f - HintLines * 24f);

    /// <summary>The most lines the rune under the pointer is explained in.</summary>
    public const int HintLines = 3;

    /// <summary>The BIND button, in the panel's bottom-right corner.</summary>
    public static UiRect BindRect(Vector2 canvas) => new(
        new Vector2(Right(canvas) - Pad - ButtonWidth * 0.5f, Bottom(canvas) - Pad - ButtonHeight * 0.5f),
        new Vector2(ButtonWidth, ButtonHeight));

    /// <summary>The CLEAR button, left of BIND.</summary>
    public static UiRect ClearRect(Vector2 canvas)
    {
        var bind = BindRect(canvas);
        return new UiRect(bind.Center - new Vector2(ButtonWidth + 14f, 0f), bind.Size);
    }

    /// <summary>
    /// What <paramref name="point"/> lands on. A shelf shows <see cref="TilesPerShelf"/> of its
    /// <c>tilesInShelf(shelf)</c> known tiles from row <c>shelfFirstRow(shelf)</c> on (row 0 without it), and a hit
    /// names the tile's index in the whole shelf; a staff with <paramref name="slotCount"/> slots shows that
    /// many slot buttons and <paramref name="reagentSockets"/> reagent sockets; <paramref name="stageCount"/>
    /// chips show when the spell has more than one stage; <paramref name="reagentTiles"/> held reagents are listed.
    /// A point on the circle that is on no socket is <see cref="SpellBuilderHitKind.Circle"/>.
    /// </summary>
    public static SpellBuilderHit HitAt(Vector2 point, Vector2 canvas, Func<int, int> tilesInShelf, int slotCount,
        int stageCount, int reagentTiles, int reagentSockets, Func<int, int>? shelfFirstRow = null)
    {
        if (!PanelRect(canvas).Contains(point)) return new SpellBuilderHit(SpellBuilderHitKind.None);

        for (var slot = 0; slot < slotCount; slot++)
            if (SlotRect(slot, slotCount, canvas).Contains(point)) return new SpellBuilderHit(SpellBuilderHitKind.Slot, Index: slot);
        if (BindRect(canvas).Contains(point)) return new SpellBuilderHit(SpellBuilderHitKind.Bind);
        if (ClearRect(canvas).Contains(point)) return new SpellBuilderHit(SpellBuilderHitKind.Clear);

        for (var shelf = 0; shelf < SpellBuilderCatalog.Shelves.Length; shelf++)
        {
            var first = FirstShelfTile(shelfFirstRow?.Invoke(shelf) ?? 0);
            var tiles = Math.Min(tilesInShelf(shelf) - first, TilesPerShelf);
            for (var index = 0; index < tiles; index++)
                if (ShelfTileRect(shelf, index, canvas).Contains(point))
                    return new SpellBuilderHit(SpellBuilderHitKind.Part, shelf, first + index);
        }

        if (stageCount > 1)
            for (var stage = 0; stage < stageCount; stage++)
                if (StageChipRect(stage, stageCount, canvas).Contains(point))
                    return new SpellBuilderHit(SpellBuilderHitKind.Stage, Index: stage);
        for (var tile = 0; tile < Math.Min(reagentTiles, MaxReagentTiles); tile++)
            if (ReagentTileRect(tile, canvas).Contains(point)) return new SpellBuilderHit(SpellBuilderHitKind.Reagent, Index: tile);

        foreach (var kind in Enum.GetValues<SpellSocketKind>())
        {
            var radius = SocketSize(kind) * 0.5f;
            for (var index = 0; index < SocketCount(kind, reagentSockets); index++)
                if (Vector2.Distance(point, SocketCenter(kind, index, reagentSockets, canvas)) <= radius)
                    return new SpellBuilderHit(SpellBuilderHitKind.Socket, (int)kind, index);
        }
        return new SpellBuilderHit(OnCircle(point, canvas) ? SpellBuilderHitKind.Circle : SpellBuilderHitKind.Panel);
    }
}
