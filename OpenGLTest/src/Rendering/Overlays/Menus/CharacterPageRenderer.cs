using System;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Rendering.Overlays.Widgets;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The main menu's character page (<see cref="CharacterView"/>), laid out by <see cref="CharacterLayout"/>: the character on
/// a block of grass, breathing as the player does in the world, and beside it the tabs, the open tab's choices and tiles, each with
/// its option on the character, the color picker and the buttons. Render thread only.
/// </summary>
internal sealed class CharacterPageRenderer(GL gl, UIRenderer ui) : IDisposable
{
    private const string UnsavedText = "Unsaved changes";
    private const string SavedText = "Saved";
    private const float HintMargin = 26f;

    private readonly CharacterFigureRenderer _figure = new(gl, ui);
    private readonly ColorPickerRenderer _picker = new(gl, ui);
    private readonly CharacterTiles _tiles = new();
    private readonly PlayerModel _breathing = new();
    private readonly PlayerModel _still = new();
    private float _lastTime = float.NaN;
    private bool _open;

    /// <summary>The figures to draw with, which the world's players share; without them the page has no characters.</summary>
    internal PlayerFigures? Figures { get; set; }

    /// <summary>The body the poses are for.</summary>
    internal PlayerRig Rig
    {
        set => _breathing.Rig = _still.Rig = value;
    }

    internal void Draw(CharacterView view, float time)
    {
        view.Step(time);
        _breathing.Update(float.IsNaN(_lastTime) ? 0f : Math.Clamp(time - _lastTime, 0f, 0.1f), 0f);
        _lastTime = time;
        _open = true;

        var screen = ui.ScreenSize;
        // The popup owns the pointer while it is up
        var pointer = ui.Pointer;
        if (view.IsConfirming) ui.Pointer = null;
        ui.Bevel.Panel(CharacterLayout.Panel(screen));
        ui.Bevel.Heading(CharacterLayout.Title, screen.X * 0.5f, CharacterLayout.TitleTop(screen), HeaderIcons.Character);
        _figure.Begin();
        DrawPreview(view, screen);
        foreach (var category in CharacterCategories.All)
            ui.Bevel.Chip(CharacterLayout.Tab(category, screen), CharacterCategories.Label(category), category == view.Category);
        DrawChoices(view, screen);
        DrawTiles(view, screen);
        DrawPicker(view, screen, time);
        DrawButtons(view, screen);
        ui.Pointer = pointer;
        if (view.IsConfirming) DrawConfirm(screen);
    }

    /// <summary>Frees the page's figures once it is no longer shown.</summary>
    internal void Close()
    {
        if (!_open || Figures == null) return;
        _open = false;
        _tiles.Clear(Figures);
        Figures.Drop(PlayerFigures.Preview);
    }

    private void DrawPreview(CharacterView view, Vector2 screen)
    {
        var well = CharacterLayout.Preview(screen);
        ui.Bevel.Draw(well, Bevels.Inset with { FillTop = WellTop, FillBottom = WellBottom });
        var frame = well.Inset(2f * Bevel.PixelSize);
        if (Figures != null)
            _figure.Draw(Figures, Figures.Of(PlayerFigures.Preview, view.Draft), _breathing, FigureShot.Preview(view.Turntable),
                frame, frame, Rgba.White, HeaderIcons.IdOf(GroundBlock));
        if (view.Turntable.Touched) return;
        using var _ = ui.UseFont(UiFont.Body);
        ui.DrawTextMiddle(CharacterLayout.PreviewHint, new Vector2(well.Center.X, well.Top + HintMargin), ui.CountScale, TextDim);
    }

    private const string GroundBlock = "grass";
    private static readonly Rgba WellTop = Look.Card.FillTop;
    private static readonly Rgba WellBottom = Look.Backdrop;

    private void DrawChoices(CharacterView view, Vector2 screen)
    {
        var choices = view.Choices;
        for (var row = 0; row < choices.Count; row++)
        {
            var choice = choices[row];
            if (choice.Heading is { } heading)
            {
                var at = CharacterLayout.ChoiceHeading(row, screen);
                ui.Bevel.SectionHeader(heading, at.X, at.Y, null);
            }
            for (var i = 0; i < choice.Labels.Length; i++)
            {
                var button = CharacterLayout.Choice(choice, row, i, screen);
                if (choice.IsOpen) ui.Bevel.Chip(button, choice.Labels[i], i == choice.Picked);
                else ui.Bevel.Button(button, choice.Labels[i], false, SlotBorderColor);
            }
        }
        if (view.Note is not { } note) return;
        using var _ = ui.UseFont(UiFont.Body);
        ui.DrawTextMiddle(note, CharacterLayout.Note(view, screen), ui.CountScale, TextDim);
    }

