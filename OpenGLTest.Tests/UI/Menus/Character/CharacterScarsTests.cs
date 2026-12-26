using System;
using System.Linq;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Menus.Character;
using Xunit;

namespace VoxelEngine.Tests.UI.Menus.Character;

/// <summary>The character page's scars: tiles that are switches, one kind to a place, and none where another is in the way.</summary>
public sealed class CharacterScarsTests
{
    private readonly CharacterController _page;

    public CharacterScarsTests()
    {
        TestContent.EnsureLoaded();
        _page = new CharacterController(new CharacterView(), () => PlayerLook.Default, _ => { }, new Random(5));
        _page.Open();
        _page.Show(CharacterCategory.Scars);
    }

    private CharacterView View => _page.View;

    private void Click(CharacterHitKind kind, int index = -1) => _page.Click(new CharacterHit(kind, index));

    private void ClickScar(Scar scar)
    {
        Click(CharacterHitKind.ScarRegion, (int)scar.Region);
        Click(CharacterHitKind.Tile, Enumerable.Range(0, View.Options.Count).First(i => View.Options[i].Style == scar.Id));
    }

    [Fact]
    public void TheRegionsTogetherListEveryScarOnce()
    {
        var listed = Enum.GetValues<ScarRegion>().SelectMany(region =>
        {
            Click(CharacterHitKind.ScarRegion, (int)region);
            Assert.All(View.Options, option => Assert.Equal(region, option.Scar!.Region));
            return View.Options.Select(option => option.Scar);
        }).ToArray();
        Assert.Equal(Scars.All.OrderBy(scar => scar.Id), listed.OrderBy(scar => scar!.Id));
    }

    [Fact]
    public void SeveralScarsAreWornAtOnceAndClearTakesThemAllOff()
    {
        var some = Enum.GetValues<ScarRegion>().Select(region => Scars.All.First(scar => scar.Region == region)).ToArray();
        foreach (var scar in some) ClickScar(scar);
        Assert.Equal(some.Select(scar => scar.Id).Order(), View.Draft.ScarIds.Order());

        ClickScar(some[0]);
        Assert.Equal(some.Skip(1).Select(scar => scar.Id).Order(), View.Draft.ScarIds.Order());

        Click(CharacterHitKind.ClearScars);
        Assert.Equal(PlayerLook.Default, View.Draft);
    }

    [Fact]
    public void AScarThatAnotherIsInTheWayOfCannotBePicked()
    {
        var pairs = (from a in Scars.All from b in Scars.All where !a.SharesPlaceWith(b) && Scars.Exclude(a.Id, b.Id) select (a, b)).ToArray();
        Assert.NotEmpty(pairs);
        foreach (var (worn, wanted) in pairs)
        {
            Click(CharacterHitKind.Reset);
            ClickScar(worn);
            Assert.Equal(worn, CharacterOption.Of(wanted).InTheWay(View.Draft));
            ClickScar(wanted);
            Assert.Equal([worn.Id], View.Draft.ScarIds);
        }
    }

    [Fact]
    public void ATileShowsItsOwnScarWithNothingOverIt()
    {
        foreach (var scar in Scars.All) ClickScar(scar);
        foreach (var region in Enum.GetValues<ScarRegion>())
        {
            Click(CharacterHitKind.ScarRegion, (int)region);
            Assert.All(View.Options, option =>
            {
                var shown = View.OnTile(option);
                Assert.Equal([option.Style!], shown.ScarIds);
                Assert.Null(ScarCover.Of(shown, option.Scar!));
            });
        }
    }

    [Fact]
    public void FewRandomCharactersHaveAScarAndNoneMany()
    {
        const int rolls = 400;
        var scarred = 0;
        for (var i = 0; i < rolls; i++)
        {
            Click(CharacterHitKind.Randomize);
            Assert.InRange(View.Draft.ScarIds.Count, 0, 2);
            if (View.Draft.ScarIds.Count > 0) scarred++;
        }
        Assert.InRange(scarred, 1, rolls / 3);
    }
}
