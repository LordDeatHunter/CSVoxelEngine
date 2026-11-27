using System;
using System.Numerics;
using VoxelEngine.Rendering.Overlays;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Pure screen layout of the main menu in canvas units (see <see cref="UiCanvas"/>; origin
/// top-left, Y down): button, list-row, field and popup rectangles plus click hit-testing, with
/// no GL dependency. <see cref="MenuRenderer"/>'s drawing and <see cref="HitAt"/> both read these
/// methods, so what is drawn and what is clicked cannot drift apart (the DrawPauseMenu rule).
/// The main page reuses <see cref="PauseMenuLayout"/>'s three-button stack.
/// </summary>
public static class MainMenuLayout
{
    /// <summary>
    /// A world row's second line: the seed and when the world was last played, so two saves are
    /// told apart at a glance. A world with no play time yet (a fresh save) says so.
    /// </summary>
    public static string WorldDetailText(int seed, long lastPlayedUnixMs) =>
        lastPlayedUnixMs <= 0
            ? $"seed {seed}   never played"
            : $"seed {seed}   played {DateTimeOffset.FromUnixTimeMilliseconds(lastPlayedUnixMs).ToLocalTime():yyyy-MM-dd HH:mm}";

    // --- Worlds page ---
    public const float RowHeight = 64f;
    public const float PanelWidth = 960f;
    public const float PanelTop = 140f;
    public const float ListBottomMargin = 160f;
    public const float RowPad = 12f;
    public const float RowButtonWidth = 120f;
    public const float RowButtonHeight = 44f;
    public const float RowButtonGap = 12f;

    /// <summary>Rows one mouse-wheel notch scrolls the worlds list.</summary>
    public const float WheelStepRows = 3f;

    public const float TitleTopY = 64f;

    private const float BottomButtonGap = 32f;

    public static float PanelLeft(Vector2 screenSize) => (screenSize.X - PanelWidth) * 0.5f;

    // --- Main page: a four-button stack (START, MULTIPLAYER, SETTINGS, EXIT). The pause menu keeps
    // PauseMenuLayout's three-button stack, so the two pages no longer share a layout. ---
    public static Vector2 MainButtonCenter(Vector2 screenSize, int index)
    {
        const int count = 4;
        var total = count * PauseMenuLayout.ButtonHeight + (count - 1) * PauseMenuLayout.ButtonGap;
        var top = screenSize.Y * 0.5f - total * 0.5f + PauseMenuLayout.ButtonHeight * 0.5f;
        return new Vector2(screenSize.X * 0.5f,
            top + index * (PauseMenuLayout.ButtonHeight + PauseMenuLayout.ButtonGap));
    }

    public static float MainTitleTop(Vector2 screenSize)
    {
        const int count = 4;
        var total = count * PauseMenuLayout.ButtonHeight + (count - 1) * PauseMenuLayout.ButtonGap;
        return screenSize.Y * 0.5f - total * 0.5f - 80f;
    }

    public static float ListTop() => PanelTop;

    public static float ListHeight(Vector2 screenSize) => screenSize.Y - PanelTop - ListBottomMargin;

    public static float ContentHeight(int rowCount) => rowCount * RowHeight;

    public static float ClampedOffset(float offset, int rowCount, Vector2 screenSize) =>
        ScrollList.Clamp(offset, ContentHeight(rowCount), ListHeight(screenSize));

    public static (int First, int EndExclusive) VisibleRows(float offset, int rowCount, Vector2 screenSize) =>
        ScrollList.VisibleRange(offset, RowHeight, rowCount, ListHeight(screenSize));

    public static float RowTop(int row, float offset) =>
        ListTop() + ScrollList.RowTop(row, offset, RowHeight);

    public static Vector2 RowButtonSize => new(RowButtonWidth, RowButtonHeight);

    /// <summary>
    /// Center of a row's button: <paramref name="which"/> 0 = PLAY, 1 = EDIT, 2 = DELETE, right
    /// aligned inside the row.
    /// </summary>
    public static Vector2 RowButtonCenter(Vector2 screenSize, int row, float offset, int which) =>
        RowButtonCenter(screenSize, row, offset, which, 3);

    /// <summary>
    /// Center of a row's button for a row of <paramref name="buttonCount"/> right-aligned buttons
    /// (the server rows use two: CONNECT, DELETE).
    /// </summary>
    public static Vector2 RowButtonCenter(Vector2 screenSize, int row, float offset, int which, int buttonCount)
    {
        var x = PanelLeft(screenSize) + PanelWidth - RowPad
                - (buttonCount - 1 - which) * (RowButtonWidth + RowButtonGap) - RowButtonWidth * 0.5f;
        return new Vector2(x, RowTop(row, offset) + RowHeight * 0.5f);
    }

    /// <summary>Left edge of a row's name and seed lines.</summary>
    public static float NameLeft(Vector2 screenSize) => PanelLeft(screenSize) + RowPad;

    /// <summary>
    /// Widest a row's name line may be (the FitText bound): the panel minus the pads and the
    /// three buttons with their gaps, so a long name never runs under PLAY.
    /// </summary>
    public static float NameMaxWidth() =>
        PanelWidth - 3f * RowPad - 3f * RowButtonWidth - 2f * RowButtonGap;

    /// <summary>The list row under <paramref name="point"/>, or null outside the panel or past the last row.</summary>
    public static int? RowAt(Vector2 point, Vector2 screenSize, float offset, int rowCount)
    {
        var left = PanelLeft(screenSize);
        if (point.X < left || point.X > left + PanelWidth) return null;
        return ScrollList.RowAt(point.Y - ListTop(), offset, RowHeight, rowCount, ListHeight(screenSize));
    }

    /// <summary>Whether <paramref name="point"/> is over the worlds list's viewport (the wheel target).</summary>
    public static bool IsOverList(Vector2 point, Vector2 screenSize)
    {
        var left = PanelLeft(screenSize);
        var top = ListTop();
        return point.X >= left && point.X <= left + PanelWidth
            && point.Y >= top && point.Y < top + ListHeight(screenSize);
    }

    /// <summary>
    /// Center of one of the two bottom buttons (0 left of center, 1 right): CREATE / BACK on the
    /// worlds and create pages, SAVE / BACK on the edit page.
    /// </summary>
    public static Vector2 BottomButtonCenter(Vector2 screenSize, int index)
    {
        var dx = (PauseMenuLayout.ButtonWidth + BottomButtonGap) * 0.5f;
        return new Vector2(screenSize.X * 0.5f + (index == 0 ? -dx : dx),
            screenSize.Y - ListBottomMargin * 0.5f);
    }

    // Four bottom slots spanning the panel exactly: 4 x 210 + 3 x 40 = PanelWidth
    private const float QuadSlotWidth = 210f;
    private const float QuadSlotGap = 40f;

    /// <summary>
    /// Center of one of four bottom slots (0..3 left to right) spanning the panel: ADD SERVER / DIRECT CONNECT /
    /// HOST / BACK on the multiplayer page; the port, UPnP, NEW WORLD and BACK on the host page.
    /// </summary>
    public static Vector2 QuadButtonCenter(Vector2 screenSize, int index) =>
        new(PanelLeft(screenSize) + QuadSlotWidth * 0.5f + index * (QuadSlotWidth + QuadSlotGap),
            screenSize.Y - ListBottomMargin * 0.5f);

    public static Vector2 QuadButtonSize => new(QuadSlotWidth, PauseMenuLayout.ButtonHeight);

    /// <summary>The host page's port field: the right part of the first bottom slot, its PORT label on the left.</summary>
    public static Vector2 PortFieldSize => new(120f, PauseMenuLayout.ButtonHeight);

    public static Vector2 PortFieldCenter(Vector2 screenSize)
    {
        var slot = QuadButtonCenter(screenSize, 0);
        return new Vector2(slot.X + QuadSlotWidth * 0.5f - PortFieldSize.X * 0.5f, slot.Y);
    }

    /// <summary>Left edge of the host page's PORT label, at the start of the first bottom slot.</summary>
    public static float PortLabelLeft(Vector2 screenSize) => QuadButtonCenter(screenSize, 0).X - QuadSlotWidth * 0.5f;

    // --- Multiplayer page: the NAME label, the player-name field and its SAVE button, left of the centered title ---
    public static Vector2 PlayerNameFieldSize => new(152f, 44f);

    public static Vector2 PlayerNameSaveSize => new(80f, 44f);

    private const float PlayerNameLabelWidth = 72f;
    private const float PlayerNameGap = 8f;

    /// <summary>The vertical center of the player-name row, between the title and the server list.</summary>
    public static float PlayerNameRowY() => (TitleTopY + PanelTop) * 0.5f;

    /// <summary>Left edge of the NAME label, at the panel's left.</summary>
    public static float PlayerNameLabelLeft(Vector2 screenSize) => PanelLeft(screenSize);

    public static Vector2 PlayerNameFieldCenter(Vector2 screenSize) =>
        new(PanelLeft(screenSize) + PlayerNameLabelWidth + PlayerNameFieldSize.X * 0.5f, PlayerNameRowY());

    public static Vector2 PlayerNameSaveCenter(Vector2 screenSize) =>
        new(PlayerNameFieldCenter(screenSize).X + PlayerNameFieldSize.X * 0.5f + PlayerNameGap + PlayerNameSaveSize.X * 0.5f,
            PlayerNameRowY());

    /// <summary>A host page row's one HOST button.</summary>
    public static Vector2 HostRowButtonCenter(Vector2 screenSize, int row, float offset) =>
        RowButtonCenter(screenSize, row, offset, 0, 1);

    /// <summary>Top of the notice line, between the list bottom and the bottom buttons.</summary>
    public static float NoticeTop(Vector2 screenSize)
    {
        var listBottom = ListTop() + ListHeight(screenSize);
        var buttonTop = BottomButtonCenter(screenSize, 0).Y - PauseMenuLayout.ButtonHeight * 0.5f;
        return listBottom + (buttonTop - listBottom) * 0.25f;
    }

    // --- Create / Edit pages ---
    public static Vector2 FieldSize => new(560f, 56f);

    public static Vector2 NameFieldCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, screenSize.Y * 0.5f - 60f);

    public static Vector2 SeedFieldCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, screenSize.Y * 0.5f + 40f);

    /// <summary>Top of the label drawn above a field centered at <paramref name="center"/>.</summary>
    public static float FieldLabelTop(Vector2 center) => center.Y - FieldSize.Y * 0.5f - 26f;

    // --- Delete confirmation popup ---
    public static Vector2 ConfirmBoxSize => new(640f, 240f);

    public static Vector2 ConfirmBoxCenter(Vector2 screenSize) => screenSize * 0.5f;

    public static Vector2 ConfirmButtonSize => new(200f, 48f);

    private static float ConfirmButtonY(Vector2 screenSize) =>
        ConfirmBoxCenter(screenSize).Y + ConfirmBoxSize.Y * 0.5f - 24f - ConfirmButtonSize.Y * 0.5f;

    public static Vector2 ConfirmYesCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f - 24f - ConfirmButtonSize.X * 0.5f, ConfirmButtonY(screenSize));

    public static Vector2 ConfirmNoCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f + 24f + ConfirmButtonSize.X * 0.5f, ConfirmButtonY(screenSize));

    /// <summary>Top edge (Y) of a page's title text.</summary>
    public static float TitleTop(Vector2 screenSize, MainMenuPage page) =>
        page == MainMenuPage.Main ? MainTitleTop(screenSize) : TitleTopY;

    /// <summary>The center of the text field a field hit stands for, on the page that shows it (the address sits in the second slot on the add-server page and the first on direct connect).</summary>
    public static Vector2 FieldCenter(MainMenuPage page, MainMenuHitKind kind, Vector2 screenSize) => kind switch
    {
        MainMenuHitKind.SeedField => SeedFieldCenter(screenSize),
        MainMenuHitKind.AddressField when page == MainMenuPage.AddServer => SeedFieldCenter(screenSize),
        MainMenuHitKind.PortField => PortFieldCenter(screenSize),
        MainMenuHitKind.PlayerNameField => PlayerNameFieldCenter(screenSize),
        _ => NameFieldCenter(screenSize),
    };

    /// <summary>The size of the text field a field hit stands for (the port field is narrower than the forms').</summary>
    public static Vector2 FieldSizeFor(MainMenuHitKind kind) => kind switch
    {
        MainMenuHitKind.PortField => PortFieldSize,
        MainMenuHitKind.PlayerNameField => PlayerNameFieldSize,
        _ => FieldSize,
    };

    public static MainMenuHit HitAt(Vector2 point, Vector2 screenSize, MainMenuView view)
    {
        switch (view.Page)
        {
            case MainMenuPage.Main:
            {
                for (var i = 0; i < 4; i++)
                {
                    if (InBox(point, MainButtonCenter(screenSize, i), PauseMenuLayout.ButtonSize))
                        return new((MainMenuHitKind)((int)MainMenuHitKind.Start + i));
                }
                return new(MainMenuHitKind.None);
            }

            case MainMenuPage.Worlds:
            {
                var count = view.Worlds.Count;
                var offset = ClampedOffset(view.ScrollOffset, count, screenSize);
                if (RowAt(point, screenSize, offset, count) is not { } row)
                    return BottomHit(point, screenSize, MainMenuHitKind.Create);

                for (var which = 0; which < 3; which++)
                    if (InBox(point, RowButtonCenter(screenSize, row, offset, which), RowButtonSize))
                        return new((MainMenuHitKind)((int)MainMenuHitKind.Play + which), row);
                return new(MainMenuHitKind.None);
            }

            case MainMenuPage.Create:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.NameField);
                if (InBox(point, SeedFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.SeedField);
                return BottomHit(point, screenSize, MainMenuHitKind.Confirm);

            case MainMenuPage.Edit:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.NameField);
                return BottomHit(point, screenSize, MainMenuHitKind.Confirm);

            case MainMenuPage.ConfirmDelete:
                // The popup swallows every click beneath it: the rows are never tested here.
                if (InBox(point, ConfirmYesCenter(screenSize), ConfirmButtonSize))
                    return new(MainMenuHitKind.ConfirmDelete);
                if (InBox(point, ConfirmNoCenter(screenSize), ConfirmButtonSize))
                    return new(MainMenuHitKind.CancelDelete);
                return new(MainMenuHitKind.None);

            case MainMenuPage.Multiplayer:
            {
                if (InBox(point, PlayerNameFieldCenter(screenSize), PlayerNameFieldSize))
                    return new(MainMenuHitKind.PlayerNameField);
                if (InBox(point, PlayerNameSaveCenter(screenSize), PlayerNameSaveSize))
                    return new(MainMenuHitKind.SavePlayerName);
                var count = view.Servers.Count;
                var offset = ClampedOffset(view.ServerScrollOffset, count, screenSize);
                if (RowAt(point, screenSize, offset, count) is not { } row)
                    return QuadHit(point, screenSize, MainMenuHitKind.AddServer, MainMenuHitKind.DirectConnect,
                        MainMenuHitKind.OpenHost);

                if (InBox(point, RowButtonCenter(screenSize, row, offset, 0, 2), RowButtonSize))
                    return new(MainMenuHitKind.Connect, row);
                if (InBox(point, RowButtonCenter(screenSize, row, offset, 1, 2), RowButtonSize))
                    return new(MainMenuHitKind.DeleteServer, row);
                return new(MainMenuHitKind.None);
            }

            case MainMenuPage.AddServer:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.ServerNameField);
                if (InBox(point, SeedFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.AddressField);
                return BottomHit(point, screenSize, MainMenuHitKind.Confirm);

            case MainMenuPage.DirectConnect:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.AddressField);
                return BottomHit(point, screenSize, MainMenuHitKind.Connect);

            case MainMenuPage.ConfirmDeleteServer:
                if (InBox(point, ConfirmYesCenter(screenSize), ConfirmButtonSize))
                    return new(MainMenuHitKind.ConfirmDeleteServer);
                if (InBox(point, ConfirmNoCenter(screenSize), ConfirmButtonSize))
                    return new(MainMenuHitKind.CancelDeleteServer);
                return new(MainMenuHitKind.None);

            case MainMenuPage.Host:
            {
                var count = view.Worlds.Count;
                var offset = ClampedOffset(view.ScrollOffset, count, screenSize);
                if (RowAt(point, screenSize, offset, count) is { } row)
                    return InBox(point, HostRowButtonCenter(screenSize, row, offset), RowButtonSize)
                        ? new(MainMenuHitKind.HostWorld, row)
                        : new(MainMenuHitKind.None);
                // The port field takes the first slot's field part; its label is not a hit
                if (InBox(point, PortFieldCenter(screenSize), PortFieldSize)) return new(MainMenuHitKind.PortField);
                return QuadHit(point, screenSize, MainMenuHitKind.None, MainMenuHitKind.ToggleUpnp, MainMenuHitKind.Create);
            }

            default:
                // Settings: SettingsLayout owns that page's clicks.
                return new(MainMenuHitKind.None);
        }
    }

    // The four bottom slots: the three given kinds, then BACK
    private static MainMenuHit QuadHit(Vector2 point, Vector2 screenSize, MainMenuHitKind first, MainMenuHitKind second,
        MainMenuHitKind third)
    {
        if (InBox(point, QuadButtonCenter(screenSize, 0), QuadButtonSize)) return new(first);
        if (InBox(point, QuadButtonCenter(screenSize, 1), QuadButtonSize)) return new(second);
        if (InBox(point, QuadButtonCenter(screenSize, 2), QuadButtonSize)) return new(third);
        if (InBox(point, QuadButtonCenter(screenSize, 3), QuadButtonSize)) return new(MainMenuHitKind.Back);
        return new(MainMenuHitKind.None);
    }

    private static MainMenuHit BottomHit(Vector2 point, Vector2 screenSize, MainMenuHitKind left)
    {
        if (InBox(point, BottomButtonCenter(screenSize, 0), PauseMenuLayout.ButtonSize)) return new(left);
        if (InBox(point, BottomButtonCenter(screenSize, 1), PauseMenuLayout.ButtonSize)) return new(MainMenuHitKind.Back);
        return new(MainMenuHitKind.None);
    }

    private static bool InBox(Vector2 point, Vector2 center, Vector2 size) =>
        float.Abs(point.X - center.X) <= size.X * 0.5f
        && float.Abs(point.Y - center.Y) <= size.Y * 0.5f;
}
