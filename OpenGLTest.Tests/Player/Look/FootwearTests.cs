using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>Socks and shoes on the body: what of a sock shows beside the shoes and the pants, and that no two of their faces
/// flicker.</summary>
public sealed class FootwearTests
{
    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    public FootwearTests() => TestContent.EnsureLoaded();

    public static TheoryData<string> Shoes()
    {
        TestContent.EnsureLoaded();
        return [.. LookStyles.In(LookSlot.Shoes).Select(style => style.Id)];
    }

    [Theory]
    [MemberData(nameof(Shoes))]
    public void WhatShowsOfASockSharesNoPlaneWithTheLegOrTheShoe(string shoes)
    {
        var look = Barelegged.With(LookSlot.Shoes, shoes);
        var others = FacesOf(Body.Parts.Where(part => part.Key.StartsWith("Shin") || part.Key.StartsWith("Thigh")))
            .Concat(FacesOf(LookStyles.Of(look, LookSlot.Shoes).Model?.Parts ?? [])).ToArray();
        foreach (var socks in LookStyles.In(LookSlot.Socks))
        {
            if (socks.Model is not { } model) continue;
            var shown = FacesOf(SockFit.Shown(model, SockFit.FreeFrom(look)));
            if (CoplanarFaces.FindBetween(shown, others, touching: true) is var (one, other))
                Assert.Fail($"{socks.Id} in {shoes}: {one} lies in the plane of {other}");
            if (CoplanarFaces.Find(shown) is var (first, second))
                Assert.Fail($"{socks.Id}: {first} lies in the plane of {second}");
        }
    }

    [Fact]
    public void AShoeHidesTheFoldsItReaches()
    {
        foreach (var socks in LookStyles.In(LookSlot.Socks).Where(style => style.Model?.Parts.ContainsKey("ShinL") == true))
        {
            Assert.Equal(socks.Model!.Parts.Keys.Order(), SockFit.Shown(socks.Model, SockFit.FreeFrom(Barelegged.With(LookSlot.Shoes, "none"))).Keys.Order());
            var above = socks.Model.Parts.Values.Max(part => part.Top);
            Assert.Empty(SockFit.Shown(socks.Model, above));
        }
    }

    [Fact]
    public void PantsThatCoverTheLegsHideTheWholeSock()
    {
        foreach (var pants in LookStyles.In(LookSlot.Pants).Where(style => style.CoversLegs))
        {
            var look = PlayerLook.Default.With(LookSlot.Pants, pants.Id);
            var plain = LookSkin.Paint(Body, look);
            foreach (var socks in LookStyles.In(LookSlot.Socks))
            {
                var worn = look.With(LookSlot.Socks, socks.Id);
                Assert.True(plain.AsSpan().SequenceEqual(LookSkin.Paint(Body, worn)), $"{socks.Id} shows under {pants.Id}");
                if (socks.Model is { } model) Assert.Empty(SockFit.Shown(model, SockFit.FreeFrom(worn)));
            }
        }
    }

    [Theory]
    [InlineData(LookSlot.Socks)]
    [InlineData(LookSlot.Shoes)]
    public void AnAccentIsNamedAndColoredExactlyWhereTheArtHasOne(LookSlot slot)
    {
        foreach (var style in LookStyles.In(slot))
        {
            var drawn = IsBlueIn(style.Paint?.Pixels) || IsBlueIn(style.Model?.TexturePixels);
            Assert.True(drawn == style.Accent.HasValue && drawn == (style.AccentName != null), $"{slot} {style.Id}");
        }
    }

    private static PlayerLook Barelegged =>
        PlayerLook.Default.With(LookSlot.Pants, LookStyles.In(LookSlot.Pants).First(style => !style.CoversLegs).Id);

    private static CoplanarFaces.Face[] FacesOf(IEnumerable<KeyValuePair<string, PlayerRig.RigPart>> parts) =>
        [.. parts.SelectMany(part => CoplanarFaces.Of(part.Key, part.Value, Matrix4x4.CreateTranslation(part.Value.Pivot)))];

    private static bool IsBlueIn(byte[]? art)
    {
        for (var i = 0; i < art?.Length; i += 4)
            if (art[i] == 0 && art[i + 1] == 0 && art[i + 2] != 0 && art[i + 3] != 0) return true;
        return false;
    }
}
