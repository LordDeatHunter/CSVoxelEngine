using System;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Data;
using VoxelEngine.Items;
using VoxelEngine.UI;
using VoxelEngine.UI.Forge;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// A work station's recipe list, in the crafting card's dress: the panel frame with its seam, the station's name,
/// a line naming the input stacked on it, a grid of recipe cards (the result's icon and rarity-colored name, the input and hits
/// it takes) with a hover look and the picked one framed, and CLOSE. Every rectangle comes from <see cref="ForgeLayout"/>, which the clicks read too. Draws
/// through the <see cref="UIRenderer"/> primitives. Render thread only.
/// </summary>
internal sealed class ForgeRenderer
{
    private const float CardIcon = 36f;
    private const float Margin = 10f;

    private readonly UIRenderer _ui;

    internal ForgeRenderer(UIRenderer ui) => _ui = ui;

    /// <summary>Draws the list <paramref name="view"/> holds; <paramref name="time"/> and
    /// <paramref name="headingDegrees"/> pick an animated icon's frame.</summary>
    internal void Draw(ForgeView view, float time, float headingDegrees)
    {
        var canvas = _ui.ScreenSize;
        _ui.DrawPanelFrame(ForgeLayout.Panel(canvas));

        var title = ForgeLayout.Title(canvas);
        _ui.DrawTextCenteredY(view.Title, title.Left, title.Center.Y, _ui.HeadScale, AccentAmber);
        if (view.Kind == ForgeListKind.Metals)
        {
            DrawMetals(view, canvas, time, headingDegrees);
            DrawCloseButton(ForgeLayout.CloseButton(canvas));
            return;
        }

        var metal = Inventory.DisplayName(view.PricedInputId);
        var line = ForgeLayout.StackLine(canvas);
        using var _ = _ui.UseFont(UiFont.Body);
        var station = view.Title.ToLowerInvariant();
        _ui.TextBlocks.Draw(view.Pool
                ? $"{metal} x{view.InputCount} in the {station}: pick one, then hold the left button to shape it"
                : view.ExtraCount > 0
                    ? $"{metal} x{view.InputCount} and {Inventory.DisplayName(view.ExtraId)} x{view.ExtraCount} on the {station}"
                    : $"{metal} x{view.InputCount} on the {station}", line, _ui.CountScale, TextDim, middle: true);

        var recipes = view.Recipes;
        if (recipes.Count == 0)
        {
            var grid = ForgeLayout.Grid(canvas);
            _ui.TextBlocks.Draw($"Not enough {metal} for any recipe yet: stack more on the {view.Title.ToLowerInvariant()}",
                grid, _ui.CountScale, TextDim, TextAlign.Center);
        }
        else
        {
            // The icons draw with depth; the pass's one depth clear has to come first
            _ui.EnsureDepthCleared();
            var shown = Math.Min(recipes.Count, ForgeLayout.Capacity(canvas));
            for (var i = 0; i < shown; i++)
                DrawCard(ForgeLayout.Card(i, canvas), i, recipes[i], metal, recipes[i].ResultId == view.SelectedResultId,
                    view.Affords(recipes[i]), view.Hover, time, headingDegrees);
        }

        DrawCloseButton(ForgeLayout.CloseButton(canvas));
    }

