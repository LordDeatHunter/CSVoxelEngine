using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What a player's character is made of: how a look is saved, which style it shows and how its art is colored.</summary>
public sealed class PlayerLookTests
{
    public PlayerLookTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ALookSurvivesTheSettingsFile()
    {
        var look = PlayerLook.Default.With(LookSlot.Beard, "some_beard").With(LookColor.Hair, new Rgba(1, 2, 3))
            .With(LookColor.ShirtAccent, new Rgba(4, 5, 6)).With(BodyType.Female).WithBust(PlayerLook.MaxBust).With(LookSide.Left)
            .With(LookColor.LeftEye, new Rgba(7, 8, 9));

        Assert.Equal(look, PlayerLook.Load(look.Save()));
        foreach (var side in System.Enum.GetValues<LookSide>())
            Assert.Equal(side, PlayerLook.Load(look.WithClosedEye(side).Save()).ClosedEye);
        Assert.NotEqual(PlayerLook.Default, look);
    }

    [Fact]
    public void AnUnreadableLookKeepsWhatItCanAndTheDefaultsForTheRest()
    {
        var saved = PlayerLook.Default.With(LookColor.Skin, new Rgba(9, 9, 9)).Save();
        saved["hairColor"] = "chestnut";
        saved["shirt"] = new string('x', PlayerLook.MaxStyleLength + 1);
        saved["closedEye"] = "middle";
        saved.Remove("pants");

        Assert.Equal(PlayerLook.Default.With(LookColor.Skin, new Rgba(9, 9, 9)), PlayerLook.Load(saved));
    }

    [Fact]
    public void AStyleThisBuildDoesNotHaveIsShownAsTheDefaultButKept()
    {
        var look = PlayerLook.Default.With(LookSlot.Hair, "from_the_future");

        Assert.Equal(PlayerLook.Default.Style(LookSlot.Hair), LookStyles.Of(look, LookSlot.Hair).Id);
        Assert.Equal("from_the_future", PlayerLook.Load(look.Save()).Style(LookSlot.Hair));
    }

    [Fact]
    public void APieceComesInItsOwnColorUntilOneIsPicked()
    {
        var look = PlayerLook.Default.With(LookSlot.Shoes, "sneakers");
        Assert.Equal(LookStyles.Of(look, LookSlot.Shoes).Color ?? LookStyles.ColorOf(look, LookColor.Shoes), LookStyles.ColorOf(look, LookColor.Shoes));

        var picked = look.With(LookColor.Shoes, new Rgba(1, 2, 3));
        Assert.Equal(new Rgba(1, 2, 3), LookStyles.ColorOf(picked, LookColor.Shoes));
        Assert.Equal(look, picked.With(LookColor.Shoes, null));
    }

    [Fact]
    public void ABustShowsOnlyOnAFemaleBodyAndIsKeptForIt()
    {
        var look = PlayerLook.Default.With(BodyType.Female).WithBust(PlayerLook.MaxBust + 5);

        Assert.Equal(PlayerLook.MaxBust, look.Bust);
        Assert.Equal(0, look.With(BodyType.Male).Bust);
        Assert.Equal(look, look.With(BodyType.Male).With(BodyType.Female));
    }

    [Theory]
    [InlineData("#1A2B3C", 0x1A, 0x2B, 0x3C)]
    [InlineData("1a2b3c", 0x1A, 0x2B, 0x3C)]
    [InlineData(" #fa0 ", 0xFF, 0xAA, 0x00)]
    public void AHexColorIsReadInEveryFormPeopleType(string text, byte r, byte g, byte b)
    {
        Assert.True(HexColor.TryParse(text, out var color));
        Assert.Equal(new Rgba(r, g, b), color);
        Assert.True(HexColor.TryParse(HexColor.Format(color), out var again));
        Assert.Equal(color, again);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("#12345")]
    [InlineData("#GG0000")]
    [InlineData("+12345")]
    public void AnythingElseIsNoColor(string? text) => Assert.False(HexColor.TryParse(text, out _));

    [Theory]
    [InlineData(0xDC, 0xA3, 0x60)]
    [InlineData(0x08, 0x08, 0x0A)]
    [InlineData(0xFF, 0xFF, 0xFF)]
    public void ABrighterGrayIsNeverADarkerShade(byte r, byte g, byte b)
    {
        var color = new Rgba(r, g, b);
        var shades = Enumerable.Range(0, 256).Select(gray => LookTint.Shade(color, (byte)gray)).Select(s => s.R + s.G + s.B).ToArray();

        Assert.All(shades.Zip(shades.Skip(1)), pair => Assert.True(pair.Second >= pair.First));
        Assert.True(shades[^1] > shades[0]);
    }

