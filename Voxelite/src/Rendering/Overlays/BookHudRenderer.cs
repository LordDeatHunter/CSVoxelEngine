using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Book;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.Widgets;
using static VoxelEngine.UI.UiTheme;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// The Codex Arcana's share of the HUD: the prompt for the thing the book is pointed at
/// (<see cref="BookPrompt"/>, over the crosshair, clear of the raised book) with the hold's fill under it, the "aspect learned" card in the aspect's own color
/// (<see cref="LearnedToasts"/>), and the aspects line of the look-at label (<see cref="LookAspects"/>).
/// </summary>
internal sealed class BookHudRenderer(UIRenderer ui)
{
    private const float PromptAboveCrosshair = 64f;
    private const float FillWidth = 132f;
    private const float FillHeight = 4f;
    private const float CardWidth = 300f;
    private const float CardHeight = 68f;
    private const float CardShare = 0.27f;
    // From the card's left edge to its text (the color bar, the icon, a gap), and the room right of the text
    private const float CardTextLeft = 78f;
    private const float CardPadding = 16f;
    private const string LearnedTitle = "ASPECT LEARNED";
    private const float AspectIcon = 32f;
    private const float LearnedIcon = 54f;
    private const float AspectGap = 12f;
    private const float FoodIcon = 24f;
    private const float FoodGap = 4f;
    private const string FoodsTitle = "Eats";

    private static readonly Rgba FillTrack = new(20, 16, 14, 200);
    private static readonly Rgba FillInk = new(0xE0, 0xD6, 0xBA);
    private static Rgba Unstudied => TextDim;

    private readonly Dictionary<int, string> _amounts = new();
    private string? _promptName;
    private (ScanTargetKind Kind, ScanVerdict Verdict, bool Filling) _promptFor;
    private string _prompt = "";
    private string? _alsoFor;
    private string _also = "";

    /// <summary>The prompt line and the fill of the hold under it.</summary>
    internal void DrawPrompt(BookHold hold)
    {
        if (ui.Font == null || hold.Candidate is not { } target) return;
        var name = ScanTargetNames.Of(target);
        var state = (target.Kind, hold.CandidateVerdict, hold.Filling);
        if (name != _promptName || state != _promptFor)
        {
            _promptName = name;
            _promptFor = state;
            _prompt = BookPrompt.For(target.Kind, name, hold.CandidateVerdict, hold.Filling);
        }
        using var _ = ui.UseFont(UiFont.Body);
        var center = ui.ScreenCenter - new Vector2(0f, PromptAboveCrosshair);
        var line = ui.FitLine(_prompt, ui.CountScale, ui.ScreenSize.X * 0.6f);
        ui.DrawTextMiddle(line.Text, center, line.Scale, hold.CandidateVerdict == ScanVerdict.New ? Rgba.White : TextDim);
        // A moment that waits behind a new thing under the crosshair is still named
        if (hold.OfferedMoment is { } moment && moment.Thing != target.Thing)
        {
            if (!ReferenceEquals(_alsoFor, moment.Thing)) _also = $"A moment is here too: {ScanTargetNames.Of(moment)}";
            _alsoFor = moment.Thing;
            ui.DrawTextMiddle(_also, center - new Vector2(0f, TextSize.Body + 8f), ui.CountScale, TextDim);
        }
        if (!hold.Filling) return;
        var bar = center + new Vector2(0f, TextSize.Body);
        ui.DrawRect(bar, new Vector2(FillWidth + 2f, FillHeight + 2f), FillTrack);
        var width = FillWidth * MathUtils.Clamp01(hold.Fill);
        ui.DrawRect(bar + new Vector2((width - FillWidth) * 0.5f, 0f), new Vector2(width, FillHeight), FillInk);
    }

