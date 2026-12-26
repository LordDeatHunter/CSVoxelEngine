using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus.Character;

/// <summary>The character page's geometry: a click lands on what is drawn there, nothing overlaps and every label fits, on the
/// smallest canvas and on a tall one.</summary>
public sealed class CharacterLayoutTests
{
    public CharacterLayoutTests() => TestContent.EnsureLoaded();

    public static TheoryData<float, float> Canvases => new() { { 1920f, 1080f }, { 3840f, 2160f }, { 2560f, 1080f } };

    // A list much longer than the page holds
    private static CharacterView LongView(CharacterCategory category = CharacterCategory.Hair, PlayerLook? look = null) => new()
    {
        Category = category,
        Draft = look ?? PlayerLook.Default,
        Options = [.. Enumerable.Range(0, 90).Select(i => new CharacterOption($"Style {i}", LookSlot.Hair, $"s{i}", default, default))],
    };

    // Every tab as it is with each of its styles on, on both bodies: with and without an accent, choices or a color
    private static IEnumerable<CharacterView> Views() =>
        from category in CharacterCategories.All
        from body in new[] { BodyType.Male, BodyType.Female }
        let look = PlayerLook.Default.With(body)
        from worn in CharacterCategories.SlotOf(category) is { } slot ? LookStyles.In(slot).Select(style => look.With(slot, style.Id)) : [look]
        from shown in category == CharacterCategory.Eyes ? new[] { worn, worn.With(LookColor.LeftEye, new Rgba(1, 2, 3)) } : [worn]
        select LongView(category, shown);

    // The scars' tab on every region, with a scar on and with none
    private static IEnumerable<CharacterView> ScarViews() =>
        from region in System.Enum.GetValues<ScarRegion>()
        from look in Scars.All.Where(scar => scar.Region == region).Select(scar => PlayerLook.Default.WithScar(scar.Id)).Append(PlayerLook.Default)
        select new CharacterView { Category = CharacterCategory.Scars, Region = region, Draft = look, Options = CharacterCategories.OptionsOf(region) };

