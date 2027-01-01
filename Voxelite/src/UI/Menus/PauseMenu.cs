using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Rendering.Overlays.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>Which pause-menu page is showing. Closed means the game runs normally.</summary>
public enum PauseMenuPage
{
    Closed,
    Main,
    Settings,
}

/// <summary>What a click on the pause menu landed on.</summary>
public enum PauseMenuHit
{
    None,
    Resume,
    Settings,
    Exit,
    Back,
}

/// <summary>
/// Selection state of the ESC pause menu. Owned by <see cref="Program"/>;
/// <see cref="MenuRenderer"/> only reads it. While open the game keeps rendering
/// behind a dim overlay but stops simulating (see GameplayInput.Update).
/// </summary>
public sealed class PauseMenuView
{
    public PauseMenuPage Page { get; set; } = PauseMenuPage.Closed;

    public bool IsOpen => Page != PauseMenuPage.Closed;

    /// <summary>While this game hosts the world, where others join (and the UPnP state, when asked for), one line
    /// each under the buttons; empty otherwise. The third button then reads CLOSE SERVER.</summary>
    public List<string> HostLines { get; } = [];

    public bool IsHosting => HostLines.Count > 0;
}

/// <summary>
/// Pure screen layout of the pause menu: button rectangles and click hit-testing
/// with no GL dependency, so headless tests can cover the click targets the
/// renderer draws. Origin is top-left, Y down, in pixels.
/// </summary>
public static class PauseMenuLayout
{
    public const float ButtonWidth = 320f;
    public const float ButtonHeight = 56f;
    public const float ButtonGap = 16f;

    public static Vector2 ButtonSize => new(ButtonWidth, ButtonHeight);

    /// <summary>The main page's button labels, top to bottom; the third reads <see cref="CloseServerLabel"/> while
    /// this game hosts the world.</summary>
    public static readonly string[] Labels = ["RESUME", "SETTINGS", "SAVE & QUIT"];

    public const string CloseServerLabel = "CLOSE SERVER";

    /// <summary>The main page's card: the title, the buttons and, while hosting, <paramref name="statusLines"/> lines
    /// of where others join.</summary>
    public static UiRect Card(Vector2 screenSize, int statusLines)
    {
        const float margin = 32f;
        var top = TitleTop(screenSize, PauseMenuPage.Main) - margin;
        var bottom = statusLines > 0
            ? StatusTop(screenSize, statusLines - 1) + StatusLineHeight + margin * 0.5f
            : MainButtonCenter(screenSize, 2).Y + ButtonHeight * 0.5f + margin;
        return UiRect.FromTopLeft(new Vector2(screenSize.X * 0.5f - CardWidth * 0.5f, top),
            new Vector2(CardWidth, bottom - top));
    }

    /// <summary>The main page card's width: the buttons with room either side for a host line.</summary>
    public const float CardWidth = 560f;

    /// <summary>The step between two status lines under the buttons.</summary>
    public const float StatusLineHeight = 30f;

    /// <summary>Center of the Resume/Settings/Exit button on the main page.</summary>
    public static Vector2 MainButtonCenter(Vector2 screenSize, int index)
    {
        var totalHeight = 3 * ButtonHeight + 2 * ButtonGap;
        var top = screenSize.Y * 0.5f - totalHeight * 0.5f + ButtonHeight * 0.5f;
        return new Vector2(screenSize.X * 0.5f, top + index * (ButtonHeight + ButtonGap));
    }

    /// <summary>Center of the Back button on the settings page (the settings layout's own).</summary>
    public static Vector2 BackButtonCenter(Vector2 screenSize) => SettingsLayout.BackCenter(screenSize);

    /// <summary>Top edge (Y) of the main page's status line <paramref name="line"/> (the hosting address), under
    /// the buttons.</summary>
    public static float StatusTop(Vector2 screenSize, int line) =>
        MainButtonCenter(screenSize, 2).Y + ButtonHeight * 0.5f + 32f + line * StatusLineHeight;

    /// <summary>Top edge (Y) of the page title text.</summary>
    public static float TitleTop(Vector2 screenSize, PauseMenuPage page) =>
        page == PauseMenuPage.Settings
            ? screenSize.Y * 0.5f - 120f
            : screenSize.Y * 0.5f - (3 * ButtonHeight + 2 * ButtonGap) * 0.5f - 80f;

    public static PauseMenuHit HitAt(Vector2 point, Vector2 screenSize, PauseMenuPage page)
    {
        if (page == PauseMenuPage.Main)
        {
            for (var i = 0; i < 3; i++)
            {
                if (InBox(point, MainButtonCenter(screenSize, i), ButtonSize))
                    return (PauseMenuHit)((int)PauseMenuHit.Resume + i);
            }
            return PauseMenuHit.None;
        }

        if (page == PauseMenuPage.Settings && InBox(point, BackButtonCenter(screenSize), ButtonSize))
            return PauseMenuHit.Back;

        return PauseMenuHit.None;
    }

    private static bool InBox(Vector2 point, Vector2 center, Vector2 size) =>
        float.Abs(point.X - center.X) <= size.X * 0.5f
        && float.Abs(point.Y - center.Y) <= size.Y * 0.5f;
}
