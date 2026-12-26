using System;
using System.Numerics;
using VoxelEngine.Rendering.Overlays.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// Pure screen layout of the main menu in canvas units (see <see cref="UiCanvas"/>; origin
/// top-left, Y down): button, list-row, field and popup rectangles plus click hit-testing, with
/// no GL dependency. <see cref="MenuRenderer"/>'s drawing and <see cref="HitAt"/> both read these
/// methods, so what is drawn and what is clicked cannot drift apart (the DrawPauseMenu rule). Every
/// fixed button label lives here too, beside the size it must fit (<see cref="Labels"/>), so the
/// renderer and the label-fit test read the same words.
/// <para>
/// The list pages (worlds, multiplayer, host) share one tall frame: the title, a toolbar row under it (the
/// multiplayer page's player name), the scrolled list, a notice line and a row of buttons. The form pages (create,
/// edit, add server, direct connect) share one compact card with the title, one or two fields, the notice and the
/// confirm / BACK pair. The main page is a card of stacked buttons under the big title.
/// The settings and the character page have layouts of their own (<see cref="SettingsLayout"/>, <c>CharacterLayout</c>).
/// </para>
/// </summary>
public static class MainMenuLayout
{
    /// <summary>The fixed button labels, each group drawn on buttons of the size beside its use.</summary>
    public static class Labels
    {
        public static readonly string[] Main = ["START", "MULTIPLAYER", "CHARACTER", "SETTINGS", "EXIT"];
        public static readonly string[] WorldRow = ["PLAY", "EDIT", "DELETE"];
        public static readonly string[] ServerRow = ["CONNECT", "DELETE"];
        public const string HostRow = "HOST";
        public static readonly string[] MultiplayerBar = ["ADD SERVER", "DIRECT CONNECT", "HOST", "BACK"];
        public static readonly string[] HostBar = ["UPNP: ON", "UPNP: OFF", "NEW WORLD", "BACK"];
        /// <summary>Every confirm label a bottom pair shows, then its BACK.</summary>
        public static readonly string[] BottomPair = ["CREATE", "SAVE", "ADD", "CONNECT", "BACK"];
        public static readonly string[] Confirm = ["DELETE", "CANCEL"];
        public const string SaveName = "SAVE";
    }

    /// <summary>
    /// A world row's second line: the seed and when the world was last played, so two saves are
    /// told apart at a glance. A world with no play time yet (a fresh save) says so.
    /// </summary>
    public static string WorldDetailText(int seed, long lastPlayedUnixMs) =>
        lastPlayedUnixMs <= 0
            ? $"seed {seed}   never played"
            : $"seed {seed}   played {DateTimeOffset.FromUnixTimeMilliseconds(lastPlayedUnixMs).ToLocalTime():yyyy-MM-dd HH:mm}";

    // --- List pages ---
    public const float RowHeight = 64f;
    public const float PanelWidth = QuadSlotCount * QuadSlotWidth + (QuadSlotCount - 1) * QuadSlotGap;
    public const float PanelTop = 196f;
    public const float ListBottomMargin = 160f;
    public const float RowPad = 12f;
    public const float RowButtonWidth = 168f;
    public const float RowButtonHeight = 44f;
    public const float RowButtonGap = 12f;

    /// <summary>How far the page frame reaches past the list panel on every side.</summary>
    public const float FrameMargin = 32f;

    /// <summary>Rows one mouse-wheel notch scrolls the worlds list.</summary>
    public const float WheelStepRows = 3f;

    public const float TitleTopY = 64f;

    private const float BottomButtonGap = 32f;

    public static float PanelLeft(Vector2 screenSize) => (screenSize.X - PanelWidth) * 0.5f;

    /// <summary>The list pages' frame: the list panel grown by <see cref="FrameMargin"/>, from above the title to the
    /// bottom of the screen less the margin.</summary>
    public static UiRect ListFrame(Vector2 screenSize) => UiRect.FromTopLeft(
        new Vector2(PanelLeft(screenSize) - FrameMargin, TitleTopY - FrameMargin),
        new Vector2(PanelWidth + 2f * FrameMargin, screenSize.Y - TitleTopY));

