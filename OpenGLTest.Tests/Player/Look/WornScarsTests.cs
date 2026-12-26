using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>The scars of a look: which it takes, how they are saved, and where they show on the painted character.</summary>
public sealed class WornScarsTests
{
    private readonly PlayerRig _body;

    public WornScarsTests()
    {
        TestContent.EnsureLoaded();
        _body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
    }

    private static PlayerLook LookWith(IEnumerable<string> ids) => ids.Aggregate(PlayerLook.Default, (look, id) => look.WithScar(id));

    private static PlayerLook Loaded(string scars)
    {
        var saved = PlayerLook.Default.Save();
        saved["scars"] = scars;
        return PlayerLook.Load(saved);
    }

    private static void HasNoneThatExcludeEachOther(PlayerLook look)
    {
        Assert.InRange(look.ScarIds.Count, 1, PlayerLook.MaxScars);
        foreach (var a in look.ScarIds)
            Assert.Single(look.ScarIds, b => a == b || Scars.Exclude(a, b));
    }

    private static int[] TexelsOf(Scar scar) =>
        [.. Enumerable.Range(0, scar.Paint.Pixels.Length / 4).Where(texel => scar.Paint.Pixels[texel * 4 + 3] != 0)];

    private static bool Differ(byte[] a, byte[] b, int texel) => !a.AsSpan(texel * 4, 4).SequenceEqual(b.AsSpan(texel * 4, 4));

    [Fact]
    public void ALookNeverHasTwoScarsThatExcludeEachOther()
    {
        string[] ids = [.. Scars.All.Select(scar => scar.Id)];
        foreach (var order in new[] { ids, [.. ids.Reverse()] })
        {
            HasNoneThatExcludeEachOther(LookWith(order));
            HasNoneThatExcludeEachOther(Loaded(string.Join(',', order)));
            HasNoneThatExcludeEachOther(Scars.All.Aggregate(PlayerLook.Default, Scars.Toggle));
        }
        Assert.All(ids, id => Assert.Equal([id], LookWith([id, id]).ScarIds));
    }

    [Fact]
    public void EveryPlaceCanHaveAScarAtOnce()
    {
        var places = Scars.All.GroupBy(scar => (scar.Place, scar.Side)).ToArray();
        // The first kind of each place is a small one
        Assert.Equal(places.Length, LookWith(places.Select(place => place.First().Id)).ScarIds.Count);
    }

    [Fact]
    public void ScarsAreSavedWhateverOrderTheyWerePickedIn()
    {
        var look = LookWith(["nose_cut", "abs_claws", "from_the_future"]);
        var other = LookWith(["from_the_future", "nose_cut", "abs_claws"]);

        Assert.Equal(look, other);
        Assert.Equal(look.GetHashCode(), other.GetHashCode());
        Assert.Equal(look, PlayerLook.Load(look.Save()));
        Assert.Contains("from_the_future", PlayerLook.Load(look.Save()).ScarIds);
        Assert.NotEqual(look, look.WithoutScar("nose_cut"));
        Assert.Equal(PlayerLook.Default, look.WithoutScars());
        Assert.Equal(PlayerLook.Default, look.WithoutScar("nose_cut").WithoutScar("abs_claws").WithoutScar("from_the_future"));
    }

    [Fact]
    public void AFileCannotForceWhatIsNoIdOrMoreThanFit()
    {
        Assert.Equal(["nose_cut"], Loaded("../skin, nose_cut,,A B").ScarIds);
        Assert.Empty(Loaded("").ScarIds);
        Assert.Equal(PlayerLook.MaxScars, Loaded(string.Join(',', Enumerable.Range(0, 5000).Select(i => $"scar_{i}"))).ScarIds.Count);
    }

    [Fact]
    public void AnotherKindTakesThePlaceOfTheFirstAndASecondClickTakesItOff()
    {
        foreach (var place in Scars.All.GroupBy(scar => (scar.Place, scar.Side)).Where(place => place.Count() > 1))
        {
            var first = place.First();
            var second = place.Last();
            var look = Scars.Toggle(Scars.Toggle(PlayerLook.Default, first), second);
            Assert.Equal([second.Id], look.ScarIds);
            Assert.Equal(PlayerLook.Default, Scars.Toggle(look, second));
        }
    }

