using System;
using System.Linq;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus.Character;

/// <summary>What the character page does with the pieces a character wears and with its build: whose color is whose, what comes back
/// with a piece, and which choices a tab offers.</summary>
public sealed class CharacterPiecesTests
{
    private static readonly Rgba Odd = new(12, 34, 56);
    private static readonly Rgba Other = new(98, 76, 54);

    private PlayerLook _saved = PlayerLook.Default;
    private readonly CharacterController _page;

    public CharacterPiecesTests()
    {
        TestContent.EnsureLoaded();
        _page = new CharacterController(new CharacterView(), () => _saved, look => _saved = look, new Random(5));
        _page.Open();
    }

    private CharacterView View => _page.View;

    private void Click(CharacterHitKind kind, int index = -1) => _page.Click(new CharacterHit(kind, index));

    private void PutOn(string style) =>
        Click(CharacterHitKind.Tile, Enumerable.Range(0, View.Options.Count).First(i => View.Options[i].Style == style));

    private void Paint(Rgba color)
    {
        View.Picker.Hex.Set(HexColor.Format(color));
        _page.ReadHex();
    }

    // Two styles of the open tab whose main color can be picked
    private (string Worn, string Next) TwoToColor(LookSlot slot)
    {
        var ids = LookStyles.In(slot).Where(style => style.TakesColor).Select(style => style.Id).Take(2).ToArray();
        return (ids[0], ids[1]);
    }

    [Theory]
    [InlineData(CharacterCategory.Shirt, LookSlot.Shirt)]
    [InlineData(CharacterCategory.Pants, LookSlot.Pants)]
    [InlineData(CharacterCategory.Shoes, LookSlot.Shoes)]
    public void AnotherPieceComesInItsOwnColorAndAColoredOneComesBackAsItWas(CharacterCategory category, LookSlot slot)
    {
        var part = LookColors.MainOf(slot);
        var (worn, next) = TwoToColor(slot);
        _page.Show(category);
        PutOn(worn);
        Paint(Odd);

        PutOn(next);
        Assert.Null(View.Draft.Picked(part));
        Assert.Equal(LookStyles.ColorOf(View.Draft, part), View.Picker.Color);

        // Its tile shows it as it will come back
        var tile = View.Options.Single(option => option.Style == worn);
        Assert.Equal(Odd, View.OnTile(tile).Picked(part));
        PutOn(worn);
        Assert.Equal(Odd, View.Draft.Picked(part));

        _page.Open();
        _page.Show(category);
        PutOn(next);
        PutOn(worn);
        Assert.Null(View.Draft.Picked(part));
    }

    [Fact]
    public void AnAccentComesBackWithItsPieceAndNotWithAnother()
    {
        var pieces = new PieceColors();
        var (worn, next) = TwoToColor(LookSlot.Shoes);
        var look = PlayerLook.Default.With(LookSlot.Shoes, worn).With(LookColor.Shoes, Odd).With(LookColor.ShoesAccent, Other);
        pieces.Remember(look);

        var changed = pieces.PutOn(look, LookSlot.Shoes, next);
        Assert.Null(changed.Picked(LookColor.ShoesAccent));
        Assert.Equal(look, pieces.PutOn(changed, LookSlot.Shoes, worn));
    }

    [Fact]
    public void TheDefaultButtonGivesAPieceItsOwnColorBack()
    {
        _page.Show(CharacterCategory.Shirt);
        PutOn(TwoToColor(LookSlot.Shirt).Worn);
        var own = View.Picker.Color;
        Paint(Odd);
        Assert.True(View.OffersDefault);

        Click(CharacterHitKind.DefaultColor);
        Assert.Null(View.Draft.Picked(LookColor.Shirt));
        Assert.Equal(own, View.Picker.Color);
    }

    [Fact]
    public void PickingAPiecesOwnColorByHandIsNoPick()
    {
        _page.Show(CharacterCategory.Shirt);
        var before = View.Draft;
        var own = View.Picker.Color;
        Paint(Odd);
        Paint(own);

        Assert.Equal(before, View.Draft);
    }