    /// <summary>The list's well, where the rows scroll.</summary>
    public static UiRect ListRect(Vector2 screenSize) =>
        UiRect.FromTopLeft(new Vector2(PanelLeft(screenSize), ListTop()), new Vector2(PanelWidth, ListHeight(screenSize)));

    /// <summary>The list's scrollbar track, in the frame's margin right of the well.</summary>
    public static UiRect ScrollTrack(Vector2 screenSize)
    {
        var list = ListRect(screenSize);
        return UiRect.FromTopLeft(new Vector2(list.Right + (FrameMargin - UiConfig.ScrollbarWidth) * 0.5f, list.Top),
            new Vector2(UiConfig.ScrollbarWidth, list.Size.Y));
    }

    // --- Main page: a stack of the Labels.Main buttons, in the pause menu's button size ---
    public static Vector2 MainButtonCenter(Vector2 screenSize, int index)
    {
        var count = Labels.Main.Length;
        var total = count * PauseMenuLayout.ButtonHeight + (count - 1) * PauseMenuLayout.ButtonGap;
        var top = screenSize.Y * 0.5f - total * 0.5f + PauseMenuLayout.ButtonHeight * 0.5f;
        return new Vector2(screenSize.X * 0.5f,
            top + index * (PauseMenuLayout.ButtonHeight + PauseMenuLayout.ButtonGap));
    }

    /// <summary>The main page's card around its button stack.</summary>
    public static UiRect MainCard(Vector2 screenSize)
    {
        var first = MainButtonCenter(screenSize, 0);
        var last = MainButtonCenter(screenSize, Labels.Main.Length - 1);
        var top = first.Y - PauseMenuLayout.ButtonHeight * 0.5f - FrameMargin;
        var bottom = last.Y + PauseMenuLayout.ButtonHeight * 0.5f + FrameMargin;
        var width = PauseMenuLayout.ButtonWidth + 2f * FrameMargin;
        return UiRect.FromTopLeft(new Vector2(screenSize.X * 0.5f - width * 0.5f, top), new Vector2(width, bottom - top));
    }

    public static float MainTitleTop(Vector2 screenSize) => MainCard(screenSize).Top - 96f;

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
    /// Widest a row's name line may be: the panel minus the pads and the three buttons with their gaps, so a long
    /// name never runs under PLAY.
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
    public static bool IsOverList(Vector2 point, Vector2 screenSize) => ListRect(screenSize).Contains(point);

    /// <summary>
    /// Center of one of the two bottom buttons (0 left of center, 1 right): CREATE / BACK under the worlds list, and
    /// the confirm / BACK pair at the bottom of a form page's card.
    /// </summary>
    public static Vector2 BottomButtonCenter(Vector2 screenSize, int index, MainMenuPage page = MainMenuPage.Worlds)
    {
        var dx = (PauseMenuLayout.ButtonWidth + BottomButtonGap) * 0.5f;
        var y = IsFormPage(page)
            ? FormCard(screenSize).Bottom - FrameMargin - PauseMenuLayout.ButtonHeight * 0.5f
            : screenSize.Y - ListBottomMargin * 0.5f;
        return new Vector2(screenSize.X * 0.5f + (index == 0 ? -dx : dx), y);
    }

    // Four bottom slots spanning the panel exactly, each wide enough for DIRECT CONNECT
    private const int QuadSlotCount = 4;
    private const float QuadSlotWidth = 296f;
    private const float QuadSlotGap = 20f;

    /// <summary>
    /// Center of one of four bottom slots (0..3 left to right) spanning the panel: ADD SERVER / DIRECT CONNECT /
    /// HOST / BACK on the multiplayer page; the port, UPnP, NEW WORLD and BACK on the host page.
    /// </summary>
    public static Vector2 QuadButtonCenter(Vector2 screenSize, int index) =>
        new(PanelLeft(screenSize) + QuadSlotWidth * 0.5f + index * (QuadSlotWidth + QuadSlotGap),
            screenSize.Y - ListBottomMargin * 0.5f);

    public static Vector2 QuadButtonSize => new(QuadSlotWidth, PauseMenuLayout.ButtonHeight);

    /// <summary>The host page's port field: the right part of the first bottom slot, its PORT label on the left.</summary>
    public static Vector2 PortFieldSize => new(160f, PauseMenuLayout.ButtonHeight);

