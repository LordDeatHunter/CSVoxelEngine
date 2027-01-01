using System;
using System.Numerics;
using VoxelEngine.Content.Stations;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// A crucible poured into a mold, as the body shows it: the pourer bows a little and reaches the crucible down toward
/// the mold (the right arm put on the hold point by a two-bone solve, <see cref="ApplyArm"/>), then tips it on its palm
/// toward the mold (<see cref="Tipped"/>) until the metal runs from the lip into the mold along a falling arc
/// (<see cref="StreamPoint"/>). It all rides one progress, <see cref="PlayerModel.PourProgress"/>, which runs up over
/// <see cref="PourConfig.LowerSeconds"/> while the pour flows and back down when it stops, so letting go plays the
/// same motion in reverse: the stream cuts off at the lip, the crucible rights itself, then comes back up. The local
/// player, a remote one and DevStudio drive it alike (<see cref="PlayerModel.SetPour"/>). GL-free.
/// </summary>
internal sealed class PourPose
{
    private readonly PlayerModel _model;

    internal PourPose(PlayerModel model) => _model = model;

    /// <summary>How far the crucible is brought down (0 carried, 1 held over the mold): eased over the first
    /// <see cref="PourConfig.TipStart"/> of the progress, then held while it tips.</summary>
    internal float Lower() => LowerAt(_model.PourProgress);

    /// <summary>How far the crucible is tipped over its lip (0 upright, 1 <see cref="PourConfig.TipDegrees"/>): eased
    /// over the rest of the progress, so it only tips once it is down.</summary>
    internal float Tip() => TipAt(_model.PourProgress);

    /// <summary>How much of the stream from the lip to the mold is running (0 none, 1 all of it): it starts once the
    /// tip passes <see cref="PourConfig.StreamStart"/>.</summary>
    internal float Stream() => StreamAt(_model.PourProgress);

    /// <summary><see cref="Lower"/> at a given progress.</summary>
    internal static float LowerAt(float progress) =>
        MathUtils.SmoothStep(MathUtils.Clamp01(progress / PourConfig.TipStart));

    /// <summary><see cref="Tip"/> at a given progress.</summary>
    internal static float TipAt(float progress) =>
        MathUtils.SmoothStep(MathUtils.Clamp01((progress - PourConfig.TipStart) / (1f - PourConfig.TipStart)));

    /// <summary><see cref="Stream"/> at a given progress.</summary>
    internal static float StreamAt(float progress) =>
        MathUtils.Clamp01((TipAt(progress) - PourConfig.StreamStart) / (1f - PourConfig.StreamStart));

    /// <summary>The body bowing into the pour, over <paramref name="pose"/>: the torso leans forward, the hips and knees
    /// bend and the body sinks, by <see cref="Lower"/>.</summary>
    internal Pose ApplyBody(in Pose pose)
    {
        var w = Lower();
        if (w <= 0f) return pose;
        return new Pose(pose.LeftHip + PourConfig.HipBend * w, pose.RightHip + PourConfig.HipBend * w,
            pose.LeftKnee - PourConfig.KneeBend * w, pose.RightKnee - PourConfig.KneeBend * w,
            pose.LeftShoulder, pose.RightShoulder, pose.LeftElbow, pose.RightElbow,
            pose.TorsoPitch - PourConfig.TorsoLean * w, pose.Bob - PourConfig.BodyDrop * w);
    }

    /// <summary>
    /// Where the pouring hand reaches for, from a shoulder at <paramref name="shoulder"/>, both in the world: toward the
    /// hold point <see cref="PourConfig.HoldHeight"/> over the pour's <paramref name="target"/>, but never further from
    /// the shoulder than <see cref="PourConfig.ReachShare"/> of an arm of <paramref name="armLength"/>. A mold further
    /// off than the arm reaches gets the arm stretched out and down toward it.
    /// </summary>
    internal static Vector3 HandTarget(Vector3 shoulder, Vector3 target, float armLength)
    {
        var hold = target + new Vector3(0f, PourConfig.HoldHeight, 0f);
        var toHold = hold - shoulder;
        var distance = toHold.Length();
        var reach = armLength * PourConfig.ReachShare;
        return distance <= reach || distance < 1e-5f ? hold : shoulder + toHold * (reach / distance);
    }

    /// <summary>
    /// Puts the right arm's frames (<paramref name="upper"/>, <paramref name="fore"/>, in the torso's space) on the hand
    /// target, by <see cref="Lower"/>. <paramref name="shoulder"/> is the shoulder in the torso's space and
    /// <paramref name="hand"/> the target brought into it; <paramref name="handDepth"/> is the forearm's reach down to
    /// the fist (negative, <see cref="PlayerModel.HandDepth"/>).
    /// </summary>
    internal void ApplyArm(Vector3 shoulder, Vector3 hand, float handDepth, ref Quaternion upper, ref Quaternion fore)
    {
        var weight = Lower();
        if (weight <= 0.001f) return;
        var (solvedUpper, solvedFore) = ArmSolver.Reach(hand - shoulder, PourConfig.ElbowPole, -handDepth);
        LimbFrames.Blend(ref upper, solvedUpper, weight);
        LimbFrames.Blend(ref fore, solvedFore, weight);
    }

