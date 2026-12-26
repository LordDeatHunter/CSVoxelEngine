using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The menus of <see cref="UIRenderer"/>: the pause menu, the death screen and every main-menu page, with their
/// hit-tests over the same layouts the draws read; the settings page both menus share is
/// <see cref="SettingsPageRenderer"/>. Pages are framed in pixel-bevel panels (<see cref="UIRenderer.Bevel"/>),
/// titles and buttons are in the display font, names, details, labels and notices in the body font, and a text
/// that can be any length (a world or server name, a notice) wraps or is cut with its full text left to the row it
/// names. Render thread only.
/// </summary>
internal sealed class MenuRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly SettingsPageRenderer _settings;

    internal MenuRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _settings = new SettingsPageRenderer(ui);
        Character = new CharacterPageRenderer(gl, ui);
        Backdrop = new MenuBackdropRenderer(gl, ui);
    }

    /// <summary>The snapshot (or black) behind the main menu and behind the loading screen.</summary>
    internal MenuBackdropRenderer Backdrop { get; }

    /// <summary>The main menu's character page.</summary>
    internal CharacterPageRenderer Character { get; }

    public void Dispose()
    {
        Backdrop.Dispose();
        Character.Dispose();
    }

    /// <summary>
    /// The ESC pause menu over the still-rendered game: a fullscreen dim standing in for a blur, then a card with the
    /// title and RESUME / SETTINGS / SAVE &amp; QUIT (CLOSE SERVER and where others join under them while this game
    /// hosts the world), or the settings page. Click targets come from <see cref="PauseMenuLayout"/>.
    /// </summary>
    internal void DrawPauseMenu(PauseMenuView view, SettingsMenuView settings)
    {
        if (view.Page == PauseMenuPage.Closed) return;

        var screen = _ui.ScreenSize;
        _ui.DrawRect(screen * 0.5f, screen, Rgba.Gray(0f, 0.62f));
        if (view.Page != PauseMenuPage.Main)
        {
            _settings.Draw(settings);
            return;
        }

        var card = PauseMenuLayout.Card(screen, view.HostLines.Count);
        _ui.Bevel.Panel(card);
        _ui.Bevel.Heading("PAUSED", screen.X * 0.5f, PauseMenuLayout.TitleTop(screen, view.Page), HeaderIcons.Paused);
        for (var i = 0; i < PauseMenuLayout.Labels.Length; i++)
        {
            var label = i == 2 && view.IsHosting ? PauseMenuLayout.CloseServerLabel : PauseMenuLayout.Labels[i];
            DrawButton(PauseMenuLayout.MainButtonCenter(screen, i), PauseMenuLayout.ButtonSize, label);
        }

        using var _ = _ui.UseFont(UiFont.Body);
        for (var i = 0; i < view.HostLines.Count; i++)
        {
            var line = UiRect.FromTopLeft(new Vector2(card.Left + Space.Lg, PauseMenuLayout.StatusTop(screen, i)),
                new Vector2(card.Size.X - 2f * Space.Lg, PauseMenuLayout.StatusLineHeight));
            _ui.TextBlocks.Draw(view.HostLines[i], line, _ui.CountScale, i == 0 ? AccentAmber : TextDim,
                TextAlign.Center);
        }
    }

    /// <summary>
    /// The death screen over the still-rendered world: a red-dark dim, "YOU DIED", the death line wrapped to the
    /// screen's middle and one RESPAWN button. The geometry is <see cref="DeathScreenLayout"/>'s, which
    /// <see cref="DeathScreenHitsRespawn"/> also reads.
    /// </summary>
    internal void DrawDeathScreen(string? deathLine)
    {
        var screen = _ui.ScreenSize;
        _ui.DrawRect(screen * 0.5f, screen, new Rgba(70, 0, 0, 170));
        _ui.DrawTextCentered("YOU DIED", screen.X * 0.5f, DeathScreenLayout.TitleTop(screen), _ui.HeadScale, Rgba.White);
        if (!string.IsNullOrEmpty(deathLine))
        {
            using var _ = _ui.UseFont(UiFont.Body);
            _ui.TextBlocks.Draw(deathLine, DeathScreenLayout.MessageRect(screen), _ui.CountScale, Rgba.White,
                TextAlign.Center);
        }
        DrawButton(DeathScreenLayout.ButtonCenter(screen), PauseMenuLayout.ButtonSize, DeathScreenLayout.RespawnLabel);
    }

    /// <summary>Whether a window-pixel point (top-left origin) is on the death screen's RESPAWN button.</summary>
    internal bool DeathScreenHitsRespawn(Vector2 point) =>
        DeathScreenLayout.HitsRespawn(_ui.ToCanvas(point), _ui.ScreenSize);

    /// <summary>Settings widget under a window-pixel point (top-left origin), if any.</summary>
    internal SettingsHit SettingsHitAt(Vector2 point, SettingsMenuView view) =>
        SettingsLayout.HitAt(_ui.ToCanvas(point), _ui.ScreenSize, view);

    /// <summary>Menu button under a window-pixel point (top-left origin), if any.</summary>
    internal PauseMenuHit PauseMenuHitAt(Vector2 point, PauseMenuView view) =>
        PauseMenuLayout.HitAt(_ui.ToCanvas(point), _ui.ScreenSize, view.Page);

    /// <summary>
    /// The main menu the game boots to, over its backdrop (<see cref="MenuBackdropRenderer"/>; no world is rendered
    /// behind a menu frame). Every
    /// rectangle comes from <see cref="MainMenuLayout"/>, which <see cref="MainMenuHitAt"/> also reads, so drawing and
    /// hit-testing cannot drift apart. The settings page is the pause menu's, shared as is. <paramref name="time"/> is
    /// the window clock, for the text caret's blink.
    /// </summary>
    internal void DrawMainMenu(MainMenuView view, SettingsMenuView settings, float time)
    {
        var screen = _ui.ScreenSize;
        Backdrop.DrawMenu(view.BackdropPath, time);
        if (view.Page != MainMenuPage.Character) Character.Close();

        switch (view.Page)
        {
            case MainMenuPage.Main:
                DrawMainPage(screen);
                break;

            case MainMenuPage.Multiplayer:
                DrawMultiplayerPage(view, screen, time);
                break;

            case MainMenuPage.AddServer:
                DrawFormCard(screen, view.Page, "ADD SERVER", HeaderIcons.Server);
                DrawLabeledField(MainMenuLayout.NameFieldCenter(screen), "NAME", view.ServerName,
                    view.Focus == MenuField.ServerName, WorldNames.DefaultName, time);
                DrawLabeledField(MainMenuLayout.SeedFieldCenter(screen), "ADDRESS", view.Address,
                    view.Focus == MenuField.Address, "192.168.1.10 or host:25566", time);
                DrawNotice(view, screen);
                DrawBottomPair(screen, view.Page, "ADD");
                break;

            case MainMenuPage.DirectConnect:
                DrawFormCard(screen, view.Page, "DIRECT CONNECT", HeaderIcons.Server);
                DrawLabeledField(MainMenuLayout.NameFieldCenter(screen), "ADDRESS", view.Address,
                    view.Focus == MenuField.Address, "192.168.1.10 or host:25566", time);
                DrawNotice(view, screen);
                DrawBottomPair(screen, view.Page, "CONNECT");
                break;

            case MainMenuPage.ConfirmDeleteServer:
                DrawMultiplayerPage(view, screen, time);
                DrawConfirmDelete(screen, "Delete this server?", view.SelectedServer?.Name);
                break;

            case MainMenuPage.Worlds:
                DrawWorldsPage(view, screen);
                break;

            case MainMenuPage.Create:
                DrawFormCard(screen, view.Page, "NEW WORLD", HeaderIcons.NewWorld);
                DrawLabeledField(MainMenuLayout.NameFieldCenter(screen), "NAME", view.Name,
                    view.Focus == MenuField.Name, WorldNames.DefaultName, time);
                DrawLabeledField(MainMenuLayout.SeedFieldCenter(screen), "SEED", view.Seed,
                    view.Focus == MenuField.Seed, "random", time);
                DrawBottomPair(screen, view.Page, "CREATE");
                break;

            case MainMenuPage.Edit:
                DrawFormCard(screen, view.Page, "EDIT WORLD", HeaderIcons.EditWorld);
                DrawLabeledField(MainMenuLayout.NameFieldCenter(screen), "NAME", view.Name,
                    view.Focus == MenuField.Name, WorldNames.DefaultName, time);
                DrawBottomPair(screen, view.Page, "SAVE");
                break;

            case MainMenuPage.ConfirmDelete:
                DrawWorldsPage(view, screen);
                DrawConfirmDelete(screen, "Delete this world?", view.SelectedWorld?.Name);
                break;

            case MainMenuPage.Host:
                DrawHostPage(view, screen, time);
                break;

            case MainMenuPage.Settings:
                _settings.Draw(settings);
                break;

            case MainMenuPage.Character:
                Character.Draw(view.Character, time);
                break;
        }
    }

    // The big title, stamped into a steel nameplate, over a card of the main buttons
    private void DrawMainPage(Vector2 screen)
    {
        const string name = "CSVOXELENGINE";
        var title = MainMenuLayout.TitleTop(screen, MainMenuPage.Main);
        var scale = _ui.HeadScale * 1.6f;
        var size = new Vector2(_ui.TextWidth(name, scale), TextSize.Head * 1.6f);
        var plate = new UiRect(new Vector2(screen.X * 0.5f, title + size.Y * 0.5f),
            size + new Vector2(2f * TitlePlatePad.X, 2f * TitlePlatePad.Y));
        _ui.Bevel.Raised(plate, Bevels.Nameplate);
        // Pressed in: the letters dark, a lit lip along their lower right where the cut catches the light
        var lip = Bevel.PixelSize;
        _ui.DrawTextCentered(name, screen.X * 0.5f + lip, title + lip, scale, Bevels.Nameplate.Light);
        _ui.DrawTextCentered(name, screen.X * 0.5f, title, scale, StampInk);
        _ui.Bevel.Panel(MainMenuLayout.MainCard(screen));
        for (var i = 0; i < MainMenuLayout.Labels.Main.Length; i++)
            DrawButton(MainMenuLayout.MainButtonCenter(screen, i), PauseMenuLayout.ButtonSize, MainMenuLayout.Labels.Main[i]);
    }

    // A form page's card with its title
    private void DrawFormCard(Vector2 screen, MainMenuPage page, string title, string icon)
    {
        _ui.Bevel.Panel(MainMenuLayout.FormCard(screen));
        _ui.Bevel.Heading(title, screen.X * 0.5f, MainMenuLayout.TitleTop(screen, page), icon);
    }

    // The confirm / BACK pair across the bottom of a form or list page.
    private void DrawBottomPair(Vector2 screen, MainMenuPage page, string confirmLabel)
    {
        DrawButton(MainMenuLayout.BottomButtonCenter(screen, 0, page), PauseMenuLayout.ButtonSize, confirmLabel);
        DrawButton(MainMenuLayout.BottomButtonCenter(screen, 1, page), PauseMenuLayout.ButtonSize, "BACK");
    }

    // Draws one list row's name, detail line and row buttons. Each page's drawer is a static lambda cached in a
    // field, so a menu frame allocates nothing for it.
    private delegate void ListRowDrawer(MenuRenderer renderer, MainMenuView view, Vector2 screen, int row,
        float offset, float rowTop);

    // A worlds row: the name over the seed and last-played line, then PLAY / EDIT / DELETE.
    private static readonly ListRowDrawer WorldRow =
        static (renderer, view, screen, i, offset, rowTop) =>
        {
            var world = view.Worlds[i];
            renderer.DrawRowText(world.Name, MainMenuLayout.WorldDetailText(world.Seed, world.LastPlayedUnixMs),
                screen, rowTop, 3);
            var labels = MainMenuLayout.Labels.WorldRow;
            for (var b = 0; b < labels.Length; b++)
                renderer.DrawButton(MainMenuLayout.RowButtonCenter(screen, i, offset, b), MainMenuLayout.RowButtonSize,
                    labels[b], b == labels.Length - 1 ? DangerRed : null);
        };

    // A server row: the name over the address, then CONNECT / DELETE.
    private static readonly ListRowDrawer ServerRow =
        static (renderer, view, screen, i, offset, rowTop) =>
        {
            var server = view.Servers[i];
            renderer.DrawRowText(server.Name, server.Address.ToString(), screen, rowTop, 2);
            var labels = MainMenuLayout.Labels.ServerRow;
            for (var b = 0; b < labels.Length; b++)
                renderer.DrawButton(MainMenuLayout.RowButtonCenter(screen, i, offset, b, labels.Length),
                    MainMenuLayout.RowButtonSize, labels[b], b == labels.Length - 1 ? DangerRed : null);
        };

    // A host row: the name over the seed and last-played line, then HOST.
    private static readonly ListRowDrawer HostRow =
        static (renderer, view, screen, i, offset, rowTop) =>
        {
            var world = view.Worlds[i];
            renderer.DrawRowText(world.Name, MainMenuLayout.WorldDetailText(world.Seed, world.LastPlayedUnixMs),
                screen, rowTop, 1);
            renderer.DrawButton(MainMenuLayout.HostRowButtonCenter(screen, i, offset), MainMenuLayout.RowButtonSize,
                MainMenuLayout.Labels.HostRow);
        };

    // The worlds list with its CREATE / BACK buttons.
    private void DrawWorldsPage(MainMenuView view, Vector2 screen)
    {
        DrawListPage(view, screen, $"WORLDS ({view.Worlds.Count})", HeaderIcons.Worlds, view.Worlds.Count, view.ScrollOffset,
            view.WorldListFailed ? "World list could not be read" : "No worlds yet - create one", WorldRow);
        DrawBottomPair(screen, MainMenuPage.Worlds, "CREATE");
    }

    // The multiplayer list, shaped like the worlds list, with the player-name row over it and ADD SERVER /
    // DIRECT CONNECT / HOST / BACK under it.
    private void DrawMultiplayerPage(MainMenuView view, Vector2 screen, float time)
    {
        DrawListPage(view, screen, "MULTIPLAYER", HeaderIcons.Multiplayer, view.Servers.Count, view.ServerScrollOffset,
            view.ServerListFailed ? "Server list unavailable" : "No servers yet - add one", ServerRow);
        var labels = MainMenuLayout.Labels.MultiplayerBar;
        for (var i = 0; i < labels.Length; i++)
            DrawButton(MainMenuLayout.QuadButtonCenter(screen, i), MainMenuLayout.QuadButtonSize, labels[i]);

        var y = MainMenuLayout.PlayerNameRowY();
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCenteredY("PLAYER NAME", MainMenuLayout.PlayerNameLabelLeft(screen), y, _ui.CountScale, TextDim);
        _ui.DrawInputField(MainMenuLayout.PlayerNameFieldCenter(screen), MainMenuLayout.PlayerNameFieldSize,
            view.PlayerName, view.Focus == MenuField.PlayerName, "your name", time);
        DrawButton(MainMenuLayout.PlayerNameSaveCenter(screen), MainMenuLayout.PlayerNameSaveSize,
            MainMenuLayout.Labels.SaveName);
    }

    // The host page: the worlds with a HOST button each, then the PORT field, the UPnP toggle (amber while on),
    // NEW WORLD and BACK across the bottom.
    private void DrawHostPage(MainMenuView view, Vector2 screen, float time)
    {
        DrawListPage(view, screen, "HOST A WORLD", HeaderIcons.Host, view.Worlds.Count, view.ScrollOffset,
            view.WorldListFailed ? "World list could not be read" : "No worlds yet - make a new one", HostRow);

        var portCenter = MainMenuLayout.PortFieldCenter(screen);
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCenteredY("PORT", MainMenuLayout.PortLabelLeft(screen), portCenter.Y, _ui.CountScale, TextDim);
        _ui.DrawInputField(portCenter, MainMenuLayout.PortFieldSize, view.Port, view.Focus == MenuField.Port,
            ServerAddress.DefaultPort.ToString(), time);
        var labels = MainMenuLayout.Labels.HostBar;
        DrawButton(MainMenuLayout.QuadButtonCenter(screen, 1), MainMenuLayout.QuadButtonSize,
            view.Upnp ? labels[0] : labels[1], view.Upnp ? AccentAmber : null);
        DrawButton(MainMenuLayout.QuadButtonCenter(screen, 2), MainMenuLayout.QuadButtonSize, labels[2]);
        DrawButton(MainMenuLayout.QuadButtonCenter(screen, 3), MainMenuLayout.QuadButtonSize, labels[3]);
    }

    // A scrolled list page (worlds, multiplayer, host): the frame and title, the sunken well, the scissored rows
    // (name and detail on their own lines), the scrollbar and edge fades, the empty-state line and the notice. The
    // page draws its bottom buttons after.
    private void DrawListPage(MainMenuView view, Vector2 screen, string title, string icon, int count, float scrollOffset,
        string emptyText, ListRowDrawer drawRow)
    {
        _ui.Bevel.Panel(MainMenuLayout.ListFrame(screen));
        _ui.Bevel.Heading(title, screen.X * 0.5f, MainMenuLayout.TitleTopY, icon);

        var list = MainMenuLayout.ListRect(screen);
        _ui.Bevel.Inset(list);
        if (count == 0)
        {
            using var _ = _ui.UseFont(UiFont.Body);
            _ui.DrawTextMiddle(emptyText, list.Center, _ui.CountScale, TextDim);
        }
        else
        {
            // Clamped with this frame's row count, exactly as MainMenuLayout.HitAt clamps it.
            var offset = MainMenuLayout.ClampedOffset(scrollOffset, count, screen);
            var (first, end) = MainMenuLayout.VisibleRows(offset, count, screen);

            // glScissor takes framebuffer pixels with a bottom-left origin, hence the conversion.
            // Only the row loop runs while it is enabled, and nothing returns from inside it.
            var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + _ui.OverlayOffset,
                list.Size, _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
            _gl.Enable(EnableCap.ScissorTest);
            _gl.Scissor(sx, sy, (uint)sw, (uint)sh);
            try
            {
                for (var i = first; i < end; i++)
                {
                    var rowTop = MainMenuLayout.RowTop(i, offset);
                    var row = UiRect.FromTopLeft(new Vector2(list.Left, rowTop),
                        new Vector2(list.Size.X, MainMenuLayout.RowHeight));
                    if (_ui.IsHovered(row.Center, row.Size) && list.Contains(_ui.Pointer!.Value))
                        _ui.DrawRect(row.Center, row.Size, RowHover);
                    if (i > 0)
                        _ui.DrawRect(new Vector2(list.Center.X, rowTop),
                            new Vector2(list.Size.X - 2f * MainMenuLayout.RowPad, 1.5f), RowRule);
                    drawRow(this, view, screen, i, offset, rowTop);
                }
            }
            finally
            {
                _gl.Disable(EnableCap.ScissorTest);
            }
            _ui.Bevel.Scroll(list, MainMenuLayout.ScrollTrack(screen), MainMenuLayout.ContentHeight(count),
                list.Size.Y, offset, ListWellColor);
        }

        DrawNotice(view, screen);
    }

    // A row lit under the pointer, the rule between two rows, and the well's fill the edge fades blend toward
    // The nameplate's room around the main title, each side, and the stamped letters' shadowed floor
    private static readonly Vector2 TitlePlatePad = new(28f, 18f);
    private static readonly Rgba StampInk = new(24, 27, 29);

    private static readonly Rgba RowHover = new(255, 255, 255, 16);
    private static readonly Rgba RowRule = new(255, 255, 255, 24);
    private static readonly Rgba ListWellColor = new(14, 16, 17, 230);

    // A list row's name, cut to the name column (the row it names is the full text's place), over its dim detail line
    private void DrawRowText(string name, string detail, Vector2 screen, float rowTop, int buttons)
    {
        using var _ = _ui.UseFont(UiFont.Body);
        var left = MainMenuLayout.NameLeft(screen);
        var width = MainMenuLayout.PanelWidth - 2f * MainMenuLayout.RowPad
                    - buttons * (MainMenuLayout.RowButtonWidth + MainMenuLayout.RowButtonGap);
        _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, width), left, rowTop + 20f, _ui.CountScale,
            Rgba.White);
        _ui.DrawTextCenteredY(_ui.FittedText(detail, _ui.CountScale, width), left, rowTop + 44f, _ui.CountScale,
            TextDim);
    }

    // The notice under a list or in a form, wrapped to its box
    private void DrawNotice(MainMenuView view, Vector2 screen)
    {
        if (string.IsNullOrEmpty(view.Notice)) return;
        using var _ = _ui.UseFont(UiFont.Body);
        _ui.TextBlocks.Draw(view.Notice, MainMenuLayout.NoticeRect(screen, view.Page), _ui.CountScale, AccentAmber,
            TextAlign.Center, middle: true);
    }

    // The delete confirmation over the dimmed worlds or multiplayer page: the question, the selected world's or
    // server's name wrapped under it, DELETE / CANCEL.
    private void DrawConfirmDelete(Vector2 screen, string question, string? name)
    {
        var box = new UiRect(MainMenuLayout.ConfirmBoxCenter(screen), MainMenuLayout.ConfirmBoxSize);
        _ui.Bevel.Dialog(box);
        _ui.Bevel.Heading(question, box.Center.X, box.Top + 28f);
        if (name is not null)
        {
            using var _ = _ui.UseFont(UiFont.Body);
            _ui.TextBlocks.Draw(name, MainMenuLayout.ConfirmNameRect(screen), _ui.CountScale, AccentAmber,
                TextAlign.Center, middle: true);
        }

        var labels = MainMenuLayout.Labels.Confirm;
        DrawButton(MainMenuLayout.ConfirmYesCenter(screen), MainMenuLayout.ConfirmButtonSize, labels[0], DangerRed);
        DrawButton(MainMenuLayout.ConfirmNoCenter(screen), MainMenuLayout.ConfirmButtonSize, labels[1]);
    }

    private void DrawLabeledField(Vector2 center, string label, TextFieldState field, bool focused,
        string placeholder, float time)
    {
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawText(label, new Vector2(center.X - MainMenuLayout.FieldSize.X * 0.5f,
                MainMenuLayout.FieldLabelTop(center)), _ui.CountScale, TextDim);
        _ui.DrawInputField(center, MainMenuLayout.FieldSize, field, focused, placeholder, time);
    }

    /// <summary>A beveled button of any size, with an optional accent (amber on, red delete).</summary>
    private void DrawButton(Vector2 center, Vector2 size, string label, Rgba? accent = null) =>
        _ui.Bevel.Button(new UiRect(center, size), label, true, accent ?? SlotBorderColor);

    /// <summary>Main-menu widget under a window-pixel point (top-left origin).</summary>
    internal MainMenuHit MainMenuHitAt(Vector2 windowPoint, MainMenuView view) =>
        MainMenuLayout.HitAt(_ui.ToCanvas(windowPoint), _ui.ScreenSize, view);

    /// <summary>Whether a window-pixel point is over the worlds list (the mouse-wheel target).</summary>
    internal bool IsOverWorldList(Vector2 windowPoint) =>
        MainMenuLayout.IsOverList(_ui.ToCanvas(windowPoint), _ui.ScreenSize);

    /// <summary>Whether a window-pixel point is over the multiplayer server list (the mouse-wheel target).</summary>
    internal bool IsOverServerList(Vector2 windowPoint) =>
        MainMenuLayout.IsOverList(_ui.ToCanvas(windowPoint), _ui.ScreenSize);
}