    public static Vector2 PortFieldCenter(Vector2 screenSize)
    {
        var slot = QuadButtonCenter(screenSize, 0);
        return new Vector2(slot.X + QuadSlotWidth * 0.5f - PortFieldSize.X * 0.5f, slot.Y);
    }

    /// <summary>Left edge of the host page's PORT label, at the start of the first bottom slot.</summary>
    public static float PortLabelLeft(Vector2 screenSize) => QuadButtonCenter(screenSize, 0).X - QuadSlotWidth * 0.5f;

    // --- Multiplayer page: the player-name toolbar row between the title and the server list ---
    public static Vector2 PlayerNameFieldSize => new(440f, 44f);

    public static Vector2 PlayerNameSaveSize => new(120f, 44f);

    private const float PlayerNameLabelWidth = 150f;
    private const float PlayerNameGap = 12f;

    /// <summary>The vertical center of the player-name row, between the title and the server list.</summary>
    public static float PlayerNameRowY() => PanelTop - 20f - PlayerNameFieldSize.Y * 0.5f;

    /// <summary>Left edge of the PLAYER NAME label, at the panel's left.</summary>
    public static float PlayerNameLabelLeft(Vector2 screenSize) => PanelLeft(screenSize);

    public static Vector2 PlayerNameFieldCenter(Vector2 screenSize) =>
        new(PanelLeft(screenSize) + PlayerNameLabelWidth + PlayerNameFieldSize.X * 0.5f, PlayerNameRowY());

    public static Vector2 PlayerNameSaveCenter(Vector2 screenSize) =>
        new(PlayerNameFieldCenter(screenSize).X + PlayerNameFieldSize.X * 0.5f + PlayerNameGap + PlayerNameSaveSize.X * 0.5f,
            PlayerNameRowY());

    /// <summary>A host page row's one HOST button.</summary>
    public static Vector2 HostRowButtonCenter(Vector2 screenSize, int row, float offset) =>
        RowButtonCenter(screenSize, row, offset, 0, 1);

    /// <summary>The notice's box: between the list and the bottom buttons on a list page, between the last field and
    /// the buttons on a form page.</summary>
    public static UiRect NoticeRect(Vector2 screenSize, MainMenuPage page)
    {
        if (IsFormPage(page))
        {
            var card = FormCard(screenSize);
            var top = SeedFieldCenter(screenSize).Y + FieldSize.Y * 0.5f + 8f;
            var bottom = BottomButtonCenter(screenSize, 0, page).Y - PauseMenuLayout.ButtonHeight * 0.5f - 8f;
            return UiRect.FromTopLeft(new Vector2(card.Left + FrameMargin, top),
                new Vector2(card.Size.X - 2f * FrameMargin, bottom - top));
        }

        var listBottom = ListTop() + ListHeight(screenSize);
        var buttonTop = BottomButtonCenter(screenSize, 0).Y - PauseMenuLayout.ButtonHeight * 0.5f;
        return UiRect.FromTopLeft(new Vector2(PanelLeft(screenSize), listBottom + 4f),
            new Vector2(PanelWidth, buttonTop - listBottom - 8f));
    }

    // --- Form pages (create, edit, add server, direct connect) ---
    public static Vector2 FieldSize => new(560f, 56f);

    /// <summary>Whether a page is one of the compact form cards.</summary>
    public static bool IsFormPage(MainMenuPage page) =>
        page is MainMenuPage.Create or MainMenuPage.Edit or MainMenuPage.AddServer or MainMenuPage.DirectConnect;

    /// <summary>The form pages' card: the title, the fields, the notice and the button pair.</summary>
    public static UiRect FormCard(Vector2 screenSize)
    {
        var size = new Vector2(FieldSize.X + 2f * (FrameMargin + 48f), 480f);
        return new UiRect(screenSize * 0.5f + new Vector2(0f, 20f), size);
    }

