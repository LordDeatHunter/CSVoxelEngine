using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Particles;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// A bandage wound round the forearm (<see cref="UsePose.Wrap"/>), GL-free: the free arm comes up across the body, the
/// hand with the bandage goes round its forearm <see cref="Turns"/> times, each turn quicker than the one before, and
/// pulls the end tight with a short tug that runs to the end of the use, all on the item's shared use clock so every
/// client plays the same motion from the use's start. The strip on the forearm (<see cref="WrapStrip"/>) grows with
/// the hand. The use taking effect (<see cref="Complete"/>) is the one cue for what follows: from that moment the
/// strip fades, the heal aura rises (<see cref="Emit"/>) and the arms go back, together with the heal sound the
/// use itself plays. A use let go or refused (<see cref="Cancel"/>) gets none of that: the strip unwinds from where
/// it was and the arms go back. The arms are solved in the pose's slots (the acting arm the right one, see
/// <see cref="PlayerModel.ArmsSwapped"/>), the strip lies in the free forearm's own space.
/// </summary>
internal sealed class WrapPose
{
    /// <summary>How many times the bandage goes round the forearm.</summary>
    internal const int Turns = 3;

    /// <summary>The angle about the forearm's length the winding starts at, in its own space: on the side away from the
    /// elbow's bend (the top of a forearm held across the body).</summary>
    internal const float StartAngle = -MathF.PI / 2f;

    // The use's shares: the lift, then where each turn ends (the first is the slowest, the hand finding its hold); the
    // tug takes the rest, so the pull that tightens the strip leads straight into the use taking effect
    private const float LiftEnd = 0.17f;
    private static readonly float[] TurnEnds = [0.42f, 0.63f, 0.80f];
    // How much of a turn runs at an even pace; the rest eases in and out, so the hand hangs a moment between turns
    private const float TurnEvenShare = 0.35f;
    // The share of the tug spent pulling out, and how much of the pull is then held taut to the end
    private const float TugPullShare = 0.5f;
    private const float TugHeld = 0.8f;

    // Seconds the arms take back to rest once the use is over, the pull takes to let go, a whole strip let go early
    // takes to unwind, and a strip that healed takes to fade from the moment it did
    private const float LowerSeconds = 0.3f;
    private const float TugReleaseSeconds = 0.12f;
    private const float UnwindSeconds = 0.3f;
    private const float FadeSeconds = 0.6f;

    // The free fist's place in the head's frame (x toward the acting arm, y up, z back), and what the first-person
    // body's back shift adds so the forearm stays in view
    private static readonly Vector3 FreeFist = new(0.10f, -0.21f, -0.42f);
    private static readonly Vector3 FreeFistPerBack = new(-0.1f, 1.0f, -0.9f);
    // Where the free elbow points (down and a little out), and what the back shift adds: seen from the eye the elbow
    // goes out to the side, so the forearm lies across the view instead of pointing away into it
    private static readonly Vector3 FreePole = new(-0.5f, -1f, 0.2f);
    private static readonly Vector3 FreePolePerBack = new(-3f, 2f, 0f);
    // Where the tug pulls the fist besides straight off the arm: out to its own side and a little up, never at the eye
    private static readonly Vector3 TugAside = new(0.6f, 0.2f, -0.1f);
    // How far from the forearm's axis the winding fist goes, beyond the forearm's half width
    private const float HandClearance = 0.09f;
    // How far the tug pulls the fist off the arm, and how far the wrapped arm gives with it
    private const float TugReach = 0.12f;
    private const float TugGive = 0.03f;
    // The turn share at which a winding is heard (the hand passing under the arm), and how loud
    private const float SoundAt = 0.3f;
    private const float SoundVolume = 0.35f;
    // The share of its size the roll in the winding hand gives up
    private const float HeldShrink = 0.4f;

    private bool _charging;
    private float _progress;
    // What a use that began over the end of the last one still carries of it: the arms' weight and the turns not yet
    // unwound, both running out on the clock, so a second press never snaps the pose or the strip
    private float _carryWeight;
    private float _carryWound;
    // Where the winding hand was when that use began, as turns ahead of the start: its place round the arm (the short
    // way back) and along it, both given up over the lift
    private float _carryAround;
    private float _carryAlong;
    // The winding hand's place, in turns: round the arm and along it. It follows the strip while a use runs and stays
    // where it was once the use ends, so a strip coming off never spins the hand back
    private float _handAround;
    private float _handAlong;
    // The end of the last use: seconds since, and what it left to ease out of
    private float _since;
    private float _endWeight;
    private float _endTug;
    private float _endWound;
    private bool _healCue;
    private int _sounded;

    /// <summary>How far the arms are in the pose, 0 (rest) to 1.</summary>
    internal float Weight { get; private set; }

    /// <summary>The turns on the arm, 0..<see cref="Turns"/>: the strip's leading end.</summary>
    internal float Wound { get; private set; }

