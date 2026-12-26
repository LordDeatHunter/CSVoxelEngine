using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus.Character;

/// <summary>The character page's rules: what an edit changes, what is saved and what leaving asks.</summary>
public sealed class CharacterControllerTests
{
    private static readonly Vector2 Screen = UiCanvas.ReferenceSize;
    private static readonly Rgba Odd = new(12, 34, 56);

    private PlayerLook _saved = PlayerLook.Default;
    private readonly CharacterController _page;

    public CharacterControllerTests()
    {
        TestContent.EnsureLoaded();
        _page = new CharacterController(new CharacterView(), () => _saved, look => _saved = look, new Random(5));
        _page.Open();
        _page.Show(CharacterCategory.Hair);
    }

    private CharacterView View => _page.View;

    private bool Click(CharacterHitKind kind, int index = -1) => _page.Click(new CharacterHit(kind, index));

    private void TypeHex(string text)
    {
        View.Picker.Hex.Set(text);
        _page.ReadHex();
    }

    [Fact]
    public void AnEditShowsAtOnceButIsKeptOnlyBySave()
    {
        _page.Show(CharacterCategory.Shirt);
        TypeHex(HexColor.Format(Odd));

        Assert.Equal(Odd, LookStyles.ColorOf(View.Draft, LookColor.Shirt));
        Assert.Equal(PlayerLook.Default, _saved);

        Click(CharacterHitKind.Save);
        Assert.Equal(View.Draft, _saved);
        Assert.False(View.IsChanged);
        Assert.True(Click(CharacterHitKind.Back));
    }

    [Fact]
    public void LeavingWithChangesAsksFirstAndDiscardingDropsThem()
    {
        TypeHex(HexColor.Format(Odd));

        Assert.False(Click(CharacterHitKind.Back));
        Assert.True(View.IsConfirming);
        Assert.False(Click(CharacterHitKind.KeepEditing));
        Assert.Equal(Odd, LookStyles.ColorOf(View.Draft, LookColor.Hair));

        Assert.False(_page.Escape());
        Assert.True(View.IsConfirming);
        Assert.True(Click(CharacterHitKind.Discard));
        Assert.Equal(PlayerLook.Default, _saved);
        _page.Open();
        Assert.Equal(_saved, View.Draft);
    }

    [Fact]
    public void EscapeClosesTheQuestionBeforeThePage()
    {
        TypeHex(HexColor.Format(Odd));
        _page.Escape();

        Assert.False(_page.Escape());
        Assert.False(View.IsConfirming);
        Assert.True(View.IsChanged);
    }

    [Fact]
    public void AnEditUndoneByHandAsksNothing()
    {
        TypeHex(HexColor.Format(Odd));
        TypeHex(HexColor.Format(LookStyles.ColorOf(_saved, LookColor.Hair)));

        Assert.True(Click(CharacterHitKind.Back));
    }

    [Theory]
    [InlineData("")]
    [InlineData("#12")]
    [InlineData("#12345g")]
    public void ATextThatIsNoColorChangesNothingAndGivesWayToTheColor(string text)
    {
        View.HexFocused = true;
        TypeHex(text);

        Assert.False(View.Picker.HexIsValid);
        Assert.False(View.IsChanged);
        _page.BlurHex();
        Assert.Equal(HexColor.Format(LookStyles.ColorOf(View.Draft, LookColor.Hair)), View.Picker.Hex.Text);
    }

    [Fact]
    public void EveryTileOfEveryTabPutsOnWhatItShows()
    {
        foreach (var category in CharacterCategories.All)
        {
            _page.Show(category);
            for (var i = 0; i < View.Options.Count; i++)
            {
                Click(CharacterHitKind.Tile, i);
                Assert.True(View.Options[i].IsOn(View.Draft), $"{category} {View.Options[i].Name}");
                if (View.Part is { } part) Assert.Equal(LookStyles.ColorOf(View.Draft, part), View.Picker.Color);
            }
        }
    }

    [Fact]
    public void TheTabsTogetherEditEveryPartEachInOneRow()
    {
        Assert.Equal(CharacterCategories.All, CharacterCategories.Rows.SelectMany(row => row));
        Assert.Equal(PlayerLook.Slots.Order(),
            CharacterCategories.All.Select(CharacterCategories.SlotOf).OfType<LookSlot>().Order());
    }