    private static IEnumerable<(UiRect Rect, CharacterHit Hit)> Parts(CharacterView view, Vector2 screen)
    {
        yield return (CharacterLayout.Preview(screen), new(CharacterHitKind.Preview));
        foreach (var category in CharacterCategories.All)
            yield return (CharacterLayout.Tab(category, screen), new(CharacterHitKind.Category, (int)category));
        if (CharacterLayout.List(view, screen).Overflows) yield return (CharacterLayout.ScrollTrack(view, screen), new(CharacterHitKind.Scrollbar));
        CharacterHitKind[] buttons = [CharacterHitKind.Randomize, CharacterHitKind.Reset, CharacterHitKind.Save, CharacterHitKind.Back];
        for (var i = 0; i < buttons.Length; i++) yield return (CharacterLayout.Button(i, screen), new(buttons[i]));
        if (view.Category == CharacterCategory.Scars) yield return (CharacterLayout.ClearButton(screen), new(CharacterHitKind.ClearScars));
        var choices = view.Choices;
        for (var row = 0; row < choices.Count; row++)
            for (var i = 0; i < choices[row].Labels.Length && choices[row].IsOpen; i++)
                yield return (CharacterLayout.Choice(choices[row], row, i, screen), new(choices[row].Kind, i));
        if (view.Part is not { } part || CharacterLayout.Picker(view, screen) is not { } picker) yield break;
        for (var i = 0; i < 2 && view.Parts.AreTwo; i++) yield return (CharacterLayout.PartTab(i, screen), new(CharacterHitKind.Part, i));
        if (view.OffersDefault) yield return (CharacterLayout.DefaultButton(screen), new(CharacterHitKind.DefaultColor));
        yield return (picker.Square, new(CharacterHitKind.Picker, -1, ColorPickerPart.Square));
        yield return (picker.Hue, new(CharacterHitKind.Picker, -1, ColorPickerPart.Hue));
        yield return (picker.Before, new(CharacterHitKind.Picker, -1, ColorPickerPart.Before));
        yield return (picker.Hex, new(CharacterHitKind.Picker, -1, ColorPickerPart.Hex));
        for (var i = 0; i < ColorPresets.Of(part).Count; i++)
            yield return (picker.Preset(i), new(CharacterHitKind.Picker, i, ColorPickerPart.Preset));
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void AClickHitsWhatIsDrawnThereAndNothingOverlaps(float width, float height)
    {
        var screen = new Vector2(width, height);
        foreach (var view in Views().Concat(ScarViews()))
        {
            var parts = Parts(view, screen).ToList();
            var panel = CharacterLayout.Panel(screen);
            foreach (var (rect, hit) in parts)
            {
                Assert.Equal(hit, CharacterLayout.HitAt(rect.Center, screen, view));
                Assert.True(rect.Left >= panel.Left && rect.Right <= panel.Right && rect.Top >= panel.Top && rect.Bottom <= panel.Bottom,
                    $"{hit} leaves the panel");
                Assert.DoesNotContain(parts, other => other.Hit != hit && Overlap(rect, other.Rect));
                Assert.False(hit.Kind != CharacterHitKind.Scrollbar && Overlap(rect, CharacterLayout.Well(view, screen)), $"{hit} covers the tiles");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void AScrolledListIsClickedWhereItIsDrawnAndOnlyInsideItsView(float width, float height)
    {
        var screen = new Vector2(width, height);
        var view = LongView();
        var list = CharacterLayout.List(view, screen);
        var offset = list.RowHeight * 2.5f;
        view.Scroll.JumpTo(offset);

        for (var i = 0; i < view.Options.Count; i++)
        {
            var center = CharacterLayout.Tile(i, list, offset).Center;
            var hit = CharacterLayout.HitAt(center, screen, view);
            if (list.View.Contains(center)) Assert.Equal(new CharacterHit(CharacterHitKind.Tile, i), hit);
            else Assert.NotEqual(CharacterHitKind.Tile, hit.Kind);
        }
        view.Scroll.JumpTo(float.MaxValue);
        Assert.True(CharacterLayout.Tile(view.Options.Count - 1, list, list.Clamp(view.Scroll.Shown)).Bottom <= list.View.Bottom);
    }

    [Fact]
    public void AGrabbedScrollbarThumbFollowsThePointerToBothEnds()
    {
        var screen = UiCanvas.ReferenceSize;
        var page = new CharacterController(new CharacterView(), () => PlayerLook.Default, _ => { }, new System.Random(1));
        page.Open();
        page.View.Options = LongView().Options;
        var list = CharacterLayout.List(page.View, screen);
        var track = CharacterLayout.ScrollTrack(page.View, screen);
        var grab = ScrollbarLayout.Thumb(track, list.ContentHeight, list.View.Size.Y, 0f)!.Value.Center;

        page.Press(CharacterLayout.HitAt(grab, screen, page.View), grab, screen);
        Assert.Equal(0f, page.View.Scroll.Shown, 1);
        page.DragTo(grab with { Y = track.Bottom + 500f }, screen);
        Assert.Equal(list.ContentHeight - list.View.Size.Y, page.View.Scroll.Shown, 1);
        page.DragTo(grab with { Y = track.Top - 500f }, screen);
        Assert.Equal(0f, page.View.Scroll.Shown, 1);
    }

    [Fact]
    public void TheQuestionTakesEveryClickBeneathIt()
    {
        var screen = UiCanvas.ReferenceSize;
        var view = LongView();
        view.IsConfirming = true;

        Assert.Equal(CharacterHitKind.Discard, CharacterLayout.HitAt(MainMenuLayout.ConfirmYes(screen).Center, screen, view).Kind);
        Assert.Equal(CharacterHitKind.KeepEditing, CharacterLayout.HitAt(MainMenuLayout.ConfirmNo(screen).Center, screen, view).Kind);
        foreach (var (rect, _) in Parts(view, screen).Where(part => !Overlap(part.Rect, new UiRect(MainMenuLayout.ConfirmBoxCenter(screen),
                     MainMenuLayout.ConfirmBoxSize))))
            Assert.Equal(CharacterHitKind.None, CharacterLayout.HitAt(rect.Center, screen, view).Kind);
    }

    [Fact]
    public void EveryLabelFitsItsButton()
    {
        var screen = UiCanvas.ReferenceSize;
        var labels = CharacterCategories.All.Select(c => (CharacterCategories.Label(c), CharacterLayout.Tab(c, screen).Size.X))
            .Concat(CharacterLayout.ButtonLabels.Select((label, i) => (label, CharacterLayout.Button(i, screen).Size.X)))
            .Append((CharacterLayout.DefaultLabel, CharacterLayout.DefaultButton(screen).Size.X))
            .Append((CharacterLayout.ClearLabel, CharacterLayout.ClearButton(screen).Size.X))
            .Concat(Views().SelectMany(view => view.Choices).SelectMany(choice =>
                choice.Labels.Select((label, i) => (label, CharacterLayout.Choice(choice, 0, i, screen).Size.X))))
            .Concat(CharacterLayout.ConfirmLabels.Select(label => (label, MainMenuLayout.ConfirmButtonSize.X)));
        foreach (var (label, width) in labels)
            Assert.True(Support.UiFonts.DisplayWidth(label, Support.UiFonts.CountScale) <= Support.UiFonts.ButtonLabelRoom(width),
                $"'{label}' does not fit a {width}-wide button");

        Assert.True(Support.UiFonts.DisplayWidth(CharacterLayout.ConfirmQuestion, Support.UiFonts.HeadScale)
                    <= MainMenuLayout.ConfirmBoxSize.X - 64f);
        foreach (var choice in Views().SelectMany(view => view.Choices).Where(choice => choice.Heading != null))
            Assert.True(Support.UiFonts.DisplayWidth(choice.Heading!, Support.UiFonts.CountScale) + UiTheme.Space.Sm <= CharacterLayout.ChoiceHeadingWidth(choice),
                choice.Heading);
        // An accent's name may fall back to the narrower letters
        foreach (var view in Views().Where(view => view.Parts.AreTwo))
            Assert.True(Support.UiFonts.BodyWidth(view.Parts.AccentLabel, Support.UiFonts.CountScale)
                        <= Support.UiFonts.ButtonLabelRoom(CharacterLayout.PartTab(1, screen).Size.X), view.Parts.AccentLabel);
        foreach (var category in CharacterCategories.All)
            Assert.True(Support.UiFonts.DisplayWidth(CharacterLayout.PickerHeading(category), Support.UiFonts.CountScale)
                        <= CharacterLayout.PickerCard(screen).Size.X - 2f * UiTheme.Space.Lg, category.ToString());
    }

    [Fact]
    public void WhatIsSaidOfAScarFitsWhereItStands()
    {
        var screen = UiCanvas.ReferenceSize;
        foreach (var view in ScarViews())
        {
            Assert.True(Support.UiFonts.BodyWidth(view.Note!, Support.UiFonts.CountScale) <= CharacterLayout.Well(view, screen).Size.X, view.Note);
            var tile = CharacterLayout.Tile(0, CharacterLayout.List(view, screen), 0f);
            Assert.All(view.Options, option =>
                Assert.True(Support.UiFonts.BodyWidth(ScarPlaces.NameOf(option.Scar!), Support.UiFonts.CountScale) <= tile.Size.X, option.Style));
        }
    }

    [Fact]
    public void EveryPresetOfAPartIsAColorOfItsOwn()
    {
        foreach (var part in PlayerLook.Colors)
        {
            var presets = ColorPresets.Of(part);
            Assert.Equal(presets.Count, presets.Select(preset => preset.Color).Distinct().Count());
            Assert.Equal(presets.Count, presets.Select(preset => preset.Name).Distinct().Count());
            if (PlayerLook.Default.Picked(part) is { } picked) Assert.Contains(presets, preset => preset.Color == picked);
        }
    }

    private static bool Overlap(UiRect a, UiRect b) =>
        a.Left < b.Right - 0.01f && b.Left < a.Right - 0.01f && a.Top < b.Bottom - 0.01f && b.Top < a.Bottom - 0.01f;
}