    // The bucket's rim (models/block/bucket.json): its height and how far its outer edge is from the middle
    private const float BucketRimY = 9.5f / 16f;
    private const float BucketOuterHalf = 4.5f / 16f;

    /// <summary>
    /// The held crucible's matrix <paramref name="held"/> (its bowl model, centered on the origin in model space like a
    /// held block) as it is carried: level, whatever the wrist's or the first-person view's pitch, so the metal lies flat
    /// in it (only its turn about the vertical and its place are kept), then tipped by <paramref name="tip"/> (0..1)
    /// toward <paramref name="target"/>: the bowl turns about its bottom, where it rests in the palm, so it stays in the
    /// hand while its mouth comes over and down toward the mold. <paramref name="lip"/> is the lip that faces the target,
    /// in the world, where the stream starts. A bucket (<paramref name="hangs"/>, <see cref="Item.HangsInHand"/>) already
    /// hangs level from the fist and turns about its bail instead.
    /// </summary>
    internal static Matrix4x4 Tipped(in Matrix4x4 held, Vector3 target, float tip, out Vector3 lip, bool hangs = false)
    {
        var level = Leveled(held, out var facing);
        var palm = Vector3.Transform(new Vector3(0f, hangs ? HeldItemPose.BailHeight : -0.5f, 0f), level);

        // The rim's center, and the model's scale in the world, read off the level matrix
        var rim = Vector3.Transform(new Vector3(0f, (hangs ? BucketRimY : KilnRenderer.CrucibleTopY) - 0.5f, 0f), level);
        var scale = Vector3.TransformNormal(Vector3.UnitX, level).Length();
        var toward = new Vector3(target.X - rim.X, 0f, target.Z - rim.Z);
        toward = toward.LengthSquared() > 1e-8f ? Vector3.Normalize(toward) : facing;
        lip = rim + toward * ((hangs ? BucketOuterHalf : KilnRenderer.CrucibleOuterHalf) * scale);
        if (tip <= 0f) return level;

        // Turning about up x toward carries the bowl's top over toward the target, about the palm
        var axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, toward));
        var turn = Matrix4x4.CreateTranslation(-palm)
                   * Matrix4x4.CreateFromAxisAngle(axis, MathUtils.ToRadians(PourConfig.TipDegrees) * tip)
                   * Matrix4x4.CreateTranslation(palm);
        lip = Vector3.Transform(lip, turn);
        return level * turn;
    }

    // The held matrix stood upright on the bottom of the bowl, where it rests in the palm: its scale, that bottom's place
    // and its facing (the model's -Z laid flat). Standing it on its own center instead would lift it toward a
    // first-person eye whose view pitches the hand
    private static Matrix4x4 Leveled(in Matrix4x4 held, out Vector3 facing)
    {
        var scale = Vector3.TransformNormal(Vector3.UnitX, held).Length();
        var bottom = Vector3.Transform(new Vector3(0f, -0.5f, 0f), held);
        facing = Vector3.TransformNormal(-Vector3.UnitZ, held) with { Y = 0f };
        // Facing straight up or down: the model's up laid flat names the facing instead
        if (facing.LengthSquared() < 1e-8f) facing = Vector3.TransformNormal(Vector3.UnitY, held) with { Y = 0f };
        facing = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : -Vector3.UnitZ;
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(MathF.Atan2(-facing.X, -facing.Z))
               * Matrix4x4.CreateTranslation(bottom + new Vector3(0f, 0.5f * scale, 0f));
    }

    /// <summary>
    /// The point <paramref name="t"/> (0 at the lip, 1 at the end) along the stream falling from <paramref name="lip"/>
    /// to <paramref name="end"/>: the metal leaves the lip level and drops ever faster, so it moves across evenly and
    /// down with the square of <paramref name="t"/>. It sways a little side to side mid-fall, by
    /// <paramref name="sway"/> (-1..1, the time's swing), and not at all at either end.
    /// </summary>
    internal static Vector3 StreamPoint(Vector3 lip, Vector3 end, float t, float sway)
    {
        var across = new Vector3(end.X - lip.X, 0f, end.Z - lip.Z);
        var point = new Vector3(lip.X + across.X * t, lip.Y + (end.Y - lip.Y) * t * t, lip.Z + across.Z * t);
        if (sway == 0f || across.LengthSquared() < 1e-8f) return point;
        var side = Vector3.Normalize(new Vector3(-across.Z, 0f, across.X));
        return point + side * (PourConfig.StreamWobble * sway * MathF.Sin(MathF.PI * t));
    }
}