    [Fact]
    public void BeforeIsTheSavedColorOfThePieceAndForAnotherOneItsOwn()
    {
        var (worn, next) = TwoToColor(LookSlot.Shirt);
        _saved = PlayerLook.Default.With(LookSlot.Shirt, worn).With(LookColor.Shirt, Odd);
        _page.Open();
        _page.Show(CharacterCategory.Shirt);
        var before = new CharacterHit(CharacterHitKind.Picker, -1, ColorPickerPart.Before);

        Paint(Other);
        Assert.Equal(Odd, View.ColorBefore(LookColor.Shirt));
        _page.Click(before);
        Assert.False(View.IsChanged);

        PutOn(next);
        Paint(Other);
        Assert.NotEqual(Odd, View.ColorBefore(LookColor.Shirt));
        _page.Click(before);
        Assert.Null(View.Draft.Picked(LookColor.Shirt));
    }

    [Fact]
    public void HairAndSkinKeepTheirColorWhateverTheStyle()
    {
        _page.Show(CharacterCategory.Hair);
        Paint(Odd);
        foreach (var option in View.Options) Assert.Equal(Odd, View.With(option).Picked(LookColor.Hair));
        Assert.False(View.OffersDefault);

        _page.Show(CharacterCategory.Body);
        Paint(Other);
        Assert.Equal(Other, View.Draft.Picked(LookColor.Skin));
        Assert.False(View.OffersDefault);
    }

    [Fact]
    public void AStyleOffersTheColorsItsArtTakes()
    {
        static CharacterParts Of(LookSlot slot, bool takesColor, bool accent) => CharacterParts.Of(new LookStyle(slot, "some_style", "Some style", 0,
            new LookImage([], 0, 0), null) { TakesColor = takesColor, Accent = accent ? Odd : null, AccentName = "Soles" });

        var both = Of(LookSlot.Shoes, takesColor: true, accent: true);
        Assert.True(both.AreTwo);
        Assert.Equal(LookColor.Shoes, both.Pick(accent: false));
        Assert.Equal(LookColor.ShoesAccent, both.Pick(accent: true));

        // Asked for an accent there is none of, the piece itself is edited, and the other way round
        Assert.Equal(LookColor.Shoes, Of(LookSlot.Shoes, takesColor: true, accent: false).Pick(accent: true));
        Assert.Equal(LookColor.ShoesAccent, Of(LookSlot.Shoes, takesColor: false, accent: true).Pick(accent: false));
        Assert.Null(Of(LookSlot.Shoes, takesColor: false, accent: false).Pick(accent: false));

        // The features of a face are skin, which their tabs do not color
        Assert.Null(Of(LookSlot.Nose, takesColor: true, accent: false).Pick(accent: false));
        Assert.Null(Of(LookSlot.Mouth, takesColor: true, accent: false).Pick(accent: false));
        Assert.Equal(LookColor.Mouth, Of(LookSlot.Mouth, takesColor: true, accent: true).Pick(accent: false));
        Assert.Equal(LookColor.Eyes, Of(LookSlot.Eyes, takesColor: true, accent: true).Pick(accent: false));
        Assert.Equal(LookColor.Skin, CharacterParts.Of(null).Pick(accent: false));
    }

    [Fact]
    public void EveryLoadedAccentIsColoredOnItsOwnTab()
    {
        foreach (var category in CharacterCategories.All)
        {
            _page.Show(category);
            for (var i = 0; i < View.Options.Count; i++)
            {
                Click(CharacterHitKind.Tile, i);
                if (!View.Parts.AreTwo) continue;
                Click(CharacterHitKind.Part, 0);
                var main = View.Picker.Color;
                Click(CharacterHitKind.Part, 1);
                Paint(Odd);
                Assert.Equal(Odd, LookStyles.ColorsOf(View.Draft, View.Options[i].Slot!.Value).Accent);
                Click(CharacterHitKind.Part, 0);
                Assert.Equal(main, View.Picker.Color);
                _page.Show(category);
            }
        }
    }

