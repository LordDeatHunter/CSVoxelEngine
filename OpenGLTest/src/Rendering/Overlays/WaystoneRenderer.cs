using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.UI;
using VoxelEngine.UI.Waystone;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The waystone screen: the discovery popup ("{name} has been discovered", CONFIRM and, for the first discoverer,
/// RENAME), the rename dialog (the name field, RENAME and CANCEL) and the teleport list panel (the current waystone's
/// name, the search field, the scrolled rows with name, realm tag and distance, lost rows dimmed, the current one marked
/// and a footer with the mana requirement in green or red). Every rectangle comes from <see cref="WaystoneLayout"/>,
/// which the clicks read too. Draws through the <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class WaystoneRenderer
{
    private const float Margin = 14f;
    // Room for the widest tag ("underground") and a four-digit distance in the body font; a longer distance pushes the
    // tag left
    private const float DistanceColumn = 130f;
    private const float RealmColumn = 130f;

    private static readonly Rgba UndergroundColor = new(196, 172, 136);
    private static readonly Rgba SkyColor = new(150, 205, 255);
    private static readonly Rgba RowFill = new(255, 255, 255, 8);

    private readonly GL _gl;
    private readonly UIRenderer _ui;

    internal WaystoneRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
    }

    /// <summary>Draws the page <paramref name="view"/> has up; <paramref name="time"/> blinks the caret.</summary>
    internal void Draw(WaystoneView view, float time)
    {
        switch (view.Page)
        {
            case WaystonePage.Discovered:
                DrawPopup(view);
                break;
            case WaystonePage.Rename:
                DrawRename(view, time);
                break;
            case WaystonePage.List:
                DrawList(view, time);
                break;
        }
    }

    private void DrawPopup(WaystoneView view)
    {
        var canvas = _ui.ScreenSize;
        var box = WaystoneLayout.PopupBox(canvas);
        _ui.Bevel.Dialog(box);
        var name = _ui.FitLine(view.Name, _ui.HeadScale, box.Size.X - Margin * 4f);
        _ui.DrawTextMiddle(name.Text, WaystoneLayout.PopupNameCenter(canvas), name.Scale, AccentAmber);
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextMiddle(WaystoneText.DiscoveredLine, WaystoneLayout.PopupLineCenter(canvas), _ui.CountScale,
                Rgba.White);
        _ui.DrawButton(WaystoneLayout.ConfirmButton(canvas, view.CanRename), "CONFIRM", true, ReadyGreen);
        if (view.CanRename)
            _ui.DrawButton(WaystoneLayout.RenameButton(canvas), "RENAME", true, AccentAmber);
    }

    private void DrawRename(WaystoneView view, float time)
    {
        var canvas = _ui.ScreenSize;
        var box = WaystoneLayout.RenameBox(canvas);
        _ui.Bevel.Dialog(box);
        _ui.DrawTextMiddle(WaystoneText.RenameTitle, WaystoneLayout.RenameTitleCenter(canvas), _ui.HeadScale, Rgba.White);
        var field = WaystoneLayout.RenameField(canvas);
        _ui.DrawInputField(field.Center, field.Size, view.RenameField, focused: true, view.Name, time);
        using (_ui.UseFont(UiFont.Body))
        {
            var hint = _ui.FitLine(WaystoneText.RenameHint, _ui.CountScale, box.Size.X - Margin * 2f);
            _ui.DrawTextMiddle(hint.Text, WaystoneLayout.RenameHintCenter(canvas), hint.Scale, TextDim);
        }
        _ui.DrawButton(WaystoneLayout.RenameOk(canvas), "RENAME", view.CanSubmitRename, ReadyGreen);
        _ui.DrawButton(WaystoneLayout.RenameCancel(canvas), "CANCEL", true, SlotBorderColor);
    }

    private void DrawList(WaystoneView view, float time)
    {
        var canvas = _ui.ScreenSize;
        _ui.DrawPanelFrame(WaystoneLayout.Panel(canvas));

        var title = WaystoneLayout.Title(canvas, view.CanRename);
        var name = _ui.FitLine(view.Name, _ui.HeadScale, title.Size.X);
        _ui.DrawTextCenteredY(name.Text, title.Left, title.Center.Y, name.Scale, AccentAmber);
        if (view.CanRename)
            _ui.DrawButton(WaystoneLayout.ListRenameButton(canvas), "RENAME", true, AccentAmber);

        var search = WaystoneLayout.SearchBox(canvas);
        _ui.DrawInputField(search.Center, search.Size, view.Search.Text, view.SearchFocused, WaystoneText.SearchPlaceholder,
            time);

        using var _ = _ui.UseFont(UiFont.Body);
        var footer = WaystoneLayout.Footer(canvas);
        var (mana, met) = WaystoneText.ManaLine(view.Mana.Free, view.Mana.MoreThanHalf);
        _ui.TextBlocks.Draw(mana, footer, _ui.CountScale, met ? ReadyGreen : DangerRed, TextAlign.Center, middle: true);

        var list = WaystoneLayout.List(canvas);
        _ui.Bevel.Inset(list);
        var rows = view.LastRows;
        if (rows.Count == 0)
        {
            var empty = view.Search.IsEmpty ? WaystoneText.NoneFound : WaystoneText.NothingMatches;
            _ui.TextBlocks.Draw(empty, list, _ui.CountScale, TextDim, TextAlign.Center, middle: true);
            return;
        }

        var offset = WaystoneLayout.ClampedOffset(view.ScrollOffset, rows.Count, canvas);
        var (first, end) = ScrollList.VisibleRange(offset, WaystoneLayout.RowHeight, rows.Count, list.Size.Y);

        // The pass's depth clear must happen before the scissor goes on (a clear honors it)
        _ui.EnsureDepthCleared();
        var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(list.Left, list.Top) + _ui.OverlayOffset, list.Size,
            _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
        _gl.Enable(EnableCap.ScissorTest);
        _gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        try
        {
            for (var i = first; i < end; i++)
                DrawRow(WaystoneLayout.RowRect(i, canvas, offset), rows[i], view.Hover, list);
        }
        finally
        {
            _gl.Disable(EnableCap.ScissorTest);
        }
    }

    private void DrawRow(UiRect row, in WaystoneRow waystone, Vector2? hover, UiRect list)
    {
        var hovered = waystone.Selectable && hover is { } p && row.Contains(p) && list.Contains(p);
        _ui.DrawRect(row.Center, row.Size, hovered ? HoverBackground : waystone.Current ? SelectedBackground : RowFill);
        if (waystone.Current)
            _ui.DrawRect(new Vector2(row.Left + 2f, row.Center.Y), new Vector2(4f, row.Size.Y), AccentAmber);

        var nameColor = waystone.Lost ? TextDim : waystone.Current ? AccentAmber : Rgba.White;
        var dim = waystone.Lost ? 0.6f : 1f;
        var nameLeft = row.Left + Margin;
        var distance = WaystoneText.Distance(waystone);
        var distanceLeft = row.Right - Margin - _ui.TextWidth(distance, _ui.CountScale);
        var tag = WaystoneRealms.Tag(waystone.Realm);
        var realmLeft = MathF.Min(row.Right - Margin - DistanceColumn - RealmColumn,
            distanceLeft - Margin - _ui.TextWidth(tag, _ui.CountScale));
        var name = waystone.Lost ? waystone.Name + " (" + WaystoneText.Lost + ")" : waystone.Name;
        _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, realmLeft - nameLeft - Margin), nameLeft, row.Center.Y,
            _ui.CountScale, nameColor);

        _ui.DrawTextCenteredY(tag, realmLeft, row.Center.Y, _ui.CountScale, UIRenderer.Faded(RealmColor(waystone.Realm), dim));
        _ui.DrawTextCenteredY(distance, distanceLeft, row.Center.Y, _ui.CountScale, waystone.Lost ? TextDim : Rgba.White);
    }

    private static Rgba RealmColor(WaystoneRealm realm) => realm switch
    {
        WaystoneRealm.Underground => UndergroundColor,
        WaystoneRealm.Hell => DangerRed,
        WaystoneRealm.Sky => SkyColor,
        _ => ReadyGreen,
    };
}