    public static Vector2 NameFieldCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, FormCard(screenSize).Top + 160f);

    public static Vector2 SeedFieldCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f, NameFieldCenter(screenSize).Y + 100f);

    /// <summary>Top of the label drawn above a field centered at <paramref name="center"/>.</summary>
    public static float FieldLabelTop(Vector2 center) => center.Y - FieldSize.Y * 0.5f - 26f;

    // --- Delete confirmation popup ---
    public static Vector2 ConfirmBoxSize => new(680f, 260f);

    public static Vector2 ConfirmBoxCenter(Vector2 screenSize) => screenSize * 0.5f;

    public static Vector2 ConfirmButtonSize => new(200f, 48f);

    private static float ConfirmButtonY(Vector2 screenSize) =>
        ConfirmBoxCenter(screenSize).Y + ConfirmBoxSize.Y * 0.5f - 28f - ConfirmButtonSize.Y * 0.5f;

    /// <summary>The popup's two buttons as rectangles.</summary>
    public static UiRect ConfirmYes(Vector2 screenSize) => new(ConfirmYesCenter(screenSize), ConfirmButtonSize);

    public static UiRect ConfirmNo(Vector2 screenSize) => new(ConfirmNoCenter(screenSize), ConfirmButtonSize);

    public static Vector2 ConfirmYesCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f - 24f - ConfirmButtonSize.X * 0.5f, ConfirmButtonY(screenSize));

    public static Vector2 ConfirmNoCenter(Vector2 screenSize) =>
        new(screenSize.X * 0.5f + 24f + ConfirmButtonSize.X * 0.5f, ConfirmButtonY(screenSize));

    /// <summary>The confirmation's box for the name it asks about: under the question, above the buttons.</summary>
    public static UiRect ConfirmNameRect(Vector2 screenSize)
    {
        var box = new UiRect(ConfirmBoxCenter(screenSize), ConfirmBoxSize);
        var top = box.Top + 84f;
        var bottom = ConfirmButtonY(screenSize) - ConfirmButtonSize.Y * 0.5f - 12f;
        return UiRect.FromTopLeft(new Vector2(box.Left + 40f, top), new Vector2(box.Size.X - 80f, bottom - top));
    }

    /// <summary>Top edge (Y) of a page's title text.</summary>
    public static float TitleTop(Vector2 screenSize, MainMenuPage page) => page switch
    {
        MainMenuPage.Main => MainTitleTop(screenSize),
        _ when IsFormPage(page) => FormCard(screenSize).Top + FrameMargin,
        _ => TitleTopY,
    };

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
                for (var i = 0; i < Labels.Main.Length; i++)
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
                    return BottomHit(point, screenSize, view.Page, MainMenuHitKind.Create);

                for (var which = 0; which < 3; which++)
                    if (InBox(point, RowButtonCenter(screenSize, row, offset, which), RowButtonSize))
                        return new((MainMenuHitKind)((int)MainMenuHitKind.Play + which), row);
                return new(MainMenuHitKind.None);
            }

            case MainMenuPage.Create:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.NameField);
                if (InBox(point, SeedFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.SeedField);
                return BottomHit(point, screenSize, view.Page, MainMenuHitKind.Confirm);

            case MainMenuPage.Edit:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.NameField);
                return BottomHit(point, screenSize, view.Page, MainMenuHitKind.Confirm);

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
                return BottomHit(point, screenSize, view.Page, MainMenuHitKind.Confirm);

            case MainMenuPage.DirectConnect:
                if (InBox(point, NameFieldCenter(screenSize), FieldSize)) return new(MainMenuHitKind.AddressField);
                return BottomHit(point, screenSize, view.Page, MainMenuHitKind.Connect);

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

    private static MainMenuHit BottomHit(Vector2 point, Vector2 screenSize, MainMenuPage page, MainMenuHitKind left)
    {
        if (InBox(point, BottomButtonCenter(screenSize, 0, page), PauseMenuLayout.ButtonSize)) return new(left);
        if (InBox(point, BottomButtonCenter(screenSize, 1, page), PauseMenuLayout.ButtonSize))
            return new(MainMenuHitKind.Back);
        return new(MainMenuHitKind.None);
    }

    private static bool InBox(Vector2 point, Vector2 center, Vector2 size) =>
        float.Abs(point.X - center.X) <= size.X * 0.5f
        && float.Abs(point.Y - center.Y) <= size.Y * 0.5f;
}
