using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>A long beard hangs before the chest however the head turns (<see cref="BeardPose"/>), and stubble lets the skin
/// through.</summary>
public sealed class BeardTests
{
    private static readonly Vector3 Eye = new(3f, 21.62f, -2f);

    public BeardTests() => TestContent.EnsureLoaded();

    public static TheoryData<float, int> HeadLeadsAndBusts
    {
        get
        {
            var data = new TheoryData<float, int>();
            foreach (var lead in new[] { -40f, 0f, 40f })
                for (var bust = 0; bust <= PlayerLook.MaxBust; bust++) data.Add(lead, bust);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(HeadLeadsAndBusts))]
    public void AHangingBeardNeverSinksIntoTheChest(float headLead, int bust)
    {
        var shape = new TorsoShape(BodyType.Female, bust);
        // The first look places the body, the next ones lead it by the turn
        var model = new PlayerModel { BodyYawLags = true, TorsoShape = shape };
        model.SetLook(-90f, 0f);
        for (var pitch = -89f; pitch <= 89f; pitch += 2f)
        {
            model.SetLook(-90f + headLead, pitch);
            var beard = model.GetPartMatrix("Beard", Eye, -90f + headLead, pitch);
            Assert.True(Matrix4x4.Invert(model.GetPartMatrix("Torso", Eye, -90f + headLead, pitch), out var toTorso));
            foreach (var (style, point) in HangingPoints())
            {
                // The upper half is lost in the hair on the chin, which goes down with it
                if (point.Y > -BeardPose.Length / 2f) continue;
                var place = Vector3.Transform(Vector3.Transform(point, beard), toTorso);
                // A raised chin carries it over the shoulders, where there is no chest
                if (place.Y > PlayerRig.TorsoHeight) continue;
                Assert.True(place.Z < -PlayerRig.TorsoDepth / 2f - shape.SwellAt(place.X, place.Y + PlayerRig.HipY), $"{style} at pitch {pitch}: {place}");
            }
        }
    }

    [Fact]
    public void EveryHangingBeardFitsItsPose()
    {
        Assert.NotEmpty(HangingPoints());
        foreach (var style in LookStyles.In(LookSlot.Beard))
            if (style.Model != null && style.Model.Parts.TryGetValue("Beard", out var part))
                Assert.True((part.Pivot - BeardPose.Hinge).Length() < 0.001f, $"{style.Id} hangs from another place");
        Assert.All(HangingPoints(), hanging =>
        {
            Assert.True(hanging.Point.Y >= -BeardPose.Length, $"{hanging.Style} is longer than its pose clears");
            Assert.True(MathF.Abs(hanging.Point.X) <= BeardPose.HalfWidth, $"{hanging.Style} is wider than its pose clears");
        });
    }

    [Fact]
    public void ASeeThroughPaintLetsTheSkinShow()
    {
        var body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
        var stubble = LookStyles.In(LookSlot.Beard).First(style => style.Paint is { } paint && IsSeeThrough(paint));
        var texel = Enumerable.Range(0, stubble.Paint!.Pixels.Length / 4).First(i => stubble.Paint.Pixels[i * 4 + 3] is > 0 and < 255);

        Rgba TexelOn(Rgba skin)
        {
            var look = PlayerLook.Default.With(LookSlot.Beard, stubble.Id).With(LookColor.Skin, skin);
            var painted = LookSkin.Paint(body, look);
            return new Rgba(painted[texel * 4], painted[texel * 4 + 1], painted[texel * 4 + 2]);
        }

        Assert.True(TexelOn(new Rgba(240, 220, 200)).R > TexelOn(new Rgba(70, 50, 40)).R);
    }

    private static bool IsSeeThrough(LookImage paint) =>
        Enumerable.Range(0, paint.Pixels.Length / 4).Any(i => paint.Pixels[i * 4 + 3] is > 0 and < 255);

    // Every corner of what hangs from a chin, off the hinge
    private static IEnumerable<(string Style, Vector3 Point)> HangingPoints() =>
        from style in LookStyles.In(LookSlot.Beard)
        where style.Model != null && style.Model.Parts.ContainsKey("Beard")
        from cube in style.Model!.Parts["Beard"].Cubes
        from face in cube.Polygons!
        from point in face.Positions
        select (style.Id, point);
}