    [Fact]
    public void OnlyGrayAndBlueTexelsTakeAColor()
    {
        byte[] art = [LookTint.NeutralGray, LookTint.NeutralGray, LookTint.NeutralGray, 255, 0, 0, LookTint.NeutralGray, 255, 244, 246, 248, 255, 80, 80, 80, 0];
        var skin = new Rgba(200, 150, 100);
        var eyes = new Rgba(40, 90, 160);

        var tinted = LookTint.Apply(art, skin, eyes);

        Assert.Equal([skin.R, skin.G, skin.B, 255], tinted[..4]);
        Assert.Equal([eyes.R, eyes.G, eyes.B, 255], tinted[4..8]);
        Assert.Equal(art[8..], tinted[8..]);
    }

    [Theory]
    [InlineData(LookSlot.Hair, true)]
    [InlineData(LookSlot.Beard, false)]
    public void OnlyHairThatHangsBelowACapShowsUnderIt(LookSlot slot, bool shows)
    {
        var head = new PlayerRig.RigPart { Pivot = new Vector3(0f, LookStyle.CapEdge - 0.1f, 0f) };
        var hanging = new PlayerRig.RigCube { Min = new Vector3(-0.1f, -0.2f, 0.2f), Max = new Vector3(0.1f, 0.05f, 0.3f) };
        var crossing = new PlayerRig.RigCube { Min = new Vector3(-0.1f, -0.2f, 0.2f), Max = new Vector3(0.1f, 0.15f, 0.3f) };
        head.Cubes.AddRange([hanging, crossing]);
        var rig = new PlayerRig();
        rig.Parts["Head"] = head;

        var under = new LookStyle(slot, "some_style", "Some style", 0, null, rig).UnderCap;

        if (shows) Assert.Equal([hanging], under!.Cubes);
        else Assert.Null(under);
        Assert.Equal(2, head.Cubes.Count);
    }

    [Fact]
    public void BareFeetShowTheSkinUnderLongTrousers()
    {
        var body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
        var barefoot = PlayerLook.Default.With(LookSlot.Shoes, "none").With(LookColor.Shoes, new Rgba(0, 255, 0));
        var paint = LookStyles.Of(barefoot, LookSlot.Shoes).Paint!.Pixels;
        var skin = LookTint.Apply(body.TexturePixels, LookStyles.ColorOf(barefoot, LookColor.Skin));

        var painted = LookSkin.Paint(body, barefoot);

        var feet = Enumerable.Range(0, paint.Length / 4).Where(texel => paint[texel * 4 + 3] != 0).ToArray();
        Assert.NotEmpty(feet);
        Assert.All(feet, texel => Assert.Equal(skin[(texel * 4)..(texel * 4 + 4)], painted[(texel * 4)..(texel * 4 + 4)]));
    }

    [Fact]
    public void EveryStyleFitsTheBody()
    {
        var body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
        foreach (var slot in PlayerLook.Slots)
        foreach (var style in LookStyles.In(slot))
        {
            var skin = LookSkin.Paint(body, PlayerLook.Default.With(slot, style.Id));
            Assert.Equal(body.TexturePixels.Length, skin.Length);
            if (style.Model is not { } model) continue;
            // A group moves with the body part of its name, so it turns about the same joint
            foreach (var (name, part) in model.Parts)
                if (body.Parts.TryGetValue(name, out var bone))
                    Assert.True((bone.Pivot - part.Pivot).Length() < 0.001f, $"{slot} {style.Id}: {name} hangs on another joint");
        }
    }

    [Fact]
    public void AnAccentIsDeclaredExactlyWhereTheArtTakesOne()
    {
        foreach (var slot in PlayerLook.Slots)
        foreach (var style in LookStyles.In(slot).SelectMany(style => style.Female is { } female ? new[] { style, female } : [style]))
        {
            var takesOne = HasAccentTexels(style.Paint?.Pixels) || HasAccentTexels(style.Model?.TexturePixels);
            Assert.True(takesOne == style.Accent.HasValue, $"{slot} {style.Name}: accent texels {takesOne}, declared {style.Accent}");
            Assert.Equal(style.Accent.HasValue, style.AccentName != null);
        }
    }

    private static bool HasAccentTexels(byte[]? pixels) => pixels != null && Enumerable.Range(0, pixels.Length / 4)
        .Any(i => pixels[i * 4] == 0 && pixels[i * 4 + 1] == 0 && pixels[i * 4 + 2] != 0 && pixels[i * 4 + 3] != 0);

    [Theory]
    [InlineData(LookSlot.Nose)]
    [InlineData(LookSlot.Ears)]
    public void AFeatureOfTheFaceNeverSharesAPlaneWithTheHead(LookSlot slot)
    {
        var head = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath)).Parts["Head"];
        foreach (var style in LookStyles.In(slot).Where(style => style.Model != null))
        {
            var faces = CoplanarFaces.Of("the head", head, Matrix4x4.Identity)
                .Concat(CoplanarFaces.Of(style.Name, style.Model!.Parts["Head"], Matrix4x4.Identity)).ToArray();
            if (CoplanarFaces.Find(faces, touching: true) is var (first, second))
                Assert.Fail($"{slot} {style.Id}: a face of {first.Part} lies in the plane of one of {second.Part}");
        }
    }
}
