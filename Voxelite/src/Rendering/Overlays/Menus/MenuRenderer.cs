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
    private readonly MainPageRenderer _mainPage;
    private readonly WorldPictures _pictures;

    internal MenuRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _settings = new SettingsPageRenderer(ui);
        Character = new CharacterPageRenderer(gl, ui);
        Backdrop = new MenuBackdropRenderer(gl, ui);
        _mainPage = new MainPageRenderer(gl, ui);
        _pictures = new WorldPictures(gl);
    }

    /// <summary>The snapshot (or the look's floor) behind the main menu and behind the loading screen.</summary>
    internal MenuBackdropRenderer Backdrop { get; }

    /// <summary>The main menu's character page.</summary>
    internal CharacterPageRenderer Character { get; }

    public void Dispose()
    {
        Backdrop.Dispose();
        Character.Dispose();
        _mainPage.Dispose();
        _pictures.Dispose();
    }

    /// <summary>Drops the pictures the menus hold of the worlds, so the next draw reads them again.</summary>
    internal void ForgetSnapshots()
    {
        Backdrop.Forget();
        _pictures.Forget();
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
            DrawButton(new UiRect(PauseMenuLayout.MainButtonCenter(screen, i), PauseMenuLayout.ButtonSize), label);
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
        DrawButton(new UiRect(DeathScreenLayout.ButtonCenter(screen), PauseMenuLayout.ButtonSize), DeathScreenLayout.RespawnLabel);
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
    /// rectangle comes from <see cref="MainMenuLayout"/> and the layouts it names, which <see cref="MainMenuHitAt"/> also reads, so drawing and
    /// hit-testing cannot drift apart. The settings page is the pause menu's, shared as is. <paramref name="time"/> is
    /// the window clock, for the text caret's blink.
    /// </summary>
    internal void DrawMainMenu(MainMenuView view, SettingsMenuView settings, float time)
    {
        var screen = _ui.ScreenSize;
        Backdrop.DrawMenu(view.BackdropPath, clear: view.Page == MainMenuPage.Main, time);
        if (view.Page != MainMenuPage.Character) Character.Close();

        switch (view.Page)
        {
            case MainMenuPage.Main:
                _mainPage.Draw();
                break;

            case MainMenuPage.Multiplayer:
                DrawMultiplayerPage(view, screen, time);
                break;

            case MainMenuPage.AddServer:
                DrawForm(view, screen, "ADD SERVER", HeaderIcons.Server, "ADD");
                DrawLabeledField(MainMenuLayout.FirstField(screen, view.Page), "NAME", view.ServerName,
                    view.Focus == MenuField.ServerName, WorldNames.DefaultName, time);
                DrawLabeledField(MainMenuLayout.SecondField(screen, view.Page), "ADDRESS", view.Address,
                    view.Focus == MenuField.Address, "192.168.1.10 or host:25566", time);
                DrawNotice(view, MainMenuLayout.FormNotice(screen, view.Page));
                break;

            case MainMenuPage.DirectConnect:
                DrawForm(view, screen, "DIRECT CONNECT", HeaderIcons.Server, "CONNECT");
                DrawLabeledField(MainMenuLayout.FirstField(screen, view.Page), "ADDRESS", view.Address,
                    view.Focus == MenuField.Address, "192.168.1.10 or host:25566", time);
                DrawNotice(view, MainMenuLayout.FormNotice(screen, view.Page));
                break;

            case MainMenuPage.ConfirmDeleteServer:
                DrawMultiplayerPage(view, screen, time);
                DrawConfirmDelete(screen, "Delete this server?", view.SelectedServer?.Name);
                break;

            case MainMenuPage.Worlds:
                DrawWorldsPage(view, screen);
                break;

            case MainMenuPage.Create:
                DrawForm(view, screen, "NEW WORLD", HeaderIcons.NewWorld, "CREATE");
                DrawLabeledField(MainMenuLayout.FirstField(screen, view.Page), "NAME", view.Name,
                    view.Focus == MenuField.Name, WorldNames.DefaultName, time);
                DrawLabeledField(MainMenuLayout.SecondField(screen, view.Page), "SEED", view.Seed,
                    view.Focus == MenuField.Seed, "random", time);
                break;

            case MainMenuPage.Edit:
                DrawForm(view, screen, "EDIT WORLD", HeaderIcons.EditWorld, "SAVE");
                DrawLabeledField(MainMenuLayout.FirstField(screen, view.Page), "NAME", view.Name,
                    view.Focus == MenuField.Name, WorldNames.DefaultName, time);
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

    // A form page's card with its title and its confirm / BACK pair
    private void DrawForm(MainMenuView view, Vector2 screen, string title, string icon, string confirmLabel)
    {
        _ui.Bevel.Panel(MainMenuLayout.FormCard(screen, view.Page));
        _ui.Bevel.Title(title, MainMenuLayout.FormTitleAt(screen, view.Page), icon);
        DrawPair(MainMenuLayout.FormPair(screen, view.Page), confirmLabel);
    }

    private void DrawPair((UiRect Confirm, UiRect Back) pair, string confirmLabel)
    {
        _ui.Bevel.MainButton(pair.Confirm, confirmLabel);
        DrawButton(pair.Back, MainMenuLayout.Labels.Back);
    }

    // Draws one list row's picture, name, detail line and buttons. Each page's drawer is a static lambda cached in a
    // field, so a menu frame allocates nothing for it.
    private delegate void ListRowDrawer(MenuRenderer renderer, MainMenuView view, MenuListLayout layout, int row, float offset);

    // A worlds row: the snapshot, the name over the seed and last-played line, then PLAY / EDIT / DELETE.
    private static readonly ListRowDrawer WorldRow = static (renderer, view, layout, row, offset) =>
        renderer.DrawWorldRow(view.Worlds[row], layout, row, offset, MainMenuLayout.Labels.WorldRow, lastDeletes: true);

    // A host row: the same world with HOST alone.
    private static readonly ListRowDrawer HostRow = static (renderer, view, layout, row, offset) =>
        renderer.DrawWorldRow(view.Worlds[row], layout, row, offset, MainMenuLayout.Labels.HostRow, lastDeletes: false);

    // A server row: the name over the address, then CONNECT / DELETE.
    private static readonly ListRowDrawer ServerRow = static (renderer, view, layout, row, offset) =>
    {
        var server = view.Servers[row];
        renderer.DrawRowPicture(layout.Picture(row, offset), 0, HeaderIcons.Server);
        renderer.DrawRow(layout, row, offset, server.Name, server.Address.ToString(), MainMenuLayout.Labels.ServerRow,
            lastDeletes: true);
    };

    private void DrawWorldRow(WorldInfo world, MenuListLayout layout, int row, float offset, string[] labels, bool lastDeletes)
    {
        DrawRowPicture(layout.Picture(row, offset), _pictures.Of(world), HeaderIcons.Worlds);
        DrawRow(layout, row, offset, world.Name, MainMenuLayout.WorldDetailText(world.Seed, world.LastPlayedUnixMs), labels,
            lastDeletes);
    }

    // A row's picture in its well, or an icon where there is none
    private void DrawRowPicture(UiRect box, uint picture, string icon)
    {
        _ui.Bevel.Inset(box.Inset(-Bevel.PixelSize));
        if (picture != 0)
            _ui.DrawTexture(box.Center, box.Size, picture);
        else if (HeaderIcons.IdOf(icon) is var id and not 0)
            _ui.DrawIdIcon(box.Center, box.Size.Y * 0.7f, id, 0f, 0f);
    }

    // A row's name over its dim detail line, both cut to their column, and its buttons, the last in red where it deletes
    private void DrawRow(MenuListLayout layout, int row, float offset, string name, string detail, string[] labels,
        bool lastDeletes)
    {
        var text = layout.RowText(row, offset, labels.Length);
        using (_ui.UseFont(UiFont.Body))
        {
            var nameScale = _ui.CountScale * RowNameSize;
            _ui.DrawTextCenteredY(_ui.FittedText(name, nameScale, text.Size.X), text.Left,
                text.Center.Y - RowLineDrop, nameScale, Paint);
            _ui.DrawTextCenteredY(_ui.FittedText(detail, _ui.CountScale, text.Size.X), text.Left,
                text.Center.Y + RowLineDrop, _ui.CountScale, TextDim);
        }
        for (var i = 0; i < labels.Length; i++)
            DrawButton(layout.RowButton(row, offset, i, labels.Length), labels[i],
                lastDeletes && i == labels.Length - 1 ? DangerRed : null);
    }

    // A row's name against the body text, and how far its two lines sit from the row's middle
    private const float RowNameSize = 1.4f;
    private const float RowLineDrop = 16f;

    // The worlds list with its CREATE / BACK buttons.
    private void DrawWorldsPage(MainMenuView view, Vector2 screen)
    {
        var layout = MenuListLayout.Of(view, screen);
        DrawListPage(view, layout, $"WORLDS ({view.Worlds.Count})", HeaderIcons.Worlds, "last played first", view.ScrollOffset,
            view.WorldListFailed ? "World list could not be read" : "No worlds yet - create one", WorldRow);
        DrawPair(layout.Pair, MainMenuLayout.Labels.CreateWorld);
    }

    // The multiplayer list, shaped like the worlds list, with the player-name row over it and ADD SERVER /
    // DIRECT CONNECT / HOST / BACK under it.
    private void DrawMultiplayerPage(MainMenuView view, Vector2 screen, float time)
    {
        var layout = MenuListLayout.Of(view, screen);
        DrawListPage(view, layout, "MULTIPLAYER", HeaderIcons.Multiplayer, "last joined first", view.ServerScrollOffset,
            view.ServerListFailed ? "Server list unavailable" : "No servers yet - add one", ServerRow);
        var labels = MainMenuLayout.Labels.MultiplayerBar;
        for (var i = 0; i < labels.Length; i++)
            DrawButton(layout.Slot(i), labels[i]);

        var field = layout.NameField;
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCenteredY("PLAYER NAME", layout.List.Left, field.Center.Y, _ui.CountScale, TextDim);
        _ui.DrawInputField(field.Center, field.Size, view.PlayerName, view.Focus == MenuField.PlayerName, "your name", time);
        DrawButton(layout.NameSave, MainMenuLayout.Labels.SaveName);
    }

    // The host page: the worlds with a HOST button each, then the PORT field, the UPnP toggle (polished while on),
    // NEW WORLD and BACK across the bottom.
    private void DrawHostPage(MainMenuView view, Vector2 screen, float time)
    {
        var layout = MenuListLayout.Of(view, screen);
        DrawListPage(view, layout, "HOST A WORLD", HeaderIcons.Host, "last played first", view.ScrollOffset,
            view.WorldListFailed ? "World list could not be read" : "No worlds yet - make a new one", HostRow);

        var port = layout.PortField;
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCenteredY("PORT", layout.Slot(0).Left, port.Center.Y, _ui.CountScale, TextDim);
        _ui.DrawInputField(port.Center, port.Size, view.Port, view.Focus == MenuField.Port,
            ServerAddress.DefaultPort.ToString(), time);
        var labels = MainMenuLayout.Labels.HostBar;
        _ui.Bevel.Chip(layout.Slot(1), view.Upnp ? labels[0] : labels[1], view.Upnp);
        DrawButton(layout.Slot(2), labels[2]);
        DrawButton(layout.Slot(3), labels[3]);
    }

    // A list page (worlds, multiplayer, host): the panel and title with the list's order across from it, the sunken well,
    // the scissored rows, the scrollbar and edge fades, the empty-state line and the notice. The page draws its bottom
    // buttons after.
    private void DrawListPage(MainMenuView view, MenuListLayout layout, string title, string icon, string order,
        float scrollOffset, string emptyText, ListRowDrawer drawRow)
    {
        var list = layout.List;
        _ui.Bevel.Panel(layout.Panel);
        _ui.Bevel.Title(title, layout.TitleAt, icon);
        _ui.Bevel.Inset(list);
        if (layout.Rows == 0)
        {
            using var _ = _ui.UseFont(UiFont.Body);
            _ui.DrawTextMiddle(emptyText, list.Center, _ui.CountScale, TextDim);
        }
        else
        {
            if (layout.Rows > 1)
            {
                using var _ = _ui.UseFont(UiFont.Body);
                _ui.DrawTextCenteredY(order, list.Right - _ui.TextWidth(order, _ui.CountScale),
                    layout.TitleAt.Y + TextSize.Head * 0.5f, _ui.CountScale, TextDim);
            }
            DrawRows(view, layout, scrollOffset, drawRow);
        }

        DrawNotice(view, layout.Notice);
    }

    private void DrawRows(MainMenuView view, MenuListLayout layout, float scrollOffset, ListRowDrawer drawRow)
    {
        var list = layout.List;
        // Clamped with this frame's row count, exactly as MainMenuLayout.HitAt clamps it.
        var offset = layout.Scroll.Clamp(scrollOffset);
        var (first, end) = layout.Scroll.VisibleRows(offset);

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
                var row = layout.Row(i, offset);
                _ui.Panel.DrawRowFill(row, _ui.IsHovered(row.Center, row.Size) && list.Contains(_ui.Pointer!.Value), 0f);
                drawRow(this, view, layout, i, offset);
            }
        }
        finally
        {
            _gl.Disable(EnableCap.ScissorTest);
        }
        _ui.Bevel.Scroll(list, layout.Track, layout.Scroll.ContentHeight, list.Size.Y, offset, Bevels.Inset.FillBottom);
    }

    // The notice under a list or in a form, wrapped to its box
    private void DrawNotice(MainMenuView view, UiRect box)
    {
        if (string.IsNullOrEmpty(view.Notice)) return;
        using var _ = _ui.UseFont(UiFont.Body);
        _ui.TextBlocks.Draw(view.Notice, box, _ui.CountScale, AccentAmber, TextAlign.Center, middle: true);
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
        DrawButton(MainMenuLayout.ConfirmYes(screen), labels[0], DangerRed);
        DrawButton(MainMenuLayout.ConfirmNo(screen), labels[1]);
    }

    private void DrawLabeledField(UiRect box, string label, TextFieldState field, bool focused, string placeholder, float time)
    {
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawText(label, new Vector2(box.Left, MainMenuLayout.FieldLabelTop(box)), _ui.CountScale, TextDim);
        _ui.DrawInputField(box.Center, box.Size, field, focused, placeholder, time);
    }

    /// <summary>A beveled button of any size, with an optional accent (amber on, red delete).</summary>
    private void DrawButton(UiRect rect, string label, Rgba? accent = null) =>
        _ui.Bevel.Button(rect, label, true, accent ?? SlotBorderColor);

    /// <summary>Main-menu widget under a window-pixel point (top-left origin).</summary>
    internal MainMenuHit MainMenuHitAt(Vector2 windowPoint, MainMenuView view) =>
        MainMenuLayout.HitAt(_ui.ToCanvas(windowPoint), _ui.ScreenSize, view);

    /// <summary>Whether a window-pixel point is over the open page's list (the mouse-wheel target).</summary>
    internal bool IsOverList(Vector2 windowPoint, MainMenuView view) =>
        view.Page is MainMenuPage.Worlds or MainMenuPage.Multiplayer or MainMenuPage.Host
        && MenuListLayout.Of(view, _ui.ScreenSize).List.Contains(_ui.ToCanvas(windowPoint));
}
