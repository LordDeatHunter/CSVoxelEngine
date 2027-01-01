using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.OrbTable;

/// <summary>
/// Where everything on the orb table's screen is, GL-free, in the texels of its table art (<c>arcana/orb_table/table.png</c>,
/// <see cref="TableArtLayout"/>): the gas tray on the left (the gases the pipes deliver first, the rest under them), the
/// cradle and the plate that names its gas at the top right, INFUSE and its line of text under them and the orb shelf (the
/// table's own orbs over the ones the player carries) at the bottom right.
/// </summary>
internal static class OrbTableLayout
{
    public const int ArtWidth = 448;
    public const int ArtHeight = 320;

    /// <summary>Gases in a row of the tray.</summary>
    public const int PickColumns = 6;

    /// <summary>Wells in a row of the orb shelf.</summary>
    public const int ShelfWells = 5;

    /// <summary>The filled orbs' kinds the shelf shows beside the empties.</summary>
    public const int FilledWells = ShelfWells - 1;

    /// <summary>The side of a well, in texels.</summary>
    public const float Cell = 34f;

    /// <summary>How far a gas's round well reaches with the ring that marks it, in texels: what answers to the pointer.</summary>
    public const int PickRadius = 16;

    private const float PickLeft = 15f;
    private const float PipedTop = 26f;
    private const float HeaderHeight = 16f;
    private const float RightLeft = 234f;
    private const float RightWidth = 206f;
    private const float PlateLeft = 344f;
    private const float PlateWidth = 90f;
    private const float ShelfLeft = 240f;
    private const float ShelfStep = 39f;
    private const float TableOrbsTop = 206f;
    private const float CarriedTop = 263f;
    private const float WellSize = 44f;

    private static readonly TableArtLayout Art = new(ArtWidth, ArtHeight);

    /// <inheritdoc cref="TableArtLayout.Scale"/>
    public static float Scale(Vector2 canvas) => Art.Scale(canvas);

    /// <inheritdoc cref="TableArtLayout.Table"/>
    public static UiRect Table(Vector2 canvas) => Art.Table(canvas);

    /// <inheritdoc cref="TableArtLayout.Close"/>
    public static UiRect Close(Vector2 canvas) => Art.Close(canvas);

    /// <summary>The gas tray's inner field, which every pick lies within.</summary>
    public static UiRect Tray(Vector2 canvas) => Art.Texels(canvas, 10f, 10f, 214f, 300f);

    /// <summary>The top left of the line over the gases the pipes deliver.</summary>
    public static Vector2 PipedHeader(Vector2 canvas) => Art.Point(canvas, PickLeft + 2f, PipedTop - 12f);

    /// <summary>The top left of the line over the rest.</summary>
    public static Vector2 RestHeader(Vector2 canvas, int piped) =>
        Art.Point(canvas, PickLeft + 2f, RestTop(piped) - 12f);

    /// <summary>The row that says so while the pipes deliver nothing.</summary>
    public static UiRect NothingPiped(Vector2 canvas) =>
        Art.Texels(canvas, PickLeft + 2f, PipedTop, PickColumns * Cell - 4f, Cell);

    // The delivered gases keep one row even when there are none, for the line that says so
    private static float RestTop(int piped) =>
        PipedTop + Math.Max(1, (piped + PickColumns - 1) / PickColumns) * Cell + HeaderHeight;

    /// <summary>The well of pick <paramref name="index"/>, the first <paramref name="piped"/> of them delivered.</summary>
    public static UiRect Pick(Vector2 canvas, int index, int piped)
    {
        var local = index < piped ? index : index - piped;
        var top = index < piped ? PipedTop : RestTop(piped);
        return Art.Texels(canvas, PickLeft + local % PickColumns * Cell, top + local / PickColumns * Cell, Cell, Cell);
    }

    /// <summary>Whether <paramref name="point"/> is on the round well of pick <paramref name="index"/>.</summary>
    public static bool IsOnPick(Vector2 point, Vector2 canvas, int index, int piped) =>
        Vector2.Distance(point, Pick(canvas, index, piped).Center) < PickRadius * Scale(canvas);