    // A smeltery's metal list: a line saying what a pick does, then one card per molten metal (its ingot's icon, its
    // name and molten ml), the picked one framed
    private void DrawMetals(ForgeView view, Vector2 canvas, float time, float headingDegrees)
    {
        var line = ForgeLayout.StackLine(canvas);
        using var _ = _ui.UseFont(UiFont.Body);
        _ui.TextBlocks.Draw("Pick the metal its faucets pour", line, _ui.CountScale, TextDim, middle: true);
        var grid = ForgeLayout.Grid(canvas);
        if (view.Metals.Count == 0)
        {
            _ui.TextBlocks.Draw("Nothing molten yet: charge it with metal and light it", grid, _ui.CountScale, TextDim,
                TextAlign.Center);
            return;
        }
        _ui.EnsureDepthCleared();
        var shown = Math.Min(view.Metals.Count, ForgeLayout.Capacity(canvas));
        for (var i = 0; i < shown; i++)
        {
            var metal = view.Metals[i];
            var card = ForgeLayout.Card(i, canvas);
            var hovered = view.Hover is { } p && card.Contains(p);
            _ui.Bevel.Tile(card, metal.MaterialId == view.SelectedMaterial ? AccentAmber : null, hovered);
            var iconCenter = new Vector2(card.Left + Margin + CardIcon * 0.5f, card.Center.Y);
            if (ContentRegistry.IconOfMaterial(metal.MaterialId) is var icon and not 0)
                _ui.DrawIdIcon(iconCenter, CardIcon, icon, headingDegrees, time);
            var textLeft = iconCenter.X + CardIcon * 0.5f + Margin;
            var textWidth = card.Right - Margin - textLeft;
            var name = ContentRegistry.MoltenMaterialById(metal.MaterialId)?.MetalName ?? "?";
            _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, textWidth), textLeft, card.Center.Y - 11f,
                _ui.CountScale, Rgba.White);
            _ui.DrawTextCenteredY(_ui.FittedText($"{metal.MoltenMl} ml molten", _ui.CountScale, textWidth), textLeft,
                card.Center.Y + 11f, _ui.CountScale, TextDim);
        }
    }

    // A card whose recipe the stack cannot pay for (a pool station's, or one whose second input is short) prices it in red
    private void DrawCard(UiRect card, int index, WorkRecipe recipe, string metal, bool picked, bool affordable,
        Vector2? hover, float time, float headingDegrees)
    {
        var hovered = hover is { } p && card.Contains(p);
        // The recipe already picked on the station keeps a amber outline
        _ui.Bevel.Tile(card, picked ? AccentAmber : null, hovered);

        var style = RarityStyle.Of(Rarities.Of(recipe.ResultId, null));
        _ui.Chrome.DrawRow(card.Center, card.Size, style, time, index);
        _ui.DrawRect(new Vector2(card.Left + 4f, card.Center.Y), new Vector2(4f, card.Size.Y - 8f), style.AccentOr(SlotBorderColor));

        var iconCenter = new Vector2(card.Left + Margin + CardIcon * 0.5f, card.Center.Y);
        _ui.DrawIdIcon(iconCenter, CardIcon, recipe.ResultId, headingDegrees, time);

        var textLeft = iconCenter.X + CardIcon * 0.5f + Margin;
        var textWidth = card.Right - Margin - textLeft;
        var name = Inventory.DisplayName(recipe.ResultId);
        if (recipe.ResultCount > 1) name += $" x{recipe.ResultCount}";
        var costColor = affordable ? TextDim : DangerRed;
        if (recipe.ExtraId == 0)
        {
            _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, textWidth), textLeft, card.Center.Y - 11f,
                _ui.CountScale, style.Color);
            _ui.DrawTextCenteredY(_ui.FittedText($"{recipe.Hits} hits, {recipe.InputCount} {metal}", _ui.CountScale, textWidth),
                textLeft, card.Center.Y + 11f, _ui.CountScale, costColor);
            return;
        }

        // A second input takes a third line: the hits move to the right of the name, so each input keeps its whole name
        var hits = $"{recipe.Hits} hits";
        var hitsWidth = _ui.MeasureTextWidth(hits, _ui.CountScale);
        _ui.DrawTextCenteredY(_ui.FittedText(name, _ui.CountScale, textWidth - hitsWidth - Margin), textLeft,
            card.Center.Y - 16f, _ui.CountScale, style.Color);
        _ui.DrawTextCenteredY(hits, card.Right - Margin - hitsWidth, card.Center.Y - 16f, _ui.CountScale, TextDim);
        _ui.DrawTextCenteredY(_ui.FittedText($"{recipe.InputCount} {metal}", _ui.CountScale, textWidth), textLeft,
            card.Center.Y, _ui.CountScale, costColor);
        _ui.DrawTextCenteredY(
            _ui.FittedText($"+ {recipe.ExtraCount} {Inventory.DisplayName(recipe.ExtraId)}", _ui.CountScale, textWidth),
            textLeft, card.Center.Y + 16f, _ui.CountScale, costColor);
    }

    private void DrawCloseButton(UiRect rect) => _ui.Bevel.Button(rect, "CLOSE", true, SlotBorderColor);
}