    /// <summary>The card of the aspect learned last, fading in and out.</summary>
    internal void DrawLearned(LearnedToasts toasts)
    {
        if (ui.Font == null || toasts.Current is not { } orb || toasts.Alpha <= 0.004f) return;
        var color = ColorOf(orb.Aspect);
        var name = orb.IsGreater ? $"Greater {orb.Aspect.Name}" : orb.Aspect.Name;
        // The card grows to hold its title and the aspect's name, whatever the fonts measure
        var textWidth = ui.MeasureTextWidth(LearnedTitle, ui.CountScale);
        using (ui.UseFont(UiFont.Body))
            textWidth = float.Max(textWidth, ui.MeasureTextWidth(name, ui.CountScale));
        var width = float.Max(CardWidth, CardTextLeft + textWidth + CardPadding);
        var card = new UiRect(new Vector2(ui.ScreenCenter.X, ui.ScreenSize.Y * CardShare), new Vector2(width, CardHeight));
        ui.SetOverlay(new Vector2(0f, (1f - toasts.Alpha) * 10f), toasts.Alpha);
        ui.Bevel.SlimPanel(card);
        ui.DrawRect(new Vector2(card.Left + 8f, card.Center.Y), new Vector2(4f, card.Size.Y - 16f), color);
        var iconCenter = new Vector2(card.Left + 16f + 26f, card.Center.Y);
        ui.AspectIcons.Draw(orb.Aspect, iconCenter, LearnedIcon);
        var textLeft = card.Left + CardTextLeft;
        ui.DrawTextCenteredY(LearnedTitle, textLeft, card.Center.Y - 14f, ui.CountScale, color);
        using (ui.UseFont(UiFont.Body))
        {
            ui.DrawTextCenteredY(name, textLeft, card.Center.Y + 14f, ui.CountScale, Rgba.White);
        }
        ui.ClearOverlay();
    }

    /// <summary>The look-at label's aspects line, centered on <paramref name="centerX"/> from <paramref name="top"/>
    /// down; returns the y below it.</summary>
    internal float DrawLookAspects(LookAspects aspects, float centerX, float top)
    {
        if (!aspects.Studied)
        {
            ui.DrawTextCentered("Not studied yet", centerX, top, ui.CountScale, Unstudied);
            return top + TextSize.Body + 4f;
        }
        var scale = ui.CountScale;
        var width = -AspectGap;
        foreach (var amount in aspects.Amounts)
            width += AspectIcon + 3f + ui.MeasureTextWidth(Amount(amount.Amount), scale) + AspectGap;
        var x = centerX - width * 0.5f;
        var rowY = top + AspectIcon * 0.5f;
        foreach (var amount in aspects.Amounts)
        {
            ui.AspectIcons.Draw(amount.Aspect, new Vector2(x + AspectIcon * 0.5f, rowY), AspectIcon);
            var text = Amount(amount.Amount);
            ui.DrawTextCenteredY(text, x + AspectIcon + 3f, rowY, scale, amount.Tier == 2 ? ColorOf(amount.Aspect) : Rgba.White);
            x += AspectIcon + 3f + ui.MeasureTextWidth(text, scale) + AspectGap;
        }
        top += AspectIcon + 4f;
        return aspects.Foods is { } foods ? DrawLookFoods(foods, centerX, top) : top;
    }

    // "Eats" and an icon for each food of a studied creature
    private float DrawLookFoods(IReadOnlyList<ushort> foods, float centerX, float top)
    {
        var label = ui.MeasureTextWidth(FoodsTitle, ui.CountScale) + FoodGap;
        var x = centerX - (label + foods.Count * (FoodIcon + FoodGap) - FoodGap) * 0.5f;
        var rowY = top + FoodIcon * 0.5f;
        ui.DrawTextCenteredY(FoodsTitle, x, rowY, ui.CountScale, Rgba.White);
        x += label;
        foreach (var id in foods)
        {
            ui.DrawIdIcon(new Vector2(x + FoodIcon * 0.5f, rowY), FoodIcon, id, 0f, 0f);
            x += FoodIcon + FoodGap;
        }
        return top + FoodIcon + 4f;
    }

    private string Amount(int amount)
    {
        if (!_amounts.TryGetValue(amount, out var text)) _amounts[amount] = text = amount.ToString();
        return text;
    }

    /// <summary>An aspect's own color, for text and marks over dark panels.</summary>
    internal static Rgba ColorOf(ArcanaAspect aspect) => Rgba.FromFloat(aspect.ColorSrgb.X, aspect.ColorSrgb.Y, aspect.ColorSrgb.Z);
}