    [Fact]
    public void ABustIsOfferedToAFemaleBodyOnlyAndKeptThroughAChangeOfMind()
    {
        Assert.Equal(CharacterCategory.Body, View.Category);
        Click(CharacterHitKind.BodyType, (int)BodyType.Female);
        Assert.Contains(CharacterChoices.Of(View.Category, View.Draft), choice => choice.Kind == CharacterHitKind.Bust);
        Click(CharacterHitKind.Bust, PlayerLook.MaxBust);

        Click(CharacterHitKind.BodyType, (int)BodyType.Male);
        Assert.DoesNotContain(CharacterChoices.Of(View.Category, View.Draft), choice => choice.Kind == CharacterHitKind.Bust);
        Click(CharacterHitKind.BodyType, (int)BodyType.Female);
        Assert.Equal(PlayerLook.MaxBust, View.Draft.Bust);
    }

    [Fact]
    public void EveryChoiceIsOnOnceItIsClicked()
    {
        foreach (var category in CharacterCategories.All)
        foreach (var body in Enum.GetValues<BodyType>())
        foreach (var style in CharacterCategories.SlotOf(category) is { } slot ? LookStyles.In(slot).Select(style => PlayerLook.Default.With(slot, style.Id)) : [PlayerLook.Default])
        {
            var look = style.With(body);
            var choices = CharacterChoices.Of(category, look);
            for (var row = 0; row < choices.Count; row++)
                for (var i = 0; i < choices[row].Labels.Length && choices[row].IsOpen; i++)
                    Assert.Equal(i, CharacterChoices.Of(category, CharacterChoices.On(look, choices[row].Kind, i))[row].Picked);
        }
        Assert.Equal(LookSide.Left, CharacterChoices.On(PlayerLook.Default, CharacterHitKind.EyewearSide, 0).EyewearSide);
    }

    [Fact]
    public void AnEyeIsPickedOnlyForWhatIsWornOnOne()
    {
        foreach (var style in LookStyles.In(LookSlot.Eyewear))
            Assert.Equal(style.OneEye,
                CharacterChoices.Of(CharacterCategory.Eyewear, PlayerLook.Default.With(LookSlot.Eyewear, style.Id)).Count > 0);
    }

    [Fact]
    public void TwoEyeColorsBeginAlikeAndTheSecondComesBackAfterAChangeOfMind()
    {
        _page.Show(CharacterCategory.Eyes);
        Paint(Odd);
        Click(CharacterHitKind.EyeColors, 1);
        Assert.True(View.Parts.AreTwo);
        Assert.Equal(LookColor.LeftEye, View.Part);
        Assert.Equal(Odd, View.Draft.Picked(LookColor.LeftEye));

        Paint(Other);
        Assert.Equal((Odd, Other), (LookStyles.ColorOf(View.Draft, LookColor.Eyes), LookStyles.ColorOf(View.Draft, LookColor.LeftEye)));
        Click(CharacterHitKind.EyeColors, 0);
        Assert.Equal(Odd, LookStyles.ColorOf(View.Draft, LookColor.LeftEye));
        Assert.Equal(LookColor.Eyes, View.Part);
        Click(CharacterHitKind.EyeColors, 1);
        Assert.Equal(Other, View.Draft.Picked(LookColor.LeftEye));

        // Picking the right eye's color by hand is still two colors, and so is what it was before the edit
        Paint(Odd);
        Assert.Equal(Odd, View.Draft.Picked(LookColor.LeftEye));
        _page.Click(new CharacterHit(CharacterHitKind.Picker, -1, ColorPickerPart.Before));
        Assert.Equal(LookStyles.ColorOf(_saved, LookColor.LeftEye), View.Draft.Picked(LookColor.LeftEye));

        Click(CharacterHitKind.Reset);
        Assert.Equal(PlayerLook.Default, View.Draft);
        Click(CharacterHitKind.EyeColors, 1);
        Assert.Equal(LookStyles.ColorOf(PlayerLook.Default, LookColor.Eyes), View.Draft.Picked(LookColor.LeftEye));
    }

