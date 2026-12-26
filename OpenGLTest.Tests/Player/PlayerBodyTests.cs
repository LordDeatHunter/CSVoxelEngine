using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The player's authored body (player.bbmodel) in motion: its parts turn inside each other at the joints without two
/// of their faces ever lying in one plane, which would flicker.</summary>
public sealed class PlayerBodyTests
{
    private const float Dt = 1f / 60f;
    private static readonly Vector3 Eye = new(0.5f, 70f, 0.5f);
    private static readonly float[] Pitches = [-80f, -30f, 0f, 45f];

    private static PlayerRig Body() => PlayerRig.FromBbmodel(BbmodelLoader.Load("assets/models/player/player.bbmodel"));

    // Each motion starts what it needs and then runs a frame at a time
    private static readonly Dictionary<string, (Action<PlayerModel> Start, Action<PlayerModel> Frame)> Motions = new()
    {
        ["idle"] = (_ => { }, m => m.Update(Dt, 0f)),
        ["walk"] = (_ => { }, m => m.Update(Dt, 4.3f)),
        ["run"] = (_ => { }, m => m.Update(Dt, 7f, sprinting: true)),
        ["crouch"] = (_ => { }, m => m.Update(Dt, 1.5f, sneaking: true)),
        ["fall"] = (_ => { }, m => m.Update(Dt, 3f, grounded: false, verticalVelocity: -9f)),
        ["swim"] = (_ => { }, m => m.Update(Dt, 3f, swimming: true, swimForward: 1f)),
        ["mine"] = (m => m.HoldingItem = true, m =>
        {
            if (m.MineT >= 1f) m.Punch(0.5f);
            m.Update(Dt, 0f);
        }),
        ["chop"] = (m =>
        {
            m.HoldingItem = true;
            m.StartSword(SwordSwing.Chop);
        }, m => m.Update(Dt, 0f)),
        ["aim"] = (m =>
        {
            m.HoldingItem = true;
            m.StartUseCharge(UsePose.Bow);
            m.UpdateUseCharge(1f);
        }, m => m.Update(Dt, 0f)),
        ["eat"] = (m =>
        {
            m.HoldingItem = true;
            m.StartUseCharge(UsePose.Eat);
            m.UpdateUseCharge(0.5f);
        }, m => m.Update(Dt, 0f)),
        ["ride"] = (m => m.SetRide(MountKind.Ground, -90f, Vector3.Zero), m => m.Update(Dt, 0f)),
    };

    public static TheoryData<string> MotionNames => [.. Motions.Keys];

    private static List<CoplanarFaces.Face> Posed(PlayerModel player, float pitch) =>
        [.. PlayerModel.AllParts.SelectMany(part =>
            CoplanarFaces.Of(part, player.Rig.Parts[part], player.GetPartMatrix(part, Eye, -90f, pitch)))];

    [Theory]
    [MemberData(nameof(MotionNames))]
    public void NoTwoFacesOfTheBodyEverFightInMotion(string motion)
    {
        var (start, frame) = Motions[motion];
        var player = new PlayerModel { Rig = Body() };
        start(player);
        for (var i = 0; i < 90; i++)
        {
            frame(player);
            if (i % 6 != 0) continue;
            var pitch = Pitches[i / 6 % Pitches.Length];
            if (CoplanarFaces.Find(Posed(player, pitch)) is var (first, second))
                Assert.Fail($"{motion}, frame {i}, look {pitch}: {first} lies in the plane of {second}");
        }
    }

    [Fact]
    public void NoTwoPartsShareAPlaneAtRest()
    {
        var faces = Body().Parts.SelectMany(part =>
            CoplanarFaces.Of(part.Key, part.Value, Matrix4x4.CreateTranslation(part.Value.Pivot))).ToArray();
        if (CoplanarFaces.Find(faces, touching: true) is var (first, second))
            Assert.Fail($"{first} lies in the plane of {second}");
    }

    [Fact]
    public void BoxesOfOneWidthMeetingAtAJointAreCaught()
    {
        // The plain boxes share their sides at every elbow and knee: what the authored body is shaped to avoid
        var player = new PlayerModel();
        player.Update(Dt, 0f);
        Assert.NotNull(CoplanarFaces.Find(Posed(player, 0f)));
    }
}
