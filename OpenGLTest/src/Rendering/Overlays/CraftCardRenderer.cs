using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The crafting card on the [E] panel's crafting page, under the recipe list: its draw and its hit-tests, which share
/// the one layout cache, so a click reads exactly the geometry that was drawn. The title is the display font, the
/// wrapped lines (makes, ingredients, status) the body font, measured with the same faces they draw in. Render thread
/// only.
/// </summary>
internal sealed class CraftCardRenderer
{
    private readonly GL _gl;
    private readonly UIRenderer _ui;

    // Crafting card text measures, bound once in the constructor so neither the cache nor a
    // frame ever allocates a delegate; the "Batch" label is measured once for the same reason.
    private readonly TextMeasure _measureHead;
    private readonly TextMeasure _measureBody;
    private readonly float _batchLabelWidth;
    // The crafting card's wrapped layout, rebuilt only when its screen, recipe or status changes;
    // its Current is also what CraftHitAt hits, so a click reads the geometry that was drawn.
    private readonly CraftCardLayoutCache _craftLayouts;

    internal CraftCardRenderer(GL gl, UIRenderer ui)
    {
        _gl = gl;
        _ui = ui;

        if (_ui.DisplayFont is { } font && _ui.BodyFont is { } body)
        {
            var headScale = _ui.HeadScale;
            var countScale = _ui.CountScale;
            _measureHead = s => font.MeasureSize(s, headScale).X;
            _measureBody = s => body.MeasureSize(s, countScale).X;
            _batchLabelWidth = body.MeasureSize("Batch".AsSpan(), countScale).X;
        }
        else
        {
            // No font: everything lays out as one line, and DrawText draws nothing anyway.
            _measureHead = static _ => 0f;
            _measureBody = static _ => 0f;
            _batchLabelWidth = 44f;
        }
        _craftLayouts = new CraftCardLayoutCache(_measureHead, _measureBody, _batchLabelWidth);
    }

    /// <summary>
    /// This frame's crafting card layout, or null (and the cache cleared, so a stale layout is
    /// never hit-tested) when no recipe is open.
    /// </summary>
    private CraftCardLayout? CraftLayoutFor(Inventory inventory, InventoryView view)
    {
        if (view.Craft.Recipe is not { } recipe)
        {
            _craftLayouts.Clear();
            return null;
        }
        return _craftLayouts.Get(_ui.ScreenSize, recipe, view.Craft.StatusLine(inventory));
    }

    /// <summary>
    /// Which crafting control sits under a window-pixel point, if any. Hits the layout that was
    /// last drawn, so a click can never disagree with the pixels; a layout that no longer matches
    /// the open recipe or the canvas size hits nothing.
    /// </summary>
    internal CraftHit CraftHitAt(Vector2 point, InventoryView view)
    {
        point = _ui.ToCanvas(point);
        var layout = _craftLayouts.Current;
        if (layout == null || view.Craft.Recipe == null
            || !ReferenceEquals(layout.Recipe, view.Craft.Recipe) || layout.Screen != _ui.ScreenSize)
            return new CraftHit(CraftHitKind.None);
        return layout.HitAt(point, layout.ClampScroll(view.CraftScrollOffset));
    }

    /// <summary>Whether a window-pixel point lies on the last drawn crafting card.</summary>
    internal bool IsOverCraftCard(Vector2 windowPoint) =>
        _craftLayouts.Current?.Contains(_ui.ToCanvas(windowPoint)) ?? false;

    /// <summary>Clamps a crafting card scroll offset against the last drawn layout (0 without one).</summary>
    internal float ClampCraftScroll(float offset) => _craftLayouts.Current?.ClampScroll(offset) ?? 0f;

    /// <summary>A square stepper or max box: a small beveled button, flat and dim while disabled.</summary>
    private void DrawBoxButton(Vector2 center, Vector2 size, string label, bool enabled = true) =>
        _ui.Bevel.Button(new UiRect(center, size), label, enabled, SlotBorderColor);

