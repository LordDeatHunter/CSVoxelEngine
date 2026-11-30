using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Quests;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.Quests;
using VoxelEngine.UI;
using VoxelEngine.UI.Map;
using VoxelEngine.UI.Quests;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The [P] quest book: a dark grid backdrop, the edges between visible quests (green into a complete
/// quest, dusty brown into an open one), the nodes (a hex or circle frame tinted by state, a check badge on
/// a complete one, a amber ring on the selected one, the quest's icon inside), the header with the tally,
/// the controls hint and, for the selected quest, the details panel. Positions come from
/// <see cref="QuestBookLayout"/>, which the clicks read too; also draws the quest-complete toast card.
/// Owns the node textures. Render thread only.
/// </summary>
internal sealed class QuestBookRenderer : IDisposable
{
    private static readonly Rgba Backdrop = new(36, 42, 54);
    private static readonly Rgba GridLine = new(255, 255, 255, 14);
    private static readonly Rgba EdgeOpen = new(122, 96, 96);
    private static readonly Rgba EdgeDone = new(110, 200, 96);
    private static readonly Rgba NodeOpen = Rgba.Gray(0.62f);
    private static readonly Rgba NodeDone = Rgba.Gray(0.95f);
    private static readonly Rgba NodeHover = Rgba.White;
    private static readonly Rgba NodeLocked = Rgba.Gray(0.3f);
    private static readonly Rgba LockedShade = new(8, 10, 14, 175);
    private const float PanelPad = 18f;
    private const float RowHeight = 34f;
    private const float RowIcon = 26f;
    private const float WrapLineHeight = 24f;
    private const float TrackerWidth = 320f;
    private const float TrackerRow = 28f;
    private const float TrackerIcon = 20f;
    private const float TrackerPad = 8f;
    private const float TrackerGap = 8f;

    private readonly GL _gl;
    private readonly UIRenderer _ui;
    private readonly uint _circleTexture;
    private readonly uint _hexTexture;
    private readonly uint _checkTexture;
    private readonly List<string> _wrapScratch = [];

    /// <summary>The round node frame, a white disc other pages tint (the codex's aspect dots, the workbench's sockets).</summary>
    internal uint CircleTexture => _circleTexture;

    internal QuestBookRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;
        _circleTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/quest_node_circle.png");
        _hexTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/quest_node_hex.png");
        _checkTexture = TextureLoader.LoadFromFile(gl, "assets/textures/ui/quest_check.png");
    }

    /// <summary>Draws the book over the whole canvas; <paramref name="time"/> animates item icons.</summary>
    internal void Draw(QuestBookView view, QuestLog log, float time)
    {
        var canvas = _ui.ScreenSize;
        var book = log.Book;
        var hovered = view.Hover is { } pointer && !view.Dragging
            ? QuestBookLayout.NodeAt(log, view.Camera, canvas, pointer)
            : null;
        DrawGraph(book, view.Camera, log.IsVisible, log.IsComplete, q => q == view.Selected, hovered, time, log.IsPreview,
            log.IsMystery);
        var complete = book.Quests.Count(log.IsComplete);

        var header = QuestBookLayout.Header;
        _ui.DrawTextCenteredY(QuestText.Title, header.X, header.Y, _ui.HeadScale, AccentAmber);
        _ui.DrawTextCenteredY(QuestText.Tally(complete, book.Quests.Count),
            header.X + _ui.TextWidth(QuestText.Title, _ui.HeadScale) + 20f, header.Y, _ui.CountScale, TextDim);
        var hint = QuestBookLayout.Hint(canvas);
        using (_ui.UseFont(UiFont.Body))
            _ui.DrawTextCenteredY(QuestText.Hint, hint.X, hint.Y, _ui.CountScale, TextDim);

        if (view.Selected is { } selected)
            DrawDetails(selected, log, view.Camera, canvas, time);
        if (view.Group is { } group)
            _ui.Groups.Draw(group, time);
    }

    /// <summary>The book's backdrop, grid, labels, parent edges and nodes over the whole canvas: what the quest
    /// book and the DevStudio quest editor both draw. A quest <paramref name="visible"/> refuses is skipped (and so is
    /// every edge to it), one <paramref name="complete"/> accepts draws done (a lit node, a green edge in, a check
    /// badge), one <paramref name="preview"/> accepts draws locked (a dark frame, its icon shaded, a "?"; with no icon
    /// at all when <paramref name="mystery"/> accepts it too), and every one <paramref name="selected"/> accepts gets the
    /// amber ring.</summary>
    internal void DrawGraph(QuestBook book, VoxelEngine.Saves.QuestViewData camera, Func<QuestType, bool> visible,
        Func<QuestType, bool> complete, Func<QuestType, bool> selected, QuestType? hovered, float time,
        Func<QuestType, bool>? preview = null, Func<QuestType, bool>? mystery = null)
    {
        var canvas = _ui.ScreenSize;
        _ui.DrawRect(canvas * 0.5f, canvas, Backdrop);
        DrawGrid(canvas, camera);
        foreach (var label in book.Labels) DrawLabel(label, camera, canvas);

        var edge = QuestConfig.EdgeThickness * camera.Zoom;
        foreach (var quest in book.Quests)
        {
            if (!visible(quest)) continue;
            var to = QuestBookLayout.ToCanvas(quest.Position, camera, canvas);
            foreach (var parent in quest.Parents)
            {
                if (!visible(book.Quests[parent])) continue;
                var from = QuestBookLayout.ToCanvas(book.Quests[parent].Position, camera, canvas);
                DrawLine(from, to, edge, complete(quest) ? EdgeDone : EdgeOpen);
            }
        }

        var size = QuestBookLayout.NodeSize(camera);
        // The 3D block icons depth-test among themselves; one clear before the first
        _ui.EnsureDepthCleared();
        foreach (var quest in book.Quests)
        {
            if (!visible(quest)) continue;
            DrawNode(quest, QuestBookLayout.ToCanvas(quest.Position, camera, canvas), size, complete(quest),
                preview?.Invoke(quest) == true, mystery?.Invoke(quest) == true, selected(quest), quest == hovered,
                camera.Zoom, time);
        }

    }

    // A label's lines, each centered on the label's x, the block centered on its position, scaled with the zoom
    private void DrawLabel(QuestLabel label, VoxelEngine.Saves.QuestViewData camera, Vector2 canvas)
    {
        var cap = QuestLabelStyle.CapHeight(label.Size) * camera.Zoom;
        var step = QuestLabelStyle.LineStep(cap);
        var lines = label.Text.Split('\n');
        var center = QuestBookLayout.ToCanvas(label.Position, camera, canvas);
        var scale = _ui.CapHeightScale(cap);
        var color = QuestLabelStyle.ColorOf(label.Color);
        for (var i = 0; i < lines.Length; i++)
            _ui.DrawTextMiddle(lines[i], center + new Vector2(0f, (i - (lines.Length - 1) * 0.5f) * step), scale, color);
    }

    /// <summary>The canvas rectangle a label's text covers, for the editor's hit test and selection outline.</summary>
    internal UiRect LabelBounds(QuestLabel label, VoxelEngine.Saves.QuestViewData camera, Vector2 canvas)
    {
        var cap = QuestLabelStyle.CapHeight(label.Size) * camera.Zoom;
        var lines = label.Text.Split('\n');
        var scale = _ui.CapHeightScale(cap);
        var width = lines.Max(line => _ui.TextWidth(line, scale));
        var height = (lines.Length - 1) * QuestLabelStyle.LineStep(cap) + cap * 1.6f;
        return new UiRect(QuestBookLayout.ToCanvas(label.Position, camera, canvas), new Vector2(width + 8f, height));
    }

    // A faint grid that pans and zooms with the book; dropped once its lines would crowd together
    private void DrawGrid(Vector2 canvas, VoxelEngine.Saves.QuestViewData camera)
    {
        var step = QuestConfig.GridSpacing * camera.Zoom;
        if (step < 24f) return;
        var origin = QuestBookLayout.ToCanvas(Vector2.Zero, camera, canvas);
        var startX = origin.X - MathF.Floor(origin.X / step) * step;
        var startY = origin.Y - MathF.Floor(origin.Y / step) * step;
        for (var x = startX; x < canvas.X; x += step)
            _ui.DrawRect(new Vector2(x, canvas.Y * 0.5f), new Vector2(1f, canvas.Y), GridLine);
        for (var y = startY; y < canvas.Y; y += step)
            _ui.DrawRect(new Vector2(canvas.X * 0.5f, y), new Vector2(canvas.X, 1f), GridLine);
    }

    /// <summary>A thick segment: the unit square stretched along the line and turned to its angle.</summary>
    internal void DrawLine(Vector2 from, Vector2 to, float thickness, Rgba color)
    {
        var delta = to - from;
        var length = delta.Length();
        if (length < 1f) return;
        var model = Matrix4x4.CreateScale(length, thickness, 1f)
                    * Matrix4x4.CreateRotationZ(MathF.Atan2(delta.Y, delta.X))
                    * Matrix4x4.CreateTranslation((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f, 0f);
        _ui.DrawMesh(_ui.UnitSquare, model, color);
    }

    private void DrawNode(QuestType quest, Vector2 center, float size, bool done, bool locked, bool mystery, bool selected,
        bool hovered, float zoom, float time)
    {
        var frame = quest.Shape == QuestShape.Hex ? _hexTexture : _circleTexture;
        if (selected)
            _ui.DrawTexture(center, new Vector2(size * 1.18f), frame, AccentAmber);
        _ui.DrawTexture(center, new Vector2(size), frame,
            hovered ? NodeHover : done ? NodeDone : locked ? NodeLocked : NodeOpen);
        var icon = QuestConfig.NodeIconSize * zoom;
        // A mystery shows only the "?", so its icon gives nothing away
        if (!mystery) _ui.DrawQuestIcon(center, icon, quest, time);
        if (locked)
        {
            // A locked preview: the icon shaded over and a "?" on top; 3D icons wrote depth, so clear it for the shade
            _ui.ClearDepthForOverlay();
            _ui.DrawRect(center, new Vector2(icon), LockedShade);
            _ui.DrawTextMiddle("?", center, _ui.HeadScale * zoom, Rgba.White);
        }
        if (done)
        {
            var badge = size * 0.38f;
            _ui.DrawTexture(center + new Vector2(size * 0.36f, -size * 0.36f), new Vector2(badge), _checkTexture);
        }
    }

    private void DrawDetails(QuestType quest, QuestLog log, VoxelEngine.Saves.QuestViewData camera, Vector2 canvas, float time)
    {
        var panel = QuestBookLayout.Details(canvas);
        // Node icons wrote depth where the panel now covers them; the panel's own icons must draw over
        _ui.ClearDepthForOverlay();
        _ui.DrawPanelFrame(panel, opaque: true);
        var left = panel.Left + PanelPad;
        var width = panel.Size.X - PanelPad * 2f;
        var y = panel.Top + PanelPad + 16f;

        // A mystery preview names nothing: no icon, "???" for its title
        var mystery = log.IsMystery(quest);
        if (mystery)
            _ui.DrawTextMiddle("?", new Vector2(left + 20f, y + 4f), _ui.HeadScale, Rgba.White);
        else
            _ui.DrawQuestIcon(new Vector2(left + 20f, y + 4f), 40f, quest, time);
        var title = _ui.FitLine(mystery ? QuestText.Unknown : quest.Title, _ui.HeadScale, width - 56f);
        _ui.DrawTextCenteredY(title.Text, left + 52f, y, title.Scale, AccentAmber);
        using var _ = _ui.UseFont(UiFont.Body);
        var done = log.IsComplete(quest);
        if (log.IsPreview(quest))
        {
            DrawLockedDetails(quest, log, left, y, width);
            return;
        }
        _ui.DrawTextCenteredY(done ? QuestText.Complete : QuestText.InProgress, left + 52f, y + 26f, _ui.CountScale,
            done ? ReadyGreen : TextDim);
        y += 64f;

        y = DrawWrapped(quest.Description, left, y, width, Rgba.White) + 14f;
        _ui.DrawRect(new Vector2(panel.Center.X, y), new Vector2(width, 2f), AccentAmber);
        y += 22f;
        using (_ui.UseFont(UiFont.Display))
            _ui.DrawTextCenteredY(quest.AnyOf ? QuestText.RequirementsAnyOf : QuestText.Requirements, left, y,
                _ui.CountScale, AccentAmber);
        y += 28f;

        if (!quest.Readable && !done)
        {
            DrawWrapped(QuestText.Hidden, left, y - 8f, width, TextDim);
            return;
        }
        for (var r = 0; r < quest.Requirements.Count; r++)
        {
            var requirement = quest.Requirements[r];
            var have = log.ProgressOf(quest, r);
            var met = have >= requirement.Count;
            // An unlock shows no item: naming one would give away what to study
            if (requirement.Entity == null && !requirement.Unlock)
                _ui.DrawIdIcon(new Vector2(left + RowIcon * 0.5f, y), RowIcon, requirement.Id, 0f, time);
            var progress = QuestText.Progress(have, requirement.Count);
            var progressWidth = _ui.TextWidth(progress, _ui.CountScale);
            // A line too long for the row wraps under itself instead of being cut off
            _wrapScratch.Clear();
            TextWrap.Wrap(QuestText.Line(requirement), width - RowIcon - progressWidth - 24f,
                line => _ui.MeasureTextWidth(line.ToString(), _ui.CountScale), _wrapScratch);
            for (var l = 0; l < _wrapScratch.Count; l++)
                _ui.DrawTextCenteredY(_wrapScratch[l], left + RowIcon + 10f, y + l * WrapLineHeight, _ui.CountScale,
                    met ? ReadyGreen : Rgba.White);
            _ui.DrawTextCenteredY(progress, panel.Right - PanelPad - progressWidth, y, _ui.CountScale, met ? ReadyGreen : TextDim);
            y += RowHeight + Math.Max(0, _wrapScratch.Count - 1) * WrapLineHeight;
        }
        DrawEquipButton(quest, log, camera, canvas);
    }

    // A locked preview's panel: "Locked" and the parents still to finish (a parent not shown yet reads "???"); the
    // description and the requirements stay hidden until it unlocks
    private void DrawLockedDetails(QuestType quest, QuestLog log, float left, float y, float width)
    {
        _ui.DrawTextCenteredY(QuestText.Locked, left + 52f, y + 26f, _ui.CountScale, TextDim);
        y += 64f;
        _ui.DrawTextCenteredY(QuestText.FinishFirst, left, y, _ui.CountScale, AccentAmber);
        y += 28f;
        foreach (var index in quest.Parents)
        {
            var parent = log.Book.Quests[index];
            if (log.IsComplete(parent)) continue;
            var name = log.IsVisible(parent) && !log.IsMystery(parent) ? parent.Title : QuestText.Unknown;
            _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, width), left, y, _ui.CountScale, Rgba.White);
            y += RowHeight;
        }
    }

    private void DrawEquipButton(QuestType quest, QuestLog log, VoxelEngine.Saves.QuestViewData camera, Vector2 canvas)
    {
        var equipped = QuestTracker.IsEquipped(camera, quest);
        if (!equipped && !QuestTracker.CanEquip(log, quest)) return;
        _ui.DrawButton(QuestBookLayout.EquipButton(canvas), equipped ? QuestText.Unequip : QuestText.Equip, true,
            equipped ? AccentAmber : ReadyGreen);
    }

    /// <summary>
    /// The equipped quest's requirements under the minimap (icon, line and progress per row, green once met), with
    /// no title or description. A requirement too long for its row wraps under itself and the row grows to fit, so no
    /// line is ever cut. Nothing draws when no quest is equipped; a finished one is unequipped on the way.
    /// </summary>
    internal void DrawTracker(QuestLog log, VoxelEngine.Saves.QuestViewData camera, float time)
    {
        if (QuestTracker.Current(log, camera) is not { } quest) return;
        using var _ = _ui.UseFont(UiFont.Body);
        var minimap = MapLayout.Minimap(_ui.ScreenSize);
        var width = MathF.Max(minimap.Size.X, TrackerWidth);
        var rows = quest.Requirements.Count;
        var textLeftOffset = TrackerPad + TrackerIcon + 8f;

        // Each row as tall as its wrapped line, then the panel as tall as the rows
        Span<float> heights = stackalloc float[rows];
        var total = TrackerPad * 2f;
        for (var r = 0; r < rows; r++)
        {
            var progressWidth = _ui.TextWidth(QuestText.Progress(log.ProgressOf(quest, r), quest.Requirements[r].Count),
                _ui.CountScale);
            var block = _ui.TextBlocks.Measure(QuestText.Line(quest.Requirements[r]),
                width - textLeftOffset - TrackerPad - progressWidth - 8f, float.PositiveInfinity, _ui.CountScale);
            heights[r] = MathF.Max(TrackerRow, block.Height + 4f);
            total += heights[r];
        }
        var panel = UiRect.FromTopLeft(new Vector2(minimap.Right - width, minimap.Bottom + TrackerGap), new Vector2(width, total));
        _ui.Bevel.Draw(panel, Bevels.Panel with { FillTop = TrackerFill, FillBottom = TrackerFill, Chamfer = 1 });
        _ui.EnsureDepthCleared();
        var top = panel.Top + TrackerPad;
        for (var r = 0; r < rows; r++)
        {
            var requirement = quest.Requirements[r];
            var have = log.ProgressOf(quest, r);
            var met = have >= requirement.Count;
            var left = panel.Left + TrackerPad;
            var firstLine = top + TrackerRow * 0.5f;
            if (requirement.Entity == null)
                _ui.DrawIdIcon(new Vector2(left + TrackerIcon * 0.5f, firstLine), TrackerIcon, requirement.Id, 0f, time);
            var progress = QuestText.Progress(have, requirement.Count);
            var progressWidth = _ui.TextWidth(progress, _ui.CountScale);
            var textLeft = panel.Left + textLeftOffset;
            var lineBox = UiRect.FromTopLeft(new Vector2(textLeft, top + (TrackerRow - _ui.TextBlocks.LineHeightPerScale
                    * _ui.CountScale) * 0.5f), new Vector2(panel.Right - TrackerPad - progressWidth - 8f - textLeft, heights[r]));
            _ui.TextBlocks.Draw(QuestText.Line(requirement), lineBox, _ui.CountScale, met ? ReadyGreen : Rgba.White);
            _ui.DrawTextCenteredY(progress, panel.Right - TrackerPad - progressWidth, firstLine, _ui.CountScale,
                met ? ReadyGreen : TextDim);
            top += heights[r];
        }
    }

    // The tracker's fill: a dark wash, translucent so the world reads through
    private static readonly Rgba TrackerFill = new(14, 12, 18, 170);

    // Word-wrapped text from its top-left; returns the y under the last line
    private float DrawWrapped(string text, float left, float top, float width, Rgba color)
    {
        if (string.IsNullOrEmpty(text)) return top;
        var scale = _ui.CountScale;
        _wrapScratch.Clear();
        TextWrap.Wrap(text, width, line => _ui.MeasureTextWidth(line.ToString(), scale), _wrapScratch);
        var y = top;
        foreach (var line in _wrapScratch)
        {
            _ui.DrawTextCenteredY(line, left, y + 9f, scale, color);
            y += WrapLineHeight;
        }
        return y;
    }

    /// <summary>The bottom-right quest-complete card <paramref name="toasts"/> has on screen, slid and faded by its phase.</summary>
    internal void DrawToast(QuestToastQueue toasts, float time)
    {
        if (toasts.Current is not { } quest || toasts.Alpha <= 0f) return;
        var canvas = _ui.ScreenSize;
        var size = new Vector2(QuestConfig.ToastWidth, QuestConfig.ToastHeight);
        var slide = toasts.Slide * (size.X + QuestConfig.ToastMarginRight);
        var card = new UiRect(canvas - new Vector2(QuestConfig.ToastMarginRight, QuestConfig.ToastMarginBottom) - size * 0.5f, size);
        _ui.SetOverlay(new Vector2(slide, 0f), toasts.Alpha);
        _ui.ClearDepthForOverlay();
        _ui.Bevel.Raised(card, Bevels.PanelOpaque);
        _ui.DrawRect(new Vector2(card.Left + 8f, card.Center.Y), new Vector2(4f, card.Size.Y - 16f), AccentAmber);
        var iconCenter = new Vector2(card.Left + 16f + 26f, card.Center.Y);
        _ui.DrawTexture(iconCenter, new Vector2(56f), quest.Shape == QuestShape.Hex ? _hexTexture : _circleTexture, NodeDone);
        _ui.DrawQuestIcon(iconCenter, 32f, quest, time);
        var textLeft = iconCenter.X + 40f;
        var textWidth = card.Right - textLeft - 12f;
        _ui.DrawTextCenteredY(QuestText.ToastHeading, textLeft, card.Center.Y - 14f, _ui.CountScale, AccentAmber);
        using (_ui.UseFont(UiFont.Body))
        {
            var title = _ui.FitLine(quest.Title, _ui.CountScale, textWidth);
            _ui.DrawTextCenteredY(title.Text, textLeft, card.Center.Y + 14f, title.Scale, Rgba.White);
        }
        _ui.ClearOverlay();
    }

    public void Dispose()
    {
        _gl.DeleteTexture(_circleTexture);
        _gl.DeleteTexture(_hexTexture);
        _gl.DeleteTexture(_checkTexture);
    }
}
