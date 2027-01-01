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
/// The main page is <see cref="MainPageLayout"/>'s, the list pages (worlds, multiplayer, host) are
/// <see cref="MenuListLayout"/>'s. The form pages (create, edit, add server, direct connect) share one compact card,
/// laid out here, with the title, one or two fields, the notice and the confirm / BACK pair.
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
        public static readonly string[] HostRow = ["HOST"];
        public static readonly string[] MultiplayerBar = ["ADD SERVER", "DIRECT CONNECT", "HOST", "BACK"];
        public static readonly string[] HostBar = ["UPNP: ON", "UPNP: OFF", "NEW WORLD", "BACK"];
        public const string CreateWorld = "CREATE";
        public const string Back = "BACK";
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

    /// <summary>Rows one mouse-wheel notch scrolls a list.</summary>
    public const float WheelStepRows = 2f;

    // --- Form pages (create, edit, add server, direct connect) ---
    public static Vector2 FieldSize => new(640f, 56f);

    private const float FormPad = MenuListLayout.Pad;
    private const float FirstFieldY = 152f;
    private const float FieldStep = 100f;
    // From the last field's middle to the card's bottom: half the field, the notice, the buttons and the pad
    private const float FormFooter = 28f + 68f + MenuListLayout.ButtonHeight + FormPad;

    // The pages with a second field
    private static bool HasSecondField(MainMenuPage page) => page is MainMenuPage.Create or MainMenuPage.AddServer;

    /// <summary>The form pages' card, as tall as its fields need.</summary>
    public static UiRect FormCard(Vector2 screenSize, MainMenuPage page)
    {
        var height = FirstFieldY + (HasSecondField(page) ? FieldStep : 0f) + FormFooter;
        return new UiRect(screenSize * 0.5f, new Vector2(FieldSize.X + 2f * FormPad, height));
    }

    /// <summary>Top left of a form's title.</summary>
    public static Vector2 FormTitleAt(Vector2 screenSize, MainMenuPage page)
    {
        var card = FormCard(screenSize, page);
        return new Vector2(card.Left + FormPad, card.Top + FormPad);
    }

    /// <summary>A form's first field, and its second.</summary>
    public static UiRect FirstField(Vector2 screenSize, MainMenuPage page)
    {
        var card = FormCard(screenSize, page);
        return new UiRect(new Vector2(card.Center.X, card.Top + FirstFieldY), FieldSize);
    }

    public static UiRect SecondField(Vector2 screenSize, MainMenuPage page)
    {
        var first = FirstField(screenSize, page);
        return first with { Center = first.Center + new Vector2(0f, FieldStep) };
    }

    /// <summary>Top of the label drawn above a field.</summary>
    public static float FieldLabelTop(UiRect field) => field.Top - 26f;

    /// <summary>A form's button that goes on and its BACK, across the bottom of the card.</summary>
    public static (UiRect Confirm, UiRect Back) FormPair(Vector2 screenSize, MainMenuPage page)
    {
        var card = FormCard(screenSize, page);
        return MenuListLayout.SplitPair(UiRect.FromTopLeft(
            new Vector2(card.Left + FormPad, card.Bottom - FormPad - MenuListLayout.ButtonHeight),
            new Vector2(FieldSize.X, MenuListLayout.ButtonHeight)));
    }

    /// <summary>A form's notice, between its last field and the buttons.</summary>
    public static UiRect FormNotice(Vector2 screenSize, MainMenuPage page)
    {
        var last = HasSecondField(page) ? SecondField(screenSize, page) : FirstField(screenSize, page);
        return UiRect.FromTopLeft(new Vector2(last.Left, last.Bottom + 8f),
            new Vector2(FieldSize.X, FormPair(screenSize, page).Confirm.Top - last.Bottom - 16f));
    }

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

    /// <summary>The text field a field hit stands for, on the page that shows it (the address is the second field on the
    /// add-server page and the first on direct connect).</summary>
    public static UiRect FieldRect(MainMenuView view, MainMenuHitKind kind, Vector2 screenSize) => kind switch
    {
        MainMenuHitKind.SeedField => SecondField(screenSize, view.Page),
        MainMenuHitKind.AddressField when view.Page == MainMenuPage.AddServer => SecondField(screenSize, view.Page),
        MainMenuHitKind.PortField => MenuListLayout.Of(view, screenSize).PortField,
        MainMenuHitKind.PlayerNameField => MenuListLayout.Of(view, screenSize).NameField,
        _ => FirstField(screenSize, view.Page),
    };

    public static MainMenuHit HitAt(Vector2 point, Vector2 screenSize, MainMenuView view) => view.Page switch
    {
        MainMenuPage.Main => MainPageLayout.EntryAt(point, screenSize) is { } entry
            ? new(MainMenuHitKind.Start + entry)
            : None,
        MainMenuPage.Worlds => WorldsHit(point, MenuListLayout.Of(view, screenSize), view.ScrollOffset),
        MainMenuPage.Multiplayer => MultiplayerHit(point, MenuListLayout.Of(view, screenSize), view.ServerScrollOffset),
        MainMenuPage.Host => HostHit(point, MenuListLayout.Of(view, screenSize), view.ScrollOffset),
        MainMenuPage.Create => FormHit(point, screenSize, view.Page, MainMenuHitKind.NameField, MainMenuHitKind.SeedField,
            MainMenuHitKind.Confirm),
        MainMenuPage.Edit => FormHit(point, screenSize, view.Page, MainMenuHitKind.NameField, MainMenuHitKind.None,
            MainMenuHitKind.Confirm),
        MainMenuPage.AddServer => FormHit(point, screenSize, view.Page, MainMenuHitKind.ServerNameField,
            MainMenuHitKind.AddressField, MainMenuHitKind.Confirm),
        MainMenuPage.DirectConnect => FormHit(point, screenSize, view.Page, MainMenuHitKind.AddressField, MainMenuHitKind.None,
            MainMenuHitKind.Connect),
        // A popup swallows every click beside its buttons: the rows under it are never tested
        MainMenuPage.ConfirmDelete => ConfirmHit(point, screenSize, MainMenuHitKind.ConfirmDelete, MainMenuHitKind.CancelDelete),
        MainMenuPage.ConfirmDeleteServer => ConfirmHit(point, screenSize, MainMenuHitKind.ConfirmDeleteServer,
            MainMenuHitKind.CancelDeleteServer),
        // Settings and character: their own layouts own those pages' clicks
        _ => None,
    };

    private static MainMenuHit None => new(MainMenuHitKind.None);

    private static MainMenuHit WorldsHit(Vector2 point, MenuListLayout layout, float scroll)
    {
        if (layout.RowButtonAt(point, layout.Scroll.Clamp(scroll), Labels.WorldRow.Length) is { } hit)
            return new(MainMenuHitKind.Play + hit.Button, hit.Row);
        return PairHit(point, layout.Pair, MainMenuHitKind.Create);
    }

    private static MainMenuHit MultiplayerHit(Vector2 point, MenuListLayout layout, float scroll)
    {
        if (layout.NameField.Contains(point)) return new(MainMenuHitKind.PlayerNameField);
        if (layout.NameSave.Contains(point)) return new(MainMenuHitKind.SavePlayerName);
        if (layout.RowButtonAt(point, layout.Scroll.Clamp(scroll), Labels.ServerRow.Length) is { } hit)
            return new(hit.Button == 0 ? MainMenuHitKind.Connect : MainMenuHitKind.DeleteServer, hit.Row);
        if (layout.Slot(0).Contains(point)) return new(MainMenuHitKind.AddServer);
        if (layout.Slot(1).Contains(point)) return new(MainMenuHitKind.DirectConnect);
        if (layout.Slot(2).Contains(point)) return new(MainMenuHitKind.OpenHost);
        return layout.Slot(3).Contains(point) ? new(MainMenuHitKind.Back) : None;
    }

    private static MainMenuHit HostHit(Vector2 point, MenuListLayout layout, float scroll)
    {
        if (layout.RowButtonAt(point, layout.Scroll.Clamp(scroll), 1) is { } hit) return new(MainMenuHitKind.HostWorld, hit.Row);
        if (layout.PortField.Contains(point)) return new(MainMenuHitKind.PortField);
        if (layout.Slot(1).Contains(point)) return new(MainMenuHitKind.ToggleUpnp);
        if (layout.Slot(2).Contains(point)) return new(MainMenuHitKind.Create);
        return layout.Slot(3).Contains(point) ? new(MainMenuHitKind.Back) : None;
    }

    private static MainMenuHit FormHit(Vector2 point, Vector2 screenSize, MainMenuPage page, MainMenuHitKind first,
        MainMenuHitKind second, MainMenuHitKind confirm)
    {
        if (FirstField(screenSize, page).Contains(point)) return new(first);
        if (HasSecondField(page) && SecondField(screenSize, page).Contains(point)) return new(second);
        return PairHit(point, FormPair(screenSize, page), confirm);
    }

    private static MainMenuHit PairHit(Vector2 point, (UiRect Confirm, UiRect Back) pair, MainMenuHitKind confirm) =>
        pair.Confirm.Contains(point) ? new(confirm) : pair.Back.Contains(point) ? new(MainMenuHitKind.Back) : None;

    private static MainMenuHit ConfirmHit(Vector2 point, Vector2 screenSize, MainMenuHitKind yes, MainMenuHitKind no) =>
        ConfirmYes(screenSize).Contains(point) ? new(yes) : ConfirmNo(screenSize).Contains(point) ? new(no) : None;
}