    /// <summary>The tug's pull, 0..1.</summary>
    internal float Tug { get; private set; }

    /// <summary>How solid the strip is drawn, 1 until the use takes effect and falling to 0 from that moment.</summary>
    internal float Opacity { get; private set; } = 1f;

    /// <summary>Whether the last use took effect (<see cref="Complete"/>): the strip on the arm is the healed one,
    /// fading.</summary>
    internal bool Healed { get; private set; }

    /// <summary>Whether the loose end still runs from the arm to the hand.</summary>
    internal bool StrandOut => _charging && Wound > 0f && Weight > 0.5f;

    /// <summary>The item being wound (its sprite gives the strip its colors).</summary>
    internal ushort ItemId { get; private set; }

    /// <summary>Whether the strip is on the right forearm: the left hand winds it.</summary>
    internal bool OnRightArm { get; private set; }

    /// <summary>The turns wound at <paramref name="progress"/> (0..1) of the use: never falls as the use runs on.</summary>
    internal static float WoundAt(float progress)
    {
        var start = LiftEnd;
        for (var turn = 0; turn < Turns; turn++)
        {
            var end = TurnEnds[turn];
            if (progress < end)
            {
                var share = MathUtils.InverseLerp(start, end, progress);
                return turn + MathUtils.Lerp(MathUtils.SmoothStep(share), share, TurnEvenShare);
            }
            start = end;
        }
        return Turns;
    }

    /// <summary>The tug's pull at <paramref name="progress"/> (0..1) of the use: a quick pull past taut once the last
    /// turn is on, then held a little short of it until the use ends.</summary>
    internal static float TugAt(float progress)
    {
        var share = MathUtils.InverseLerp(TurnEnds[Turns - 1], 1f, progress);
        return share < TugPullShare
            ? MathUtils.EaseOutBack(share / TugPullShare)
            : MathUtils.Lerp(1f, TugHeld, MathUtils.SmoothStep((share - TugPullShare) / (1f - TugPullShare)));
    }

    /// <summary>A use begins at nothing wound. What the last one left (arms still going back, a strip still
    /// unwinding) runs out under it; a healed strip still fading is gone.</summary>
    internal void Start(ushort itemId, bool offhand)
    {
        var sameArm = OnRightArm == offhand;
        _carryWeight = sameArm ? Weight : 0f;
        _carryWound = sameArm && !Healed ? Wound : 0f;
        _carryAround = _carryWeight > 0f ? MathF.IEEERemainder(_handAround, 1f) : 0f;
        _carryAlong = _carryWeight > 0f ? _handAlong : 0f;
        ItemId = itemId;
        OnRightArm = offhand;
        _charging = true;
        _progress = 0f;
        Healed = false;
        _healCue = false;
        _sounded = 0;
        Opacity = 1f;
        Refresh();
    }

    /// <summary>Poses the use at <paramref name="progress"/> (0..1) of its length.</summary>
    internal void SetProgress(float progress)
    {
        if (!_charging) return;
        _progress = MathUtils.Clamp01(progress);
        Refresh();
    }

    /// <summary>
    /// The use took effect: the one cue everything after it runs from. The strip is whole and starts to fade now, the
    /// aura (<see cref="Emit"/>) rises, the pull lets go and the arms go back.
    /// </summary>
    internal void Complete()
    {
        if (!_charging) return;
        Wound = Turns;
        End();
        Healed = true;
        _healCue = true;
    }

    /// <summary>The use was let go or refused: nothing took effect, the strip unwinds from where it was and the arms
    /// go back.</summary>
    internal void Cancel()
    {
        if (_charging) End();
    }

    private void End()
    {
        _charging = false;
        _since = 0f;
        _endWeight = Weight;
        _endTug = Tug;
        _endWound = Wound;
    }

    /// <summary>Takes the heal cue, once: true on the first call after a use took effect.</summary>
    internal bool TakeHealCue()
    {
        var cue = _healCue;
        _healCue = false;
        return cue;
    }

    /// <summary>Advances the pose's own clock: what a new use carries over runs out, and after a use the arms go back
    /// while its strip fades (healed) or unwinds (let go).</summary>
    internal void Step(float deltaTime)
    {
        if (_charging)
        {
            _carryWeight = MathF.Max(0f, _carryWeight - deltaTime / LowerSeconds);
            _carryWound = MathF.Max(0f, _carryWound - deltaTime * Turns / UnwindSeconds);
        }
        else
        {
            _since += deltaTime;
        }
        Refresh();
    }