    internal void DrawCraftDetail(Inventory inventory, InventoryView view, float time, float headingDegrees)
    {
        var top = CraftCardLayout.TopFor(_ui.ScreenSize);
        var layout = CraftLayoutFor(inventory, view);
        if (layout == null)
        {
            var width = CraftCardLayout.WidthFor(_ui.ScreenSize);
            var card = UiRect.FromTopLeft(new Vector2(CraftCardLayout.LeftFor(_ui.ScreenSize), top),
                new Vector2(width, CraftCardLayout.EmptyHeight));
            _ui.Bevel.Card(card);
            var text = UiRect.FromTopLeft(new Vector2(card.Left + CraftCardLayout.Pad, card.Top + CraftCardLayout.Pad),
                new Vector2(card.Size.X - 2f * CraftCardLayout.Pad, card.Size.Y - 2f * CraftCardLayout.Pad));
            using var _ = _ui.UseFont(UiFont.Body);
            _ui.TextBlocks.Draw("Pick a recipe above, choose its items and press CRAFT.", text, _ui.CountScale,
                TextDim, TextAlign.Center, middle: true);
            return;
        }

        var scroll = layout.ClampScroll(view.CraftScrollOffset);
        _ui.Bevel.Card(new UiRect(layout.CardCenter, layout.CardSize));

        if (layout.Overflows)
        {
            // Same idiom as DrawInventoryPanel's row loop: DrawInventoryPanel already ran
            // EnsureDepthCleared before its own list scissor, so the spinning icons' latched
            // depth clear never happens under this scissor. Nothing may return from inside.
            var viewport = layout.Viewport;
            var (sx, sy, sw, sh) = UiCanvas.ScissorRect(new Vector2(viewport.Left, viewport.Top) + _ui.OverlayOffset,
                viewport.Size, _ui.Scale, _ui.WindowSize, _ui.FramebufferSize);
            _gl.Enable(EnableCap.ScissorTest);
            _gl.Scissor(sx, sy, (uint)sw, (uint)sh);
        }
        try
        {
            DrawCraftContent(inventory, view, layout, scroll, time, headingDegrees);
        }
        finally
        {
            if (layout.Overflows) _gl.Disable(EnableCap.ScissorTest);
        }

        if (layout.Overflows)
        {
            var track = layout.TrackRect();
            _ui.Bevel.Draw(new UiRect(track.Center, track.Size), Bevels.Inset with { Chamfer = 0 });
            var thumb = layout.ThumbRect(scroll);
            _ui.Bevel.Draw(new UiRect(thumb.Center, thumb.Size), Bevels.ScrollThumb with { Chamfer = 0 });
        }
    }