    /// <summary>The well of the cradle.</summary>
    public static UiRect Cradle(Vector2 canvas) => Art.Texels(canvas, 286f - WellSize * 0.5f, 60f - WellSize * 0.5f, WellSize, WellSize);

    /// <summary>The writing on the plate beside the cradle.</summary>
    public static UiRect Plate(Vector2 canvas) => Art.Texels(canvas, PlateLeft, 17f, PlateWidth, 60f);

    /// <summary>CLEAR, at the foot of the plate.</summary>
    public static UiRect Clear(Vector2 canvas) => Art.Texels(canvas, PlateLeft, 82f, PlateWidth, 20f);

    public static UiRect Infuse(Vector2 canvas) => Art.Texels(canvas, RightLeft + 3f, 119f, RightWidth - 6f, 26f);

    /// <summary>The line under INFUSE.</summary>
    public static UiRect Status(Vector2 canvas) => Art.Texels(canvas, RightLeft + 6f, 157f, RightWidth - 12f, 24f);

    /// <summary>The orb shelf, which its wells stand on.</summary>
    public static UiRect Shelf(Vector2 canvas) => Art.Texels(canvas, RightLeft, 188f, RightWidth, 124f);

    public static Vector2 TableOrbsHeader(Vector2 canvas) => Art.Point(canvas, ShelfLeft, TableOrbsTop - 13f);

    public static Vector2 CarriedHeader(Vector2 canvas) => Art.Point(canvas, ShelfLeft, CarriedTop - 13f);

    /// <summary>The table's empty orbs.</summary>
    public static UiRect Empties(Vector2 canvas) => Art.Texels(canvas, ShelfLeft, TableOrbsTop, Cell, Cell);

    /// <summary>Kind <paramref name="index"/> of the filled orbs waiting on the table.</summary>
    public static UiRect Filled(Vector2 canvas, int index) =>
        Art.Texels(canvas, ShelfLeft + (index + 1) * ShelfStep, TableOrbsTop, Cell, Cell);

    /// <summary>Kind <paramref name="index"/> of the orbs the player carries.</summary>
    public static UiRect Carried(Vector2 canvas, int index) =>
        Art.Texels(canvas, ShelfLeft + index * ShelfStep, CarriedTop, Cell, Cell);

    /// <summary>The line that says how a click, shift and ctrl move orbs.</summary>
    public static UiRect Hint(Vector2 canvas) => Art.Texels(canvas, ShelfLeft, 299f, RightWidth - 12f, 10f);

    /// <summary>What <paramref name="point"/> is over, for a tray of <paramref name="picks"/> gases (the first
    /// <paramref name="piped"/> delivered) and a shelf of <paramref name="filled"/> and <paramref name="carried"/> kinds.</summary>
    public static OrbTableHit HitAt(Vector2 point, Vector2 canvas, int picks, int piped, int filled, int carried)
    {
        if (Close(canvas).Contains(point)) return new OrbTableHit(OrbTableHitKind.Close);
        if (!Table(canvas).Contains(point)) return default;
        if (Cradle(canvas).Contains(point)) return new OrbTableHit(OrbTableHitKind.Cradle);
        if (Clear(canvas).Contains(point)) return new OrbTableHit(OrbTableHitKind.Clear);
        if (Infuse(canvas).Contains(point)) return new OrbTableHit(OrbTableHitKind.Infuse);
        if (Empties(canvas).Contains(point)) return new OrbTableHit(OrbTableHitKind.Empties);
        for (var i = 0; i < filled; i++)
            if (Filled(canvas, i).Contains(point)) return new OrbTableHit(OrbTableHitKind.Filled, i);
        for (var i = 0; i < carried; i++)
            if (Carried(canvas, i).Contains(point)) return new OrbTableHit(OrbTableHitKind.Carried, i);
        for (var i = 0; i < picks; i++)
            if (IsOnPick(point, canvas, i, piped)) return new OrbTableHit(OrbTableHitKind.Pick, i);
        return new OrbTableHit(OrbTableHitKind.Table);
    }
}