    private void Refresh()
    {
        if (_charging)
        {
            Weight = MathF.Max(MathUtils.SmoothStep(_progress / LiftEnd), _carryWeight);
            var own = WoundAt(_progress);
            var kept = 1f - MathUtils.SmoothStep(_progress / LiftEnd);
            Wound = MathF.Max(own, _carryWound);
            _handAround = own + _carryAround * kept;
            _handAlong = own + _carryAlong * kept;
            Tug = TugAt(_progress);
            return;
        }
        Weight = _endWeight * (1f - MathUtils.SmoothStep(_since / LowerSeconds));
        Tug = _endTug * (1f - MathUtils.SmoothStep(_since / TugReleaseSeconds));
        if (Healed)
        {
            Opacity = MathUtils.Clamp01(1f - _since / FadeSeconds);
            Wound = Opacity > 0f ? _endWound : 0f;
            return;
        }
        Wound = MathF.Max(0f, _endWound - _since * Turns / UnwindSeconds);
    }

    /// <summary>
    /// What the wrap is heard and seen to do besides the pose, for <paramref name="player"/> drawn with the given pose
    /// arguments: each winding sounds once as the hand passes it (<paramref name="local"/> the player's own, heard
    /// flat, otherwise at the arm), and the heal cue raises the heal aura round the body (<see cref="HealAura"/>;
    /// <paramref name="viewerLook"/> is the look of a viewer who is that body, its own first-person view). Nothing
    /// for a use that was let go.
    /// </summary>
    internal void Emit(PlayerModel player, Vector3 eye, float yawDeg, float pitchDeg, float backOffset,
        FireParticleSystem fire, WorldSounds sounds, bool local, Vector3? viewerLook = null)
    {
        var cue = TakeHealCue();
        if (!cue && (!_charging || _sounded >= Turns || Wound < _sounded + SoundAt)) return;
        var arm = WrapStrip.Center(player, eye, yawDeg, pitchDeg, backOffset);
        while (_charging && _sounded < Turns && Wound >= _sounded + SoundAt)
        {
            if (local) sounds.Play(SfxLibrary.PlantGroup, SoundVolume);
            else sounds.PlayAt(SfxLibrary.PlantGroup, arm, volume: SoundVolume);
            _sounded++;
        }
        if (cue)
            HealAura.Emit(fire, eye - new Vector3(0f, Camera.EyeHeight, 0f), PlayerRig.TotalHeight, viewerLook);
    }

    /// <summary>The held item's matrix in the winding hand: the roll is drawn smaller as it is paid out round the arm,
    /// so the arm and the strip on it stay in view.</summary>
    internal Matrix4x4 Held(Matrix4x4 hand, Matrix4x4 display, float scale, Vector3 grip) =>
        HeldItemPose.Pose(hand, display, scale * (1f - HeldShrink * Weight), grip);

    /// <summary>The free arm's reach: its fist put across the body before the head.</summary>
    private (Quaternion Upper, Quaternion Fore, Vector3 Shoulder) FreeArm(in Matrix4x4 head, bool mirrored,
        Vector3 shoulder, float back, float handDepth)
    {
        // The head's frame is the body's own, the slots are mirrored while the left arm acts
        var flip = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
        var fist = Vector3.Transform((FreeFist + FreeFistPerBack * back) * flip, head) * flip
                   + new Vector3(TugGive, TugGive * 0.4f, 0f) * Tug;
        return ArmSolver.SeatedReach(shoulder, Vector3.UnitX, fist, FreePole + FreePolePerBack * back, handDepth);
    }

    /// <summary>
    /// Blends the arm on <paramref name="side"/> (+1 the acting slot, -1 the free one) into the pose, in the torso's
    /// space: <paramref name="head"/> is the head's frame there, the shoulders are the slots' own,
    /// <paramref name="back"/> the first-person body's back shift and <paramref name="halfWidth"/> the forearm's.
    /// </summary>
    internal void ApplyArm(float side, in Matrix4x4 head, bool mirrored, Vector3 freeShoulder, Vector3 actingShoulder,
        float back, float handDepth, float halfWidth, ref Quaternion upper, ref Quaternion fore)
    {
        if (Weight <= 0.001f) return;
        var free = FreeArm(head, mirrored, freeShoulder, back, handDepth);
        if (side < 0f)
        {
            LimbFrames.Blend(ref upper, free.Upper, Weight);
            LimbFrames.Blend(ref fore, free.Fore, Weight);
            return;
        }
        // The winding fist goes round the free forearm in that forearm's own space, where the strip is laid
        var elbow = free.Shoulder + Vector3.Transform(new Vector3(0f, -PlayerRig.UpperArmLength, 0f), free.Upper);
        var forearm = Quaternion.Concatenate(free.Fore, free.Upper);
        var angle = StartAngle + MathF.Tau * _handAround;
        var radius = halfWidth + HandClearance;
        var out2 = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        var around = out2 * radius + new Vector3(0f, WrapStrip.HeightAt(_handAlong, handDepth), 0f);
        var pull = Vector3.Transform(out2, forearm) * 0.6f + TugAside;
        var fist = elbow + Vector3.Transform(around, forearm) + pull * (TugReach * Tug);
        ArmSolver.BlendReach(actingShoulder, -Vector3.UnitX, fist, new Vector3(0.5f, -1f, 0.3f), handDepth, Weight,
            ref upper, ref fore);
    }
}