    [Fact]
    public void AnEyeIsClosedOnlyOnEyesThatAreOpenAndTheTilesShowIt()
    {
        _page.Show(CharacterCategory.Eyes);
        foreach (var style in LookStyles.In(LookSlot.Eyes))
        {
            PutOn(style.Id);
            Assert.All(CharacterChoices.Of(View.Category, View.Draft), choice => Assert.Equal(style.Lids != null, choice.IsOpen));
        }

        PutOn(LookStyles.In(LookSlot.Eyes).First(style => style.Lids is { Wink: null }).Id);
        Click(CharacterHitKind.ClosedEye, 1);
        Assert.Equal(LookSide.Left, View.Draft.ClosedEye);
        Assert.All(View.Options, option => Assert.Equal(LookSide.Left, View.OnTile(option).ClosedEye));
        Click(CharacterHitKind.ClosedEye, 0);
        Assert.Null(View.Draft.ClosedEye);
    }

    [Fact]
    public void AWinkClosesTheEyePickedAndByItselfPicksNone()
    {
        _page.Show(CharacterCategory.Eyes);
        PutOn(LookStyles.In(LookSlot.Eyes).First(style => style.Lids?.Wink != null).Id);
        var worn = View.Draft;
        Click(CharacterHitKind.ClosedEye, 0);
        Assert.Equal(worn, View.Draft);
        Click(CharacterHitKind.ClosedEye, 1);
        Assert.Equal(LookSide.Right, LookStyles.ClosedEye(View.Draft));
    }

    [Fact]
    public void TheTilesAreNamedAsTheBodyWearsThem()
    {
        _page.Show(CharacterCategory.Pants);
        foreach (var body in new[] { BodyType.Female, BodyType.Male })
        {
            Click(CharacterHitKind.BodyType, (int)body);
            Assert.All(View.Options, option => Assert.Equal(LookStyles.Of(View.With(option), LookSlot.Pants).Name, option.Name));
        }
    }

    [Fact]
    public void SocksAreShownOnLegsThatLetThemSeen()
    {
        _page.Show(CharacterCategory.Socks);
        foreach (var pants in LookStyles.In(LookSlot.Pants))
        {
            View.Draft = View.Draft.With(LookSlot.Pants, pants.Id);
            Assert.Equal(pants.CoversLegs, CharacterChoices.Note(CharacterCategory.Socks, View.Draft) != null);
            foreach (var option in View.Options)
            {
                Assert.False(LookStyles.Of(View.OnTile(option), LookSlot.Pants).CoversLegs);
                Assert.Equal(pants.Id, View.With(option).Style(LookSlot.Pants));
            }
        }
    }

    [Fact]
    public void ARandomCharacterIsDressedAndSeldomABeardedWoman()
    {
        var random = new Random(3);
        var look = PlayerLook.Default;
        int women = 0, beardedWomen = 0, beardedMen = 0, eyewear = 0, twoColors = 0, closedEyes = 0;
        const int count = 600;
        for (var i = 0; i < count; i++)
        {
            look = RandomLook.Pick(random, look);
            var bearded = look.Style(LookSlot.Beard) != "none";
            if (look.Body == BodyType.Female) (women, beardedWomen) = (women + 1, beardedWomen + (bearded ? 1 : 0));
            else if (bearded) beardedMen++;
            if (look.Style(LookSlot.Eyewear) != "none") eyewear++;
            if (look.Picked(LookColor.LeftEye) != null) twoColors++;
            if (look.ClosedEye != null) closedEyes++;
            Assert.DoesNotContain(look.Style(LookSlot.Pants), new[] { "none", "underwear" });
            Assert.NotEqual("none", look.Style(LookSlot.Shirt));
            Assert.Equal(look.Picked(LookColor.Hair), look.Picked(LookColor.Beard));
        }

        Assert.InRange(women, count / 3, count * 2 / 3);
        Assert.True(beardedWomen * 4 < beardedMen);
        Assert.True(eyewear < count / 3);
        Assert.InRange(twoColors, 1, count / 10);
        Assert.InRange(closedEyes, 1, count / 10);
    }
}