    [Fact]
    public void NoScarShowsOnAnOpenEyeAndACutRunsOnAcrossAShutLid()
    {
        foreach (var style in LookStyles.In(LookSlot.Eyes))
            foreach (var scar in Scars.All.Where(scar => scar.Place is ScarPlace.Eye or ScarPlace.UnderEye))
                foreach (var lids in new[] { EyeLids.Open, EyeLids.Half, EyeLids.Shut })
                {
                    var look = PlayerLook.Default.With(LookSlot.Nose, "none").With(LookSlot.Eyes, style.Id);
                    var eye = LookSkin.EyePaint(look, scar.Side!.Value, lids)!.Pixels;
                    var plain = LookSkin.Paint(_body, look, lids);
                    var scarred = LookSkin.Paint(_body, look.WithScar(scar.Id), lids);
                    foreach (var texel in TexelsOf(scar))
                        Assert.True(Differ(plain, scarred, texel) != IsEyeball(eye.AsSpan(texel * 4, 4)), $"{scar.Id} on {style.Id}, {lids}, texel {texel}");
                    if (lids == EyeLids.Shut && style.Lids != null)
                        Assert.DoesNotContain(TexelsOf(scar), texel => IsIris(eye.AsSpan(texel * 4, 4)));
                }
    }

    private static bool IsIris(ReadOnlySpan<byte> texel) => texel[3] != 0 && texel[0] == 0 && texel[1] == 0 && texel[2] != 0;

    // The iris, the white of the eye and a tear before the skin: neither gray nor as dark as a lash
    private static bool IsEyeball(ReadOnlySpan<byte> texel) =>
        IsIris(texel) || texel[3] != 0 && !(texel[0] == texel[1] && texel[1] == texel[2]) && texel[2] >= 64;

    [Fact]
    public void ACutAcrossTheNoseShowsOnBothSidesOfEveryNose()
    {
        foreach (var style in LookStyles.In(LookSlot.Nose))
            foreach (var scar in Scars.All.Where(scar => scar.Place == ScarPlace.Nose))
            {
                if (style.Model is not { } nose) continue;
                var plain = LookTint.Apply(nose.TexturePixels, new Rgba(200, 150, 110));
                var carried = ScarPaint.Of(PlayerLook.Default.WithScar(scar.Id))!.CarryOnto(nose, plain);
                var marked = ScarPaint.TexelsOf(nose).Where(at => Differ(plain, carried, at.Texel)).ToArray();
                Assert.True(marked.Any(at => at.Point.X < 0f) && marked.Any(at => at.Point.X > 0f), $"{scar.Id} on {style.Id}");
                Assert.True(marked.Length < ScarPaint.TexelsOf(nose).Count(), $"{scar.Id} covers all of {style.Id}");
            }
    }

    [Fact]
    public void AScarThatNothingIsSaidToHideShowsOnTheSkin()
    {
        LookSlot[] over = [LookSlot.Beard, LookSlot.Shirt, LookSlot.Pants, LookSlot.Socks, LookSlot.Shoes];
        foreach (var scar in Scars.All.GroupBy(scar => scar.Place).Select(place => place.First()))
            foreach (var (slot, style) in over.SelectMany(slot => LookStyles.In(slot).Select(style => (slot, style))))
            {
                var look = PlayerLook.Default.With(LookSlot.Nose, "none").With(slot, style.Id);
                if (ScarCover.Of(look.WithScar(scar.Id), scar) != null) continue;
                var plain = LookSkin.Paint(_body, look);
                var scarred = LookSkin.Paint(_body, look.WithScar(scar.Id));
                Assert.True(TexelsOf(scar).Any(texel => Differ(plain, scarred, texel)), $"{scar.Id} under {slot} {style.Id}");
            }
    }

    [Fact]
    public void ClothesHideTheSkinTheyCover()
    {
        var arm = Scars.All.First(scar => scar.Place == ScarPlace.Forearm);
        var shin = Scars.All.First(scar => scar.Place == ScarPlace.Shin);
        var dressed = PlayerLook.Default.With(LookSlot.Shirt, "long_sleeve").With(LookSlot.Pants, "trousers");
        Assert.Equal(LookSlot.Shirt, ScarCover.Of(dressed, arm));
        Assert.Equal(LookSlot.Pants, ScarCover.Of(dressed, shin));
        var bare = PlayerLook.Default.With(LookSlot.Shirt, "none").With(LookSlot.Pants, "underwear").With(LookSlot.Socks, "none").With(LookSlot.Shoes, "none");
        Assert.All([arm, shin], scar => Assert.Null(ScarCover.Of(bare, scar)));
    }
}