    /// <summary>The crafting card's content, every Y read from the layout and offset by the scroll.</summary>
    private void DrawCraftContent(Inventory inventory, InventoryView view, CraftCardLayout layout,
        float scroll, float time, float headingDegrees)
    {
        var session = view.Craft;
        var recipe = layout.Recipe;
        var ready = session.IsReady(inventory);
        var cardCenterX = layout.CardCenter.X;

        var iconCenter = layout.IconCenter(scroll);
        var spin = time * 0.9f;
        if (ItemRegistry.IsItem(recipe.ResultId))
            _ui.DrawItemIcon(iconCenter, CraftCardLayout.ResultItemIcon, recipe.ResultId, spin);
        else
            _ui.DrawBlockIconSpinning(iconCenter, CraftCardLayout.ResultBlockIcon, recipe.ResultId, spin);

        var textX = layout.TextX;
        var titleY = layout.ContentY(layout.TitleY, scroll);
        for (var k = 0; k < layout.TitleLines.Length; k++)
            _ui.DrawText(layout.TitleLines[k], new Vector2(textX, titleY + k * CraftCardLayout.TitleLineH),
                _ui.HeadScale, Rgba.White);
        var makesY = layout.ContentY(layout.MakesY, scroll);
        var batchTextY = layout.ContentY(layout.BatchTextY, scroll);
        using (_ui.UseFont(UiFont.Body))
        {
            for (var k = 0; k < layout.MakesLines.Length; k++)
                _ui.DrawText(layout.MakesLines[k], new Vector2(textX, makesY + k * CraftCardLayout.BodyLineH),
                    _ui.CountScale, TextDim);
            _ui.DrawText("Batch", new Vector2(textX, batchTextY), _ui.CountScale, TextDim);
        }
        var batchMinus = layout.BatchMinusCenter(scroll);
        var batchPlus = layout.BatchPlusCenter(scroll);
        var batchMax = layout.BatchMaxCenter(scroll);
        var stepSize = new Vector2(CraftCardLayout.StepBox);
        DrawBoxButton(batchMinus, stepSize, "-", session.CanDecreaseBatch);
        _ui.DrawTextMiddle(session.Batch.ToString(), layout.BatchCountCenter(scroll) with { Y = batchMinus.Y },
            _ui.CountScale, Rgba.White);
        DrawBoxButton(batchPlus, stepSize, "+", session.CanIncreaseBatch(inventory));
        DrawBoxButton(batchMax, new Vector2(CraftCardLayout.MaxButtonW, CraftCardLayout.StepBox), "max",
            session.CanSetBatchToMax(inventory));

        var separator = layout.Separator(scroll);
        _ui.DrawRect(separator.Center, separator.Size, SlotBorderColor);

        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var ing = layout.Ingredients[i];
            _ui.Bevel.Inset(layout.IngredientCard(i, scroll));

            var need = session.NeedAt(i);
            var fed = session.FedAt(i);
            var ingTitleY = layout.ContentY(ing.TitleY, scroll);
            var titleLines = layout.IngredientTitleLines[i];
            using (_ui.UseFont(UiFont.Body))
                for (var k = 0; k < titleLines.Length; k++)
                    _ui.DrawText(titleLines[k], new Vector2(layout.IngLeft, ingTitleY + k * CraftCardLayout.IngTitleLineH),
                        _ui.CountScale, Rgba.White);

            var bar = layout.IngBar(i, scroll);
            _ui.DrawRect(bar.Center, bar.Size, Bevels.Inset.Outline);
            var fill = MathUtils.Clamp01(need > 0 ? fed.Count / (float)need : 1f);
            if (fill > 0f)
                _ui.DrawRect(new Vector2(bar.Left + bar.Size.X * fill * 0.5f, bar.Center.Y),
                    bar.Size with { X = bar.Size.X * fill }, fill >= 1f ? ReadyGreen : AccentAmber);

            var fedIcon = layout.FedIconCenter(i, scroll);
            if (fed.MemberId != 0)
                _ui.DrawIdIcon(fedIcon, CraftCardLayout.FedIcon, fed.MemberId, headingDegrees, time);
            else
                _ui.DrawTextMiddle("?", fedIcon, _ui.CountScale, TextDim);

            var minus = layout.IngMinusCenter(i, scroll);
            var plus = layout.IngPlusCenter(i, scroll);
            using (_ui.UseFont(UiFont.Body))
                _ui.DrawTextCenteredY(_ui.FitText($"{fed.Count} / {need} {(recipe.Ingredients[i].IsTool ? "uses" : "fed")}", _ui.CountScale, layout.FedTextWidth(i, scroll)),
                    layout.FedTextLeft(i, scroll), fedIcon.Y, _ui.CountScale,
                    fed.Count >= need ? ReadyGreen : Rgba.White);
            // An ingredient only one item fits feeds itself, so it has no steppers
            if (recipe.Ingredients[i].HasAlternatives)
            {
                var ingStep = new Vector2(CraftCardLayout.IngStepBox);
                DrawBoxButton(minus, ingStep, "-");
                DrawBoxButton(plus, ingStep, "+");
            }

            var members = recipe.Ingredients[i].AcceptedIds;
            var picked = fed.MemberId;
            const float chipSize = CraftCardLayout.ChipSize;
            for (var c = 0; c < ing.MemberCount; c++)
            {
                var chipC = layout.ChipCenter(i, c, scroll);
                var owned = inventory.CountFor(members[c]);
                var isPicked = picked != 0 && picked == members[c];
                _ui.Bevel.Draw(new UiRect(chipC, new Vector2(chipSize)),
                    isPicked ? Bevels.ChipOn : owned > 0 ? Bevels.Chip : Bevels.Inset);
                _ui.DrawIdIcon(layout.ChipIconCenter(i, c, scroll), CraftCardLayout.ChipIcon, members[c], headingDegrees,
                    time);
                var ownedText = owned.ToString();
                if (_ui.Font != null)
                {
                    var size = _ui.Font.MeasureSize(ownedText.AsSpan(), _ui.CountScale);
                    _ui.DrawText(ownedText, layout.ChipCountCorner(i, c, scroll) - size, _ui.CountScale,
                        owned > 0 ? Rgba.White : TextDim);
                }
            }
        }

        var statusY = layout.ContentY(layout.StatusY, scroll);
        var statusColor = ready ? ReadyGreen : AccentAmber;
        using (_ui.UseFont(UiFont.Body))
            for (var k = 0; k < layout.StatusLines.Length; k++)
                _ui.DrawTextCentered(layout.StatusLines[k], cardCenterX, statusY + k * CraftCardLayout.StatusLineH,
                    _ui.CountScale, statusColor);

        var total = recipe.ResultCount * session.Batch;
        _ui.Bevel.Button(new UiRect(layout.ButtonCenter(scroll), layout.ButtonSize),
            session.Batch > 1 ? $"CRAFT  x{total}" : "CRAFT", ready, ReadyGreen);
    }
}