    private void DrawTiles(CharacterView view, Vector2 screen)
    {
        ui.Bevel.Inset(CharacterLayout.Well(view, screen));
        var list = CharacterLayout.List(view, screen);
        var offset = list.Clamp(view.Scroll.Shown);
        var (firstRow, endRow) = list.VisibleRows(offset);
        var first = firstRow * CharacterLayout.Columns;
        var end = Math.Min(endRow * CharacterLayout.Columns, view.Options.Count);
        if (Figures != null) _tiles.Update(Figures, view, first, end);

        CutOffAt(list.View, () =>
        {
            for (var i = first; i < end; i++) DrawTileBox(view, CharacterLayout.Tile(i, list, offset), view.Options[i], list.View);
        });
        for (var i = first; i < end && Figures != null; i++)
            if (_tiles.Of(Figures, i) is { } figure)
                _figure.Draw(Figures, figure, _still, view.ShotOf(view.Options[i]),
                    CharacterLayout.TileFigure(CharacterLayout.Tile(i, list, offset), view.Options[i].Scar != null), list.View,
                    view.Options[i].InTheWay(view.Draft) == null ? Rgba.White : Dimmed);
        if (view.Category == CharacterCategory.Scars)
            CutOffAt(list.View, () =>
            {
                for (var i = first; i < end; i++) DrawScarText(view, CharacterLayout.Tile(i, list, offset), view.Options[i]);
            });
        ui.Bevel.Scroll(list.View, CharacterLayout.ScrollTrack(view, screen), list.ContentHeight, list.View.Size.Y, offset, Bevels.Inset.FillBottom);
    }

    // What is drawn reaches no further out than the frame
    private void CutOffAt(UiRect frame, Action draw)
    {
        var (x, y, width, height) = UiCanvas.ScissorRect(new Vector2(frame.Left, frame.Top) + ui.OverlayOffset, frame.Size, ui.Scale,
            ui.WindowSize, ui.FramebufferSize);
        gl.Enable(EnableCap.ScissorTest);
        gl.Scissor(x, y, (uint)width, (uint)height);
        try
        {
            draw();
        }
        finally
        {
            gl.Disable(EnableCap.ScissorTest);
        }
    }

    // Over a scar's figure: its place and, when it cannot be picked, the scar that is in its way
    private void DrawScarText(CharacterView view, UiRect tile, in CharacterOption option)
    {
        if (option.Scar is not { } scar) return;
        using var _ = ui.UseFont(UiFont.Body);
        var other = option.InTheWay(view.Draft);
        var place = ui.FitLine(ScarPlaces.NameOf(scar), ui.CountScale, tile.Size.X - 2f * Space.Sm);
        ui.DrawTextMiddle(place.Text, CharacterLayout.TileCaption(tile), place.Scale, other == null ? Paint : TextDim);
        if (other != null)
            ui.TextBlocks.Draw($"{other.Name} is in the way", CharacterLayout.TileFigure(tile, hasCaption: true), ui.CountScale,
                AccentAmber, TextAlign.Center, middle: true);
    }

    // A tile without its figure: lit under the pointer unless it cannot be picked, ringed when the character wears it, its name along
    // the bottom
    private void DrawTileBox(CharacterView view, UiRect tile, in CharacterOption option, UiRect visible)
    {
        var worn = option.IsOn(view.Draft);
        var blocked = option.InTheWay(view.Draft) != null;
        var hovered = !blocked && ui.IsHovered(tile.Center, tile.Size) && ui.IsHovered(visible.Center, visible.Size);
        var lit = ui.Bevel.HoverEase(tile, hovered);
        ui.Bevel.Draw(tile, Bevels.Chip with
        {
            FillTop = Rgba.Lerp(TileTop, TileTopLit, lit),
            FillBottom = Rgba.Lerp(TileBottom, TileBottomLit, lit),
            Outline = worn ? AccentAmber : Bevels.Chip.Outline,
            OutlinePixels = worn ? 2 : 1,
        });
        using var _ = ui.UseFont(UiFont.Body);
        var name = ui.FitLine(option.Name, ui.CountScale, tile.Size.X - 2f * Space.Sm);
        ui.DrawTextMiddle(name.Text, CharacterLayout.TileLabel(tile), name.Scale, worn ? AccentAmber : blocked ? TextDim : Paint);
    }

