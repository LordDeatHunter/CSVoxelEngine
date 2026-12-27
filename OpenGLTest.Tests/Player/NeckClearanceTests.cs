using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The first-person view never shows the open neck (<see cref="NeckClearance"/>): whatever the pose, the pitch, the field
/// of view and the head's own bob, no point of the torso's top lands in the frame; the arms keep the place the pose gives
/// them, and the body never jumps as the look or the pose changes.
/// </summary>
public sealed class NeckClearanceTests
{
    private const float Dt = 1f / 60f;
    private const float Yaw = -90f;
    private static readonly Vector3 Eye = new(3f, 21.62f, -2f);

    private static readonly Dictionary<string, Action<PlayerModel>> Poses = new()
    {
        ["empty"] = _ => { },
        ["item"] = m => m.HoldingItem = true,
        ["book"] = m => Book(m, false, false),
        ["book scanning"] = m => Book(m, false, true),
        ["book left"] = m => Book(m, true, false),
        ["lantern"] = m => m.HoldingItem = m.HoldingLantern = true,
        ["lantern left"] = m => m.HoldingOffhand = m.HoldingOffhandLantern = true,
        ["shield"] = m => m.SetGuard(1f, true),
        ["riding"] = m => m.SetRide(RiderPose.Astride, Yaw, Vector3.Zero),
        ["gliding"] = m => m.SetGlide(true, 0.5f, 1f),
        ["bow"] = m =>
        {
            m.HoldingItem = m.HoldingBow = true;
            m.StartUseCharge(UsePose.Bow);
        },
        ["body turned"] = m =>
        {
            m.BodyYawLags = true;
            m.SetLook(Yaw - 60f, 0f);
        },
    };

    private static void Book(PlayerModel model, bool left, bool scanning)
    {
        model.HoldingItem = !left;
        model.HoldingOffhand = left;
        model.Book.Holding = true;
        model.Book.InLeftHand = left;
        model.Book.Scanning = scanning;
    }

    // Standing, running, crouched, swimming and flying
    private static readonly Action<PlayerModel>[] Moves =
    [
        m => m.Update(Dt, 0f),
        m => m.Update(Dt, 8f, sprinting: true),
        m => m.Update(Dt, 1f, sneaking: true),
        m => m.Update(Dt, 4f, grounded: false, swimming: true),
        m => m.Update(Dt, 15f, grounded: false, flying: true),
    ];

    public static TheoryData<string> PoseNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Poses.Keys) data.Add(name);
        return data;
    }

    // The game's view: the eye off the body's by the head's bob or crouch, rolled a little
    private static Matrix4x4 View(float pitch, float fov, float drop = 0f, float roll = 0f)
    {
        var look = Vector3Utils.FromYawPitch(Yaw, pitch);
        var eye = Eye - Vector3.UnitY * drop;
        var up = Vector3.Transform(Vector3.UnitY, Matrix4x4.CreateFromAxisAngle(look, roll));
        return Matrix4x4.CreateLookAt(eye, eye + look, up)
               * Matrix4x4.CreatePerspectiveFieldOfView(MathUtils.ToRadians(fov), 16f / 9f, 0.05f, 500f);
    }

    private static Vector3 ShiftOf(PlayerModel model, in Matrix4x4 view, float pitch) =>
        NeckClearance.Shift(model, view, Eye, Yaw, pitch, model.FirstPersonBack);

    // The first point of the drawn torso's bare top that lands in the frame, or null
    private static Vector2? SeenNeck(PlayerModel model, in Matrix4x4 view, float pitch, Vector3 shift)
    {
        var toClip = NeckClearance.Apply("Torso", model.GetPartMatrix("Torso", Eye, Yaw, pitch, model.FirstPersonBack), shift) * view;
        const int steps = 12;
        for (var i = 0; i <= steps; i++)
        for (var j = 0; j <= steps; j++)
        {
            var local = new Vector3((i / (float)steps - 0.5f) * PlayerRig.TorsoWidth, PlayerRig.TorsoHeight,
                (j / (float)steps - 0.5f) * PlayerRig.TorsoDepth);
            var clip = Vector4.Transform(new Vector4(local, 1f), toClip);
            if (clip.W > 0f && MathF.Abs(clip.X) <= clip.W && MathF.Abs(clip.Y) <= clip.W) return new Vector2(clip.X, clip.Y) / clip.W;
        }
        return null;
    }

    [Theory]
    [MemberData(nameof(PoseNames))]
    public void NoLookShowsTheNeck(string pose)
    {
        for (var move = 0; move < Moves.Length; move++)
        {
            var model = new PlayerModel();
            Poses[pose](model);
            for (var i = 0; i < 90; i++) Moves[move](model);
            foreach (var fov in new[] { 60f, 70f, 105f })
            foreach (var (drop, roll) in new[] { (0f, 0f), (0.22f, 0.05f), (-0.06f, -0.05f) })
                for (var pitch = MathUtils.PitchMinDegrees; pitch <= 20f; pitch += 3f)
                {
                    var view = View(pitch, fov, drop, roll);
                    var seen = SeenNeck(model, view, pitch, ShiftOf(model, view, pitch));
                    Assert.True(seen == null, $"move {move}, fov {fov}, drop {drop}, look {pitch}: the neck shows at {seen}");
                }
        }
    }

    [Fact]
    public void OnlyTheTorsoAndTheLegsStandBack()
    {
        var shift = new Vector3(0.1f, 0f, 0.3f);
        foreach (var part in PlayerModel.BodyParts)
        {
            var moved = NeckClearance.Apply(part, Matrix4x4.Identity, shift).Translation;
            Assert.Equal(part.Contains("arm", StringComparison.OrdinalIgnoreCase) ? Vector3.Zero : shift, moved);
        }
    }

    [Theory]
    [MemberData(nameof(PoseNames))]
    public void TheBodyNeverJumpsAsTheLookTurns(string pose)
    {
        var model = new PlayerModel();
        Poses[pose](model);
        for (var i = 0; i < 90; i++) model.Update(Dt, 0f);
        Vector3? last = null;
        for (var pitch = MathUtils.PitchMinDegrees; pitch <= MathUtils.PitchMaxDegrees; pitch += 0.5f)
        {
            var shift = ShiftOf(model, View(pitch, 70f), pitch);
            if (last is { } before)
                Assert.True(Vector3.Distance(before, shift) < 0.03f, $"look {pitch}: {before} to {shift}");
            last = shift;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheBodyEasesAsABookIsTakenUpAndPutAway(bool flying)
    {
        var model = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 90; i++) Step();
        const float pitch = -80f;
        var last = Torso();
        for (var i = 0; i < 180; i++)
        {
            model.Book.Holding = i < 90;
            Step();
            var now = Torso();
            Assert.True(Vector3.Distance(last, now) < 0.05f, $"frame {i}: the torso jumped from {last} to {now}");
            last = now;
        }

        void Step() => model.Update(Dt, flying ? 15f : 0f, grounded: !flying, flying: flying);
        Vector3 Torso() => NeckClearance.Apply("Torso", model.GetPartMatrix("Torso", Eye, Yaw, pitch, model.FirstPersonBack),
            ShiftOf(model, View(pitch, 70f), pitch)).Translation;
    }
}
