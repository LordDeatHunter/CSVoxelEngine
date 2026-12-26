using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>What the shirts and pants keep to so that any of them can be worn together, with any shoes and socks.</summary>
public sealed class ClothesTests
{
    private const float Dt = 1f / 60f;
    private const int StrideFrames = 40;
    private static readonly Vector3 Eye = new(0f, Camera.EyeHeight, 0f);

    private static readonly PlayerRig Body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));

    public ClothesTests() => TestContent.EnsureLoaded();

    private static IEnumerable<LookStyle> Styles(LookSlot slot) =>
        LookStyles.In(slot).SelectMany(style => style.Female is { } female ? new[] { style, female } : [style]);

    private static CoplanarFaces.Face[] AtRest(string name, PlayerRig? model) =>
        model == null ? [] : [.. model.Parts.SelectMany(part =>
            CoplanarFaces.Of($"{name} {part.Key}", part.Value, Matrix4x4.CreateTranslation(part.Value.Pivot)))];

    private static Dictionary<string, CoplanarFaces.Face[]> AtRest(LookSlot slot) =>
        Styles(slot).Select((style, i) => (Name: $"{style.Id} ({i})", style.Model)).ToDictionary(s => s.Name, s => AtRest(s.Name, s.Model));

    private static void NoneFight(IReadOnlyList<CoplanarFaces.Face> one, IReadOnlyList<CoplanarFaces.Face> other, bool touching)
    {
        if (CoplanarFaces.FindBetween(one, other, touching) is var (first, second))
            Assert.Fail($"{first.Part} at {first.Middle * 16f} lies in the plane of {second.Part}");
    }

    [Theory]
    [InlineData(LookSlot.Shirt)]
    [InlineData(LookSlot.Pants)]
    public void NoPieceSharesAPlaneWithItselfOrTheBody(LookSlot slot)
    {
        var body = AtRest("body", Body);
        foreach (var piece in AtRest(slot).Values)
        {
            NoneFight(piece, body, touching: true);
            if (CoplanarFaces.Find(piece, touching: true) is var (first, second))
                Assert.Fail($"{first.Part} at {first.Middle * 16f} lies in the plane of {second.Part}");
        }
    }

    [Theory]
    [InlineData(LookSlot.Shirt)]
    [InlineData(LookSlot.Shoes)]
    public void NothingWornWithAnyPantsSharesAPlaneWithThem(LookSlot slot)
    {
        var pants = AtRest(LookSlot.Pants).Values;
        foreach (var piece in AtRest(slot).Values)
            foreach (var worn in pants)
                NoneFight(piece, worn, touching: true);
    }

    [Fact]
    public void AShirtAndPantsShareNoPlaneMidStride()
    {
        var model = new PlayerModel { Rig = Body };
        for (var frame = 0; frame < StrideFrames; frame++)
        {
            model.Update(Dt, 8f);
            if (frame % 13 != 12) continue;
            var pants = Styles(LookSlot.Pants).Select(style => Posed(model, style)).ToArray();
            foreach (var shirt in Styles(LookSlot.Shirt).Select(style => Posed(model, style)))
                foreach (var worn in pants)
                    NoneFight(shirt, worn, touching: false);
        }
    }

    [Fact]
    public void AShirtEndsInsideASkirtsBandOrHangsOutsideIt()
    {
        // The cloth under the band swings with the legs, so what the torso holds still would come through it
        foreach (var skirt in Styles(LookSlot.Pants).Where(style => style.Model?.Parts.ContainsKey(SkirtDrape.Part) == true))
        {
            var band = TorsoPoints(skirt);
            var (end, depth) = (band.Min(p => p.Y), band.Max(p => MathF.Abs(p.Z)));
            foreach (var shirt in Styles(LookSlot.Shirt))
            {
                var below = TorsoPoints(shirt).Where(p => p.Y < end - 0.001f).ToArray();
                Assert.True(below.Length == 0 || below.Max(p => MathF.Abs(p.Z)) > depth,
                    $"{shirt.Id} hangs out of the band of {skirt.Id} into its cloth");
            }
        }
    }

    private static Vector3[] TorsoPoints(LookStyle style) =>
        [.. AtRest(style.Id, style.Model).Where(face => face.Part.EndsWith(" Torso")).SelectMany(face => new[] { face.A, face.B, face.C })];

    // The rigid parts of a style; a skirt's cloth hangs over the legs by rules of its own (SkirtTests)
    private static CoplanarFaces.Face[] Posed(PlayerModel model, LookStyle style) =>
        style.Model is not { } rig ? [] : [.. rig.Parts.Where(part => part.Key != SkirtDrape.Part).SelectMany(part =>
            CoplanarFaces.Of($"{style.Id} {part.Key}", part.Value, model.GetPartMatrix(part.Key, Eye, -90f, 0f)))];

    [Theory]
    [InlineData(LookSlot.Shirt)]
    [InlineData(LookSlot.Pants)]
    [InlineData(LookSlot.Waist)]
    public void APieceNamesAColorForEveryPartThatTakesOne(LookSlot slot)
    {
        foreach (var style in Styles(slot))
        {
            var texels = Texels(style.Paint?.Pixels).Concat(Texels(style.Model?.TexturePixels)).ToArray();
            var hasAccent = Array.Exists(texels, t => t is { R: 0, G: 0, B: > 0 });

            Assert.True(style.Color != null || !Array.Exists(texels, t => t.R == t.G && t.G == t.B), $"{style.Id} comes in no color");
            Assert.True(hasAccent == (style.Accent != null), $"{style.Id}: its art and its file differ on having an accent");
            Assert.True(hasAccent == !string.IsNullOrWhiteSpace(style.AccentName), $"{style.Id}: what does its accent color?");
        }
    }

    private static IEnumerable<(byte R, byte G, byte B)> Texels(byte[]? pixels)
    {
        for (var i = 0; pixels != null && i < pixels.Length; i += 4)
            if (pixels[i + 3] != 0) yield return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    [Fact]
    public void PantsThatDoNotHideTheSocksLeaveTheFeetBare()
    {
        // What bare feet uncover under long trousers is where the feet are
        var feet = LookStyles.Of(PlayerLook.Default.With(LookSlot.Shoes, "none"), LookSlot.Shoes).Paint!.Pixels;
        foreach (var style in Styles(LookSlot.Pants).Where(style => !style.CoversLegs && style.Paint != null))
            for (var alpha = 3; alpha < feet.Length; alpha += 4)
                Assert.True(feet[alpha] == 0 || style.Paint!.Pixels[alpha] == 0, $"{style.Id} is painted over the feet");
    }
}