    [Fact]
    public void ABeardFollowsTheHairUntilItHasAColorOfItsOwn()
    {
        TypeHex(HexColor.Format(Odd));
        Assert.Equal(Odd, LookStyles.ColorOf(View.Draft, LookColor.Beard));

        _page.Show(CharacterCategory.FacialHair);
        TypeHex("#445566");
        _page.Show(CharacterCategory.Hair);
        TypeHex("#778899");
        Assert.Equal("#445566", HexColor.Format(LookStyles.ColorOf(View.Draft, LookColor.Beard)));
    }

    [Fact]
    public void TheBeforeSwatchBringsTheSavedColorBack()
    {
        TypeHex(HexColor.Format(Odd));
        _page.Click(new CharacterHit(CharacterHitKind.Picker, -1, ColorPickerPart.Before));

        Assert.Equal(LookStyles.ColorOf(_saved, LookColor.Hair), View.Picker.Color);
        Assert.False(View.IsChanged);
    }

    [Fact]
    public void RandomizeAlwaysChangesTheCharacterToOneThisBuildCanShow()
    {
        for (var i = 0; i < 40; i++)
        {
            var before = View.Draft;
            Click(CharacterHitKind.Randomize);

            Assert.NotEqual(before, View.Draft);
            Assert.All(PlayerLook.Slots, slot => Assert.Equal(View.Draft.Style(slot), LookStyles.Of(View.Draft, slot).Id));
            Assert.NotEqual(LookStyles.ColorOf(View.Draft, LookColor.Shirt), LookStyles.ColorOf(View.Draft, LookColor.Pants));
            Assert.Equal(LookStyles.ColorOf(View.Draft, LookColor.Hair), View.Picker.Color);
        }
        Assert.Equal(PlayerLook.Default, _saved);

        Click(CharacterHitKind.Reset);
        Assert.Equal(PlayerLook.Default, View.Draft);
    }

    [Fact]
    public void ADragOffThePreviewTurnsItAndPressesNothing()
    {
        var from = CharacterLayout.Preview(Screen).Center;
        var to = CharacterLayout.Button(0, Screen).Center;
        var yaw = View.Turntable.Yaw;
        _page.Press(CharacterLayout.HitAt(from, Screen, View), from, Screen);
        _page.DragTo(to, Screen);

        Assert.True(_page.Release());
        Assert.NotEqual(yaw, View.Turntable.Yaw);
        _page.DragTo(from, Screen);
        Assert.False(_page.Release());
        Assert.False(View.IsChanged);
    }

    [Fact]
    public void ThePreviewTurnsByItselfUntilItIsTouched()
    {
        View.Step(1f);
        var yaw = View.Turntable.Yaw;
        View.Step(1.05f);
        Assert.NotEqual(yaw, View.Turntable.Yaw);

        var at = CharacterLayout.Preview(Screen).Center;
        _page.Wheel(1f, at, Screen);
        yaw = View.Turntable.Yaw;
        View.Step(1.1f);
        Assert.Equal(yaw, View.Turntable.Yaw);
        Assert.True(View.Turntable.Zoom > 1f);
    }

    [Fact]
    public void ZoomingInShowsLessButNeverMoreAboveOrBelowTheCharacter()
    {
        _page.Show(CharacterCategory.Shoes);
        View.Turntable.Rest(FigureShot.Tile(CharacterCategory.Shoes, View.Draft).Focus);
        var whole = FigureShot.Preview(View.Turntable);
        for (var zoom = 1.2f; zoom <= Turntable.MaxZoom; zoom += 0.2f)
        {
            View.Turntable.Hold(0f, zoom);
            var shot = FigureShot.Preview(View.Turntable);
            Assert.True(shot.Span < whole.Span);
            Assert.True(shot.Focus - shot.Span * 0.5f >= whole.Focus - whole.Span * 0.5f - 0.001f);
            Assert.True(shot.Focus <= whole.Focus);
        }
    }

    [Fact]
    public void TheWheelZoomsNoFurtherThanItsLimits()
    {
        var at = CharacterLayout.Preview(Screen).Center;
        void Settle(float notches)
        {
            for (var i = 0; i < 60; i++) _page.Wheel(notches, at, Screen);
            for (var i = 0; i < 100; i++) View.Step(i * 0.1f);
        }

        Settle(1f);
        Assert.Equal(Turntable.MaxZoom, View.Turntable.Zoom, 2);
        Settle(-1f);
        Assert.Equal(1f, View.Turntable.Zoom, 2);
    }
}
