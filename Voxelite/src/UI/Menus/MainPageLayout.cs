using System;
using System.Numerics;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The main page's geometry in canvas units, GL-free: the title's frame at the top left, a stem running down from it and
/// a plate on a branch for each of <see cref="MainMenuLayout.Labels.Main"/>, START the largest. The rest of the screen is
/// left to the last world's picture. <see cref="Pour"/> says how far the metal has run toward a lit entry.
/// </summary>
public static class MainPageLayout
{
    // The page at the reference size; a larger canvas moves it in from the corner a little, by whole art pixels
    private static readonly Vector2 Margin = new(72f, 56f);
    private static readonly Vector2 SpareShare = new(0.1f, 0.3f);
    private static readonly Vector2 TitleFrameSize = new(1336f, 176f);

    // Each entry's plate, top to bottom
    private static readonly Vector2[] PlateSizes =
        [new(640f, 124f), new(560f, 92f), new(500f, 92f), new(460f, 92f), new(300f, 92f)];

    private const float PlateGap = 24f;
    private const float PlatesTop = 248f;
    private const float PlatesLeft = 258f;
    private const float StemLeft = 136f;
    private const float StemWidth = 36f;
    private const float BranchHeight = 40f;
    private const float JointSize = 32f;
    // How far the bars run on under what covers their ends: the title's frame, the stem, a plate
    private const float Tuck = 8f;

    /// <summary>The width of the running metal.</summary>
    public const float PourWidth = 20f;

    /// <summary>How many entries the page has.</summary>
    public static int Count => PlateSizes.Length;

    /// <summary>Where an entry's name starts and its icon's middle, from its plate's left edge.</summary>
    public const float LabelInset = 128f;
    public const float IconInset = 70f;

    /// <summary>The cap height of an entry's name: a pixel of the display font, a sixth of it, is then
    /// two of the look's art pixels, and three on START.</summary>
    public static float LabelHeight(int entry) => entry == 0 ? 36f : 24f;

    /// <summary>The side of an entry's icon. EXIT's is a door, a block that fills only part of its square.</summary>
    public static float IconSize(int entry) => entry == 0 ? 96f : entry == Count - 1 ? 104f : 64f;

    /// <summary>The panel the title's frame goes around.</summary>
    public static UiRect Title(Vector2 screen) => UiRect.FromTopLeft(Origin(screen), TitleFrameSize);

    /// <summary>Entry <paramref name="entry"/>'s plate, which is also what a click on it hits.</summary>
    public static UiRect Plate(Vector2 screen, int entry)
    {
        var top = PlatesTop;
        for (var i = 0; i < entry; i++)
            top += PlateSizes[i].Y + PlateGap;
        return UiRect.FromTopLeft(Origin(screen) + new Vector2(PlatesLeft, top), PlateSizes[entry]);
    }

    /// <summary>The entry whose plate <paramref name="point"/> is on, or null.</summary>
    public static int? EntryAt(Vector2 point, Vector2 screen)
    {
        for (var i = 0; i < Count; i++)
            if (Plate(screen, i).Contains(point))
                return i;
        return null;
    }

    /// <summary>The upright bar from under the title's frame to just past the last branch.</summary>
    public static UiRect Stem(Vector2 screen)
    {
        var top = Title(screen).Bottom - Tuck;
        var bottom = Plate(screen, Count - 1).Center.Y + StemWidth;
        return UiRect.FromTopLeft(new Vector2(StemX(screen) - StemWidth * 0.5f, top), new Vector2(StemWidth, bottom - top));
    }

    /// <summary>The bar from the stem to an entry's plate; its ends lie under both.</summary>
    public static UiRect Branch(Vector2 screen, int entry)
    {
        var plate = Plate(screen, entry);
        var left = StemX(screen) + Tuck;
        return UiRect.FromTopLeft(new Vector2(left, plate.Center.Y - BranchHeight * 0.5f),
            new Vector2(plate.Left + Tuck - left, BranchHeight));
    }

    /// <summary>The boss where an entry's branch leaves the stem.</summary>
    public static UiRect Joint(Vector2 screen, int entry) =>
        new(new Vector2(StemX(screen), Plate(screen, entry).Center.Y), new Vector2(JointSize));

    /// <summary>
    /// The metal on its way to <paramref name="entry"/>, <paramref name="share"/> (0..1) of the way there: down the stem to
    /// the branch, then along it to the plate. Either part is empty (zero size) until the metal reaches it, and both grow by
    /// whole art pixels.
    /// </summary>
    public static (UiRect Stem, UiRect Branch) Pour(Vector2 screen, int entry, float share)
    {
        const float half = PourWidth * 0.5f;
        var x = StemX(screen);
        var plate = Plate(screen, entry);
        // It shows from under the title's frame on
        var top = Title(screen).Bottom + SkinSheet.FrameOutset - Tuck;
        var down = plate.Center.Y - top;
        var left = x + half - Bevel.PixelSize;
        var along = plate.Left + Tuck - left;
        var run = Math.Clamp(share, 0f, 1f) * (down + along);

        var stem = run <= 0f ? 0f : Whole(MathF.Min(run, down)) + half;
        var branch = Whole(MathF.Max(0f, run - down));
        return (UiRect.FromTopLeft(new Vector2(x - half, top), new Vector2(PourWidth, stem)),
            UiRect.FromTopLeft(new Vector2(left, plate.Center.Y - half), new Vector2(branch, PourWidth)));
    }

    private static float StemX(Vector2 screen) => Origin(screen).X + StemLeft;

    private static Vector2 Origin(Vector2 screen)
    {
        var spare = Vector2.Max(screen - UiCanvas.ReferenceSize, Vector2.Zero) * SpareShare;
        return Margin + new Vector2(Whole(spare.X), Whole(spare.Y));
    }

    private static float Whole(float length) => MathF.Round(length / Bevel.PixelSize) * Bevel.PixelSize;
}
