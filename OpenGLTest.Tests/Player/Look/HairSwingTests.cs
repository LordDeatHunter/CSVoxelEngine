using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>Long hair hanging off the head (<see cref="HairSwing"/>): it never cuts through the body and never comes apart.</summary>
public sealed class HairSwingTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Eye = new(0.5f, 70f, 0.5f);

    public HairSwingTests() => TestContent.EnsureLoaded();

    private static readonly Dictionary<string, Action<PlayerModel>> Motions = new()
    {
        ["standing"] = model => model.Update(Dt, 0f),
        ["running"] = model => model.Update(Dt, 6f, sprinting: true),
        ["crouching"] = model => model.Update(Dt, 1f, sneaking: true),
        ["swimming"] = model => model.Update(Dt, 3f, swimming: true, swimForward: 4f),
        ["falling"] = model => model.Update(Dt, 0f, grounded: false, verticalVelocity: -25f),
    };

    public static TheoryData<string> MotionNames => [.. Motions.Keys];

    public static TheoryData<string, int> MotionsAndBusts
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach (var motion in Motions.Keys)
                for (var bust = 0; bust <= PlayerLook.MaxBust; bust++) data.Add(motion, bust);
            return data;
        }
    }

    private static IEnumerable<(string Style, string Part, PlayerRig.RigPart Shape)> HangingHair() =>
        from style in LookStyles.In(LookSlot.Hair)
        where style.Model != null
        from part in style.Model!.Parts
        where HairSwing.Drives(part.Key)
        select (style.Id, part.Key, part.Value);

    // The motion under way with the head turned off the body and looking up or down
    private static IEnumerable<(PlayerModel Model, float Yaw, float Pitch)> Looks(string motion, TorsoShape torso = default)
    {
        foreach (var turn in new[] { -40f, 0f, 40f })
        for (var pitch = MathUtils.PitchMinDegrees; pitch <= MathUtils.PitchMaxDegrees; pitch += 11f)
        {
            var model = new PlayerModel { BodyYawLags = true, TorsoShape = torso };
            model.SetLook(-90f, pitch);
            for (var i = 0; i < 40; i++) Motions[motion](model);
            model.SetLook(-90f + turn, pitch);
            Motions[motion](model);
            yield return (model, -90f + turn, pitch);
        }
    }

    [Theory]
    [MemberData(nameof(MotionsAndBusts))]
    public void HangingHairStaysOutOfTheTorso(string motion, int bust)
    {
        var torso = new TorsoShape(BodyType.Female, bust);
        var hair = HangingHair().ToArray();
        Assert.NotEmpty(hair);
        foreach (var (model, yaw, pitch) in Looks(motion, torso))
        {
            Matrix4x4.Invert(model.GetPartMatrix("Torso", Eye, yaw, pitch), out var toTorso);
            foreach (var (style, part, shape) in hair)
            {
                var place = model.GetPartMatrix(part, Eye, yaw, pitch) * toTorso;
                foreach (var point in shape.Cubes.SelectMany(cube => cube.Polygons!).SelectMany(face => face.Positions))
                {
                    var at = Vector3.Transform(point, place);
                    var isInside = MathF.Abs(at.X) < PlayerRig.TorsoWidth / 2f && at.Y < PlayerRig.TorsoHeight
                                   && at.Z < PlayerRig.TorsoDepth / 2f
                                   && at.Z > -PlayerRig.TorsoDepth / 2f - torso.SwellAt(at.X, at.Y + PlayerRig.HipY);
                    Assert.False(isInside, $"{style}: {part} is in the torso at {at}, looking {pitch} up and {yaw + 90f} aside");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(MotionNames))]
    public void AnEndLinkHangsFromItsRoot(string motion)
    {
        foreach (var (model, yaw, pitch) in Looks(motion))
            for (var i = 0; i < HairSwing.Parts.Length; i += 2)
            {
                var (root, end) = (HairSwing.Parts[i], HairSwing.Parts[i + 1]);
                var bend = Vector3.Transform(HairSwing.PivotOf(end) - HairSwing.PivotOf(root), model.GetPartMatrix(root, Eye, yaw, pitch));
                Assert.True(Vector3.Distance(bend, model.GetPartMatrix(end, Eye, yaw, pitch).Translation) < 0.001f, $"{end} came off {root}");
            }
    }

    [Fact]
    public void AStyleHangsItsHairOnTheJointsThatDriveIt()
    {
        foreach (var (style, part, shape) in HangingHair())
            Assert.True(Vector3.Distance(shape.Pivot, HairSwing.PivotOf(part)) < 0.001f, $"{style}: {part} turns about another joint");
    }

    [Fact]
    public void AFallLiftsTheHairOffTheBack()
    {
        var (standing, falling) = (new PlayerModel(), new PlayerModel());
        for (var i = 0; i < 40; i++)
        {
            Motions["standing"](standing);
            Motions["falling"](falling);
        }
        // The body looks to -Z, so behind it is +Z
        float Tip(PlayerModel model) => Vector3.Transform(-Vector3.UnitY, model.GetPartMatrix("HairBackEnd", Eye, -90f, 0f)).Z;
        Assert.True(Tip(falling) > Tip(standing));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HangingHairShowsBelowACapButNotUnderAHood(bool hood)
    {
        var piece = ItemRegistry.All.OfType<GearItem>()
            .First(g => g.Info is { Visible: true, Slot: GearSlot.Head } && g.Info.HidesHair == hood).Id;
        var armor = ArmorLook.FromWire([piece, 0, 0, 0, 0]);

        Assert.All(HairSwing.Parts, part => Assert.Equal(!hood, PlayerFigure.Shows(LookSlot.Hair, part, armor)));
        Assert.False(PlayerFigure.Shows(LookSlot.Hair, "Head", armor));
        Assert.True(PlayerFigure.Shows(LookSlot.Beard, "Beard", armor));
    }
}
