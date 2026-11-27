using System;
using System.Numerics;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// A bow's two-handed draw (<see cref="UsePose.Bow"/>), as an archer shoots: the body turns side-on to the target with
/// the head looking over the bow shoulder, the left arm pushes the bow out along the aim (whichever hand carried it:
/// the bow is passed over as it comes up) while the right hand takes the string at the bow and pulls it straight back
/// along the arrow to the corner of the jaw, the elbow high and behind. It holds at full draw; on release the string snaps forward at once, the string hand slips back
/// past the jaw (the follow-through), the bow rocks forward in the hand, and only then do the arms come down. Both
/// hands are placed on the arrow's line by a two-bone solve (<see cref="ApplyArm"/>), so they stay on it whatever the
/// torso does. The draw rides the timed-use charge (<see cref="PlayerModel.UseCharge"/>), so the world and the
/// debugger drive it exactly alike.
/// </summary>
internal sealed class BowPose
{
    private readonly PlayerModel _model;

    internal BowPose(PlayerModel model) => _model = model;

    /// <summary>Seconds a release takes from the let-go until the arms are back down.</summary>
    internal const float ReleaseSeconds = 0.6f;
    /// <summary>The share of <see cref="ReleaseSeconds"/> the string takes to snap straight.</summary>
    internal const float SnapShare = 0.1f;
    /// <summary>The least charge a release is shown for; a tap that drew nothing just drops the arms.</summary>
    internal const float MinReleaseCharge = 0.1f;

    // The share of the charge over which the bow comes up and the string hand reaches the string, and the charge at
    // which the pull starts (a little before the bow is fully up: an archer pushes the bow out and pulls at once)
    private const float RaiseShare = 0.32f;
    private const float PullStart = 0.22f;
    // After a release the arms hold the follow-through for this share of it, then come down over the rest
    private const float FollowShare = 0.4f;
    // How far past the jaw the string hand slips on release, as a share of the pull
    private const float FollowThrough = 0.16f;

    // The body's turn at full draw, radians, shared between the hips and the waist: the bow shoulder leads
    private const float RootTurn = 0.5f;
    private const float WaistTurn = 0.72f;
    // First person keeps the chest nearly square, so both arms reach into view from their own sides
    private const float FirstPersonTurn = 0.3f;
    // The torso leans back a little into the draw
    private const float Lean = 0.05f;

    // The arrow's line through the third-person head, from the eye (right, up, forward along the aim): the corner of
    // the jaw on the string hand's side
    private static readonly Vector3 JawAnchor = new(0.25f, -0.17f, 0.02f);
    // The bow hand's distance from the jaw along the aim: bent in front of the chest as the bow comes up, pushed out
    // nearly straight at full draw
    private const float BowReachRaised = 0.66f;
    private const float BowReachDrawn = 0.8f;
    /// <summary>Where the string sits ahead of the string hand before the pull, in blocks: the bow's brace height,
    /// its grip to its string.</summary>
    internal const float BraceHeight = 0.27f;

    // First person: where the bow hand and the drawn string hand sit before the eye (right, up, forward). The bow
    // stands just right of the crosshair, as far out as the left arm reaches across the chest, and the string hand
    // comes back along the aim to the bottom of the view, short of the jaw, so both arms stay in the frame as they do
    // from outside and the arrow points where the eye looks
    private static readonly Vector3 FirstPersonBowHand = new(0.05f, -0.19f, 0.53f);
    private static readonly Vector3 FirstPersonJaw = new(0.08f, -0.23f, 0.28f);

    // The elbows' pole directions in the bow's frame (toward the bow arm's own side, up, forward along the aim): the
    // bow arm's elbow out to its own side and down, the string arm's back, out and a little up
    private static readonly Vector3 BowElbowPole = new(0.75f, -0.6f, -0.1f);
    private static readonly Vector3 StringElbowPole = new(-0.55f, 0.3f, -0.8f);