    private static readonly Rgba Dimmed = new(70, 72, 76);
    private static readonly Rgba TileTop = Look.Card.FillTop;
    private static readonly Rgba TileBottom = Look.Card.FillBottom;
    private static readonly Rgba TileTopLit = Bevels.Chip.FillTop;
    private static readonly Rgba TileBottomLit = Bevels.Chip.FillBottom;

    private void DrawPicker(CharacterView view, Vector2 screen, float time)
    {
        var card = CharacterLayout.PickerCard(screen);
        if (view.Part is not { } part || CharacterLayout.Picker(view, screen) is not { } picker)
        {
            DrawNoColor(view, screen);
            return;
        }
        ui.Bevel.Card(card);
        var parts = view.Parts;
        if (parts.AreTwo)
        {
            ui.Bevel.Chip(CharacterLayout.PartTab(0, screen), parts.MainLabel, part == parts.Main);
            ui.Bevel.Chip(CharacterLayout.PartTab(1, screen), parts.AccentLabel, part == parts.Accent);
        }
        else
        {
            ui.Bevel.SectionHeader(CharacterLayout.PickerHeading(view.Category), card.Left + Space.Lg,
                CharacterLayout.PickerHeadingY(screen), null);
        }
        _picker.Draw(picker, view.Picker, view.ColorBefore(part),
            [.. ColorPresets.Of(part).Select(preset => preset.Color)], view.HexFocused, time);
        if (view.OffersDefault)
            ui.Bevel.Button(CharacterLayout.DefaultButton(screen), CharacterLayout.DefaultLabel, !view.InOwnColors().Equals(view.Draft),
                SlotBorderColor);
    }

    private void DrawNoColor(CharacterView view, Vector2 screen)
    {
        ui.Bevel.Card(CharacterLayout.NoColorCard(view.Category, screen));
        ui.Bevel.SectionHeader(CharacterLayout.NoColorHeading, CharacterLayout.PickerCard(screen).Left + Space.Lg,
            CharacterLayout.PickerHeadingY(screen), null);
        if (view.Category == CharacterCategory.Scars)
            ui.Bevel.Button(CharacterLayout.ClearButton(screen), CharacterLayout.ClearLabel, view.Draft.ScarIds.Count > 0, SlotBorderColor);
        using var _ = ui.UseFont(UiFont.Body);
        ui.TextBlocks.Draw(CharacterLayout.NoColorNote(view.Category), CharacterLayout.NoColorText(screen), ui.CountScale, TextDim);
    }

    private void DrawButtons(CharacterView view, Vector2 screen)
    {
        using (ui.UseFont(UiFont.Body))
            ui.DrawTextMiddle(view.IsChanged ? UnsavedText : SavedText, CharacterLayout.Status(screen), ui.CountScale,
                view.IsChanged ? AccentAmber : TextDim);
        var labels = CharacterLayout.ButtonLabels;
        ui.Bevel.Button(CharacterLayout.Button(0, screen), labels[0], true, SlotBorderColor);
        ui.Bevel.Button(CharacterLayout.Button(1, screen), labels[1], !view.Draft.Equals(PlayerLook.Default), SlotBorderColor);
        ui.Bevel.Button(CharacterLayout.Button(2, screen), labels[2], view.IsChanged, ReadyGreen);
        ui.Bevel.Button(CharacterLayout.Button(3, screen), labels[3], true, SlotBorderColor);
    }

    private void DrawConfirm(Vector2 screen)
    {
        var box = new UiRect(MainMenuLayout.ConfirmBoxCenter(screen), MainMenuLayout.ConfirmBoxSize);
        ui.Bevel.Dialog(box);
        ui.Bevel.Heading(CharacterLayout.ConfirmQuestion, box.Center.X, box.Top + 28f);
        using (ui.UseFont(UiFont.Body))
            ui.TextBlocks.Draw(CharacterLayout.ConfirmDetail, MainMenuLayout.ConfirmNameRect(screen), ui.CountScale, Rgba.White,
                TextAlign.Center, middle: true);
        ui.Bevel.Button(MainMenuLayout.ConfirmYes(screen), CharacterLayout.ConfirmLabels[0], true, DangerRed);
        ui.Bevel.Button(MainMenuLayout.ConfirmNo(screen), CharacterLayout.ConfirmLabels[1], true, SlotBorderColor);
    }

    public void Dispose() => _picker.Dispose();
}
