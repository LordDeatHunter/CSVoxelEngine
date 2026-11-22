using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Aspects;
using VoxelEngine.Data;
using VoxelEngine.UI;
using VoxelEngine.UI.Codex;
using VoxelEngine.UI.InventoryPanel;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The codex screen the Codex Arcana opens: an open book whose left page lists the aspects (a met one named
/// and tinted, the others as <see cref="CodexText.Unknown"/>), whose right page shows the chosen aspect's
/// stage track and the items it was taught by, and under both the study strip of held items, one of which may
/// ride the pointer onto the book. Every rectangle comes from <see cref="CodexLayout"/>, which the pointer
/// handling reads too. The progress and stage strings are cached on the inventory's
/// <see cref="Inventory.StudiedVersion"/>, so a steady frame formats nothing. Draws through the
/// <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class CodexRenderer
{
    private const float Dot = 20f;
    private const float LineHeight = 26f;

    private readonly UIRenderer _ui;
    private readonly Dictionary<(int Have, int Need), string> _countTexts = new();
    private readonly Dictionary<string, string[]> _wrapped = new();
    private readonly List<string> _wrapScratch = [];

    // The strings of the last (inventory, studied version) drawn: per aspect its progress, per stage its text
    private Inventory? _textInventory;
    private int _textVersion = -1;
    private string[] _progressTexts = [];
    private string[][] _stageTexts = [];
    private string[][] _stageHints = [];

    internal CodexRenderer(UIRenderer ui)
    {
        _ui = ui;
    }

    /// <summary>The whole screen for <paramref name="view"/> and what <paramref name="inventory"/> has studied and holds.</summary>
    internal void DrawCodex(Inventory inventory, CodexView view, float time)
    {
        var canvas = _ui.ScreenSize;
        var panel = CodexLayout.PanelRect(canvas);
        _ui.DrawRect(panel.Center, panel.Size, CardBackground);
        _ui.DrawBorder(panel.Center, panel.Size, Border.Standard, SlotBorderColor);
        _ui.DrawRect(new Vector2(panel.Center.X, panel.Top + 3f), new Vector2(panel.Size.X - 4f, 2f), AccentGold);
        _ui.DrawText(CodexText.Title, CodexLayout.TitleOrigin(canvas), _ui.HeadScale, Rgba.White);
        var spine = CodexLayout.SpineRect(canvas);
        _ui.DrawRect(spine.Center, spine.Size, SlotBorderColor);

        var aspects = AspectRegistry.All;
        if (aspects.Count == 0) return;
        RefreshTexts(inventory);
        DrawAspectList(inventory, view, canvas);
        DrawPage(inventory, aspects[Math.Clamp(view.Aspect, 0, aspects.Count - 1)], view.Aspect, canvas, time);
        DrawStudyStrip(view, canvas, time);

        if (view.Drag.TryGetLifted(out var dragged) && _ui.Pointer is { } pointer)
        {
            _ui.ClearDepthForOverlay();
            _ui.DrawIdIcon(pointer, CodexLayout.StudyTile, dragged, 0f, time);
        }
    }

    private void DrawAspectList(Inventory inventory, CodexView view, Vector2 canvas)
    {
        var aspects = AspectRegistry.All;
        var circle = _ui.Quests.CircleTexture;
        for (var i = 0; i < Math.Min(aspects.Count, CodexLayout.MaxAspectRows); i++)
        {
            var aspect = aspects[i];
            var rect = CodexLayout.AspectRect(i, canvas);
            var chosen = i == view.Aspect;
            var met = CodexText.IsMet(aspect, inventory.StudiedItems);
            _ui.DrawRect(rect.Center, rect.Size,
                chosen ? SelectedBackground : _ui.IsHovered(rect.Center, rect.Size) ? HoverBackground : SlotBackground);
            if (chosen) _ui.DrawBorder(rect.Center, rect.Size, Border.Standard, SelectedBorderColor);

            _ui.DrawTexture(new Vector2(rect.Left + 22f, rect.Center.Y), new Vector2(Dot), circle,
                met ? ColorOf(aspect) : TextDim);
            _ui.DrawTextCenteredY(met ? aspect.DisplayName : CodexText.Unknown, rect.Left + 44f, rect.Center.Y,
                _ui.CountScale, met ? Rgba.White : TextDim);
            var progress = _progressTexts[i];
            _ui.DrawTextCenteredY(progress, rect.Right - 12f - _ui.TextWidth(progress, _ui.CountScale), rect.Center.Y,
                _ui.CountScale, aspect.IsMastered(inventory.StudiedItems) ? AccentGold : TextDim);
        }
    }

    private void DrawPage(Inventory inventory, Aspect aspect, int index, Vector2 canvas, float time)
    {
        var origin = CodexLayout.PageOrigin(canvas);
        var studied = inventory.StudiedItems;
        if (!CodexText.IsMet(aspect, studied))
        {
            _ui.DrawText(CodexText.Unknown, origin, _ui.HeadScale, TextDim);
            DrawWrapped(CodexText.UnknownHint, canvas);
            return;
        }

        var color = ColorOf(aspect);
        _ui.DrawText(aspect.DisplayName, origin, _ui.HeadScale, color);
        DrawWrapped(aspect.Description, canvas);

        var studies = aspect.Studies(studied);
        for (var i = 0; i < aspect.Stages.Count; i++)
        {
            var rect = CodexLayout.StageRect(i, aspect.Stages.Count, canvas);
            var reached = studies >= aspect.Stages[i].Studies;
            _ui.DrawRect(rect.Center, rect.Size, SlotBackground);
            _ui.DrawBorder(rect.Center, rect.Size, Border.Standard, reached ? color : SlotBorderColor);
            var name = reached ? _stageTexts[index][i] : CodexText.Unknown;
            _ui.DrawTextMiddle(_ui.FittedText(name, _ui.CountScale, rect.Size.X - 12f),
                rect.Center - new Vector2(0f, LineHeight * 0.45f), _ui.CountScale, reached ? Rgba.White : TextDim);
            _ui.DrawTextMiddle(_stageHints[index][i], rect.Center + new Vector2(0f, LineHeight * 0.5f), _ui.CountScale,
                reached ? AccentGold : TextDim);
        }

        var stages = aspect.Stages.Count;
        _ui.DrawText(CodexText.StudiedLabel, CodexLayout.ItemsLabelOrigin(canvas, stages), _ui.CountScale, AccentGold);
        for (var i = 0; i < aspect.Items.Count; i++)
        {
            var rect = CodexLayout.AspectItemRect(i, canvas, stages);
            var known = studied.Contains(aspect.Items[i].Id);
            _ui.DrawRect(rect.Center, rect.Size, SlotBackground);
            _ui.DrawBorder(rect.Center, rect.Size, Border.Standard, known ? color : SlotBorderColor);
            if (known) _ui.DrawIdIcon(rect.Center, rect.Size.X - 14f, aspect.Items[i].Id, 0f, time);
        }
        // The item icons wrote depth; the marks of the unstudied tiles go over them
        _ui.ClearDepthForOverlay();
        for (var i = 0; i < aspect.Items.Count; i++)
        {
            if (studied.Contains(aspect.Items[i].Id)) continue;
            _ui.DrawTextMiddle("?", CodexLayout.AspectItemRect(i, canvas, stages).Center, _ui.CountScale, TextDim);
        }
    }

    private void DrawStudyStrip(CodexView view, Vector2 canvas, float time)
    {
        var rows = view.Rows;
        var label = CodexLayout.StudyLabelOrigin(canvas);
        _ui.DrawText(rows.Count == 0 ? CodexText.NothingToStudy : CodexText.StudyLabel, label, _ui.CountScale,
            rows.Count == 0 ? TextDim : AccentGold);

        var lifted = view.Drag.TryGetLifted(out var dragged);
        var hovered = -1;
        for (var i = 0; i < rows.Count; i++)
        {
            var rect = CodexLayout.StudyTileRect(i, canvas);
            var over = _ui.IsHovered(rect.Center, rect.Size);
            if (over) hovered = i;
            _ui.DrawRect(rect.Center, rect.Size, over ? HoverBackground : SlotBackground);
            _ui.DrawBorder(rect.Center, rect.Size, Border.Standard, rows[i].Ready ? ReadyGreen : SlotBorderColor);
            if (lifted && dragged == rows[i].Id) continue;
            _ui.DrawIdIcon(rect.Center - new Vector2(0f, 6f), rect.Size.X - 22f, rows[i].Id, 0f, time);
        }

        _ui.ClearDepthForOverlay();
        for (var i = 0; i < rows.Count; i++)
        {
            var rect = CodexLayout.StudyTileRect(i, canvas);
            _ui.DrawTextMiddle(CountText(rows[i]), new Vector2(rect.Center.X, rect.Bottom - 11f), _ui.CountScale,
                rows[i].Ready ? Rgba.White : DangerRed);
        }
        if (hovered < 0) return;
        var name = Inventory.DisplayName(rows[hovered].Id);
        var panel = CodexLayout.PanelRect(canvas);
        _ui.DrawText(name, new Vector2(panel.Right - CodexLayout.Pad - _ui.TextWidth(name, _ui.CountScale), label.Y),
            _ui.CountScale, Rgba.White);
    }

    // The page's line under the aspect's name, wrapped to the page once per text
    private void DrawWrapped(string text, Vector2 canvas)
    {
        if (!_wrapped.TryGetValue(text, out var lines))
        {
            _wrapScratch.Clear();
            TextWrap.Wrap(text, CodexLayout.PageWidth, span => _ui.MeasureTextWidth(span.ToString(), _ui.CountScale), _wrapScratch);
            _wrapped[text] = lines = _wrapScratch.ToArray();
        }
        for (var i = 0; i < lines.Length; i++)
            _ui.DrawText(lines[i], CodexLayout.DescriptionOrigin(i, canvas), _ui.CountScale, TextDim);
    }

    private string CountText(CodexRow row)
    {
        if (_countTexts.TryGetValue((row.Have, row.Need), out var text)) return text;
        text = $"{row.Have}/{row.Need}";
        _countTexts[(row.Have, row.Need)] = text;
        return text;
    }

    private void RefreshTexts(Inventory inventory)
    {
        if (ReferenceEquals(_textInventory, inventory) && _textVersion == inventory.StudiedVersion) return;
        _textInventory = inventory;
        _textVersion = inventory.StudiedVersion;

        var aspects = AspectRegistry.All;
        _progressTexts = new string[aspects.Count];
        _stageTexts = new string[aspects.Count][];
        _stageHints = new string[aspects.Count][];
        for (var a = 0; a < aspects.Count; a++)
        {
            var aspect = aspects[a];
            _progressTexts[a] = $"{aspect.Studies(inventory.StudiedItems)}/{aspect.Items.Count}";
            _stageTexts[a] = new string[aspect.Stages.Count];
            _stageHints[a] = new string[aspect.Stages.Count];
            for (var s = 0; s < aspect.Stages.Count; s++)
            {
                var stage = aspect.Stages[s];
                var names = new string[stage.Teaches.Count];
                for (var p = 0; p < names.Length; p++) names[p] = stage.Teaches[p].DisplayName;
                _stageTexts[a][s] = string.Join(", ", names);
                _stageHints[a][s] = stage.Studies == 1 ? "1 study" : $"{stage.Studies} studies";
            }
        }
    }

    private static Rgba ColorOf(Aspect aspect) =>
        Rgba.FromFloat(aspect.ColorSrgb.X, aspect.ColorSrgb.Y, aspect.ColorSrgb.Z);
}