    private bool Drawing => _model.UsePoseActive == UsePose.Bow && _model.UseCharge.HasValue;
    private bool Releasing => !Drawing && _model.BowReleaseProgress < 1f;

    private static float RaiseAt(float charge) => MathUtils.SmoothStep(charge / RaiseShare);
    private static float PullAt(float charge) => MathUtils.SmoothStep((charge - PullStart) / (1f - PullStart));

    // The string's snap after a release: 1 at the let-go, 0 once it is straight
    private float Snap() => 1f - MathUtils.EaseOutCubic(MathF.Min(1f, _model.BowReleaseProgress / SnapShare));

    /// <summary>How much of the bow hold shows, 0..1: the bow up on the aim, the string hand on the string, the body
    /// side-on. It rises over the first part of the charge and, after a release, holds through the follow-through
    /// before the arms come down.</summary>
    internal float BodyWeight()
    {
        if (Drawing) return RaiseAt(_model.UseCharge!.Value);
        if (!Releasing) return 0f;
        var down = MathUtils.SmoothStep((_model.BowReleaseProgress - FollowShare) / (1f - FollowShare));
        return RaiseAt(_model.BowReleaseCharge) * (1f - down);
    }

    /// <summary>How far the string hand has pulled back along the arrow, 0 at the bow's string to 1 at the jaw; a
    /// release carries it a little past the jaw.</summary>
    internal float Pull()
    {
        if (Drawing) return PullAt(_model.UseCharge!.Value);
        if (!Releasing) return 0f;
        var slip = MathUtils.EaseOutCubic(MathF.Min(1f, _model.BowReleaseProgress / FollowShare));
        return PullAt(_model.BowReleaseCharge) * (1f + FollowThrough * slip);
    }

    /// <summary>How closely the string's nock follows the string hand, 0..1: it is taken as the hand reaches it and
    /// held through the draw, and on release it snaps back to the straight string within <see cref="SnapShare"/>.</summary>
    internal float DrawWeight()
    {
        if (Drawing) return RaiseAt(_model.UseCharge!.Value);
        return Releasing ? Snap() : 0f;
    }

    /// <summary>How hard the bow is bent, 0..1: with the pull while the string is held, gone as it snaps.</summary>
    internal float Tension()
    {
        if (Drawing) return PullAt(_model.UseCharge!.Value);
        return Releasing ? PullAt(_model.BowReleaseCharge) * Snap() : 0f;
    }

    /// <summary>The bow's rock forward in the hand as the string lets go, 0..1 and back: it tips over at the snap and
    /// rights itself as the arms come down.</summary>
    internal float Kick() =>
        Releasing ? MathUtils.Pulse(_model.BowReleaseProgress, 0.22f) * PullAt(_model.BowReleaseCharge) : 0f;

    // The share of the full turn the body has made: it starts with the raise and finishes with the pull
    private float TurnWeight() => BodyWeight() * (0.55f + 0.45f * MathUtils.Clamp01(Pull()));

    /// <summary>The hips' turn the draw adds, radians; <paramref name="firstPerson"/> is the first-person share.</summary>
    internal float RootTwist(float firstPerson) =>
        RootTurn * TurnWeight() * MathUtils.Lerp(1f, FirstPersonTurn, firstPerson);

    /// <summary>The waist's turn the draw adds on top of <see cref="RootTwist"/>, radians.</summary>
    internal float TorsoTwist(float firstPerson) =>
        WaistTurn * TurnWeight() * MathUtils.Lerp(1f, FirstPersonTurn, firstPerson);

    /// <summary>The torso pitch the draw adds (a little back).</summary>
    internal float TorsoLean() => Lean * BodyWeight();

    /// <summary>
    /// Where the two hands hold the bow in the world for an eye at <paramref name="eye"/> looking along the unit
    /// <paramref name="aim"/>: the bow hand out on the arrow's line and the string hand <see cref="Pull"/> of the way
    /// back along it from the string to the jaw. <paramref name="headEye"/> is the eye inside the drawn head (the
    /// camera's own, less the first-person body shift), <paramref name="firstPerson"/> the first-person share, which
    /// moves both hands to where the bow is shown before the camera. The bow hand is the left, the string hand the
    /// right.
    /// </summary>
    internal (Vector3 BowHand, Vector3 StringHand) Hands(Vector3 eye, Vector3 headEye, Vector3 aim, float firstPerson)
    {
        var pull = Pull();
        var reach = MathUtils.Lerp(BowReachRaised, BowReachDrawn, MathUtils.Clamp01(pull));
        var jaw = Vector3.Lerp(BowString.FromView(headEye, aim, JawAnchor),
            BowString.FromView(eye, aim, FirstPersonJaw), firstPerson);
        var bowHand = Vector3.Lerp(jaw + aim * reach, BowString.FromView(eye, aim, FirstPersonBowHand), firstPerson);
        // The string hand starts on the string, a brace height behind the grip, and comes back to the jaw
        var along = Vector3.Normalize(bowHand - jaw);
        var onString = bowHand - along * BraceHeight;
        return (bowHand, onString + (jaw - onString) * pull);
    }

    // The share of the bow arm's length its fist is held within, so the arm keeps a soft elbow
    private const float ReachShare = 0.95f;

    /// <summary>
    /// <paramref name="hands"/> (<see cref="Hands"/>) moved, by the first-person share <paramref name="firstPerson"/>,
    /// so the bow hand is within the bow arm's reach (<paramref name="armLength"/>) of its shoulder at
    /// <paramref name="bowShoulder"/>: both hands shift together, so the arrow between them keeps its line. Before the
    /// camera the body stands behind the eye and below it, and a look up or down would otherwise carry the bow out of
    /// the arm's reach and leave the fist short of it, off the arrow's line.
    /// </summary>
    internal static (Vector3 BowHand, Vector3 StringHand) WithinReach((Vector3 BowHand, Vector3 StringHand) hands,
        Vector3 bowShoulder, float armLength, float firstPerson)
    {
        var toHand = hands.BowHand - bowShoulder;
        var distance = toHand.Length();
        var reach = armLength * ReachShare;
        if (firstPerson <= 0f || distance <= reach) return hands;
        var shift = toHand * ((reach / distance - 1f) * firstPerson);
        return (hands.BowHand + shift, hands.StringHand + shift);
    }

    /// <summary>
    /// Lays the bow hold over one arm's frames (<paramref name="slot"/> +1 the bow arm, -1 the string arm): the
    /// shoulder and elbow that put the fist on <paramref name="target"/>, given like the frames in the torso's own
    /// space, with the elbow swung toward the arm's pole (<paramref name="bowSide"/>, the direction out to the bow arm's
    /// own side, <paramref name="up"/> and <paramref name="forward"/> are the aim's axes in that space). <paramref name="shoulder"/> is the joint's rest
    /// place and <paramref name="socket"/> the side it slides in from as the arm lifts (<see cref="LimbFrames"/>).
    /// </summary>
    internal void ApplyArm(float slot, Vector3 shoulder, Vector3 socket, Vector3 target, Vector3 bowSide, Vector3 up,
        Vector3 forward, float handDepth, ref Quaternion upper, ref Quaternion fore)
    {
        var weight = BodyWeight();
        if (weight <= 0.001f) return;
        var p = slot > 0f ? BowElbowPole : StringElbowPole;
        var pole = bowSide * p.X + up * p.Y + forward * p.Z;
        // The socket slides with the solved frame itself, so solve, seat the shoulder and solve again
        var (solvedUpper, solvedFore) = ArmSolver.Reach(target - shoulder, pole, -handDepth);
        var seated = shoulder + socket * (LimbFrames.ShoulderSocketInward * LimbFrames.SocketWeight(solvedUpper));
        (solvedUpper, solvedFore) = ArmSolver.Reach(target - seated, pole, -handDepth);
        LimbFrames.Blend(ref upper, solvedUpper, weight);
        LimbFrames.Blend(ref fore, solvedFore, weight);
    }
}
