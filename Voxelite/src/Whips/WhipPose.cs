using System;
using System.Numerics;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Whips;

/// <summary>What a body does with the whip in its hand (<see cref="WhipPose"/>).</summary>
public enum WhipPhase : byte
{
    /// <summary>Carried, coiled in the hand.</summary>
    Carried,

    /// <summary>Wound up: swung round the right side to behind, and held there.</summary>
    Raised,

    /// <summary>The lash rolls out toward its end.</summary>
    Lashing,

    /// <summary>After the crack: the arm returns while the lash falls and is gathered in.</summary>
    Returning,
}

/// <summary>
/// The arm and body of a player using a whip, as a clock and the pose it stands for, GL-free: the wind-up carries the hand
/// out low to the right and up before the shoulder, the lash behind it, where it strains until the lash goes; the lash throws
/// the arm to straight ahead by the crack. The body code reads it as a <see cref="BladeSwingFrame"/> like any
/// blade's swing, and the lash itself (<see cref="WhipChain"/>) follows the same clock, so the local player, the others and
/// DevStudio all show one animation. Owned by <see cref="Player.PlayerModel"/>.
/// </summary>
public sealed class WhipPose
{
    // The terms of a BladeSwingFrame that a whip moves, as vectors so that a pose is blended in one go
    private readonly record struct Arm(Vector4 Joints, Vector4 Body, Vector4 Weight)
    {
        // stroke, arm yaw (negative is out to the right), shoulder, elbow; root yaw, twist, roll, lean; dip and the
        // shoulder's pull
        public static Arm Of(float stroke, float yaw, float shoulder, float elbow, float root, float twist, float roll,
            float lean, float dip, Vector3 pull) =>
            new(new Vector4(stroke, yaw, shoulder, elbow), new Vector4(root, twist, roll, lean), new Vector4(dip, pull.X, pull.Y, pull.Z));

        public static Arm Lerp(in Arm a, in Arm b, float t) => new(Vector4.Lerp(a.Joints, b.Joints, t),
            Vector4.Lerp(a.Body, b.Body, t), Vector4.Lerp(a.Weight, b.Weight, t));

        // The same joints with nothing of the swing left in them: where the arm comes back to
        public Arm Rested => new(new Vector4(0f, 0f, Joints.Z, Joints.W), Vector4.Zero, Vector4.Zero);
    }

    // The wind-up's poses and the shares of it they are reached at, then the strain a held whip creeps into. The hand
    // is held up ahead of the shoulder, the lash trailing back over it: far behind it would be out of a first-person view
    // for as long as the charge is held
    private static readonly Arm Carry = Arm.Of(0f, 0f, 0.55f, 0.6f, 0f, 0f, 0f, 0f, 0f, Vector3.Zero);
    private static readonly Arm Out = Arm.Of(1f, -0.6f, 0.7f, 0.3f, -0.12f, -0.2f, 0.03f, -0.06f, 0.5f, new Vector3(0.03f, 0f, 0f));
    private static readonly Arm Up = Arm.Of(1f, -0.85f, 1.7f, 0.45f, -0.26f, -0.4f, 0.06f, 0.05f, 0.35f, new Vector3(0.04f, 0.02f, 0.02f));
    private static readonly Arm Back = Arm.Of(1f, -0.1f, 1.75f, 0.7f, 0f, 0f, 0.05f, 0f, 0.4f, new Vector3(0.03f, 0.03f, 0.03f));
    private static readonly Arm Strained = Arm.Of(1f, -0.15f, 1.8f, 0.8f, -0.04f, -0.05f, 0.06f, 0.04f, 0.8f, new Vector3(0.03f, 0.03f, 0.04f));
    private static readonly Arm Struck = Arm.Of(1f, 0.06f, 1.95f, 0.1f, 0.2f, 0.3f, -0.03f, -0.14f, 1f, new Vector3(-0.03f, -0.01f, -0.05f));

    private const float OutAt = 0.3f, UpAt = 0.62f;

    // A strained arm trembles, more the longer it is held
    private const float TremblePerSecond = 41f, TrembleRadians = 0.014f;

    private WhipProfile? _whip;
    private Arm _from = Carry;
    private float _hold;

    /// <summary>What the body does with the whip now.</summary>
    public WhipPhase Phase { get; private set; }

    /// <summary>Seconds since the phase began.</summary>
    public float Seconds { get; private set; }

    /// <summary>How far through the wind-up a raised whip is: 1 when a lash may be let go, more while it is held.</summary>
    public float WindupShare => Seconds / WindupSeconds;

    /// <summary>How far the held charge has come, 0..1: 0 through the wind-up, 1 at the full hold.</summary>
    public float Charge => _whip?.ShareOf(Seconds) ?? 0f;

    /// <summary>Winds <paramref name="whip"/> up.</summary>
    public void Raise(WhipProfile whip) => Enter(WhipPhase.Raised, whip);

    /// <summary>Lets the lash of <paramref name="whip"/> go: it cracks <see cref="WhipConfig.LashSeconds"/> from now.</summary>
    public void Lash(WhipProfile whip) => Enter(WhipPhase.Lashing, whip);

    /// <summary>A whip wound up, or on its way out, comes down unstruck.</summary>
    public void Lower()
    {
        if (Phase is WhipPhase.Raised or WhipPhase.Lashing) Enter(WhipPhase.Carried, _whip);
    }

    /// <summary>The lash connected: it and the arm hang in the air for <paramref name="seconds"/> at the crack.</summary>
    public void HitStop(float seconds) => _hold = seconds;

    /// <summary>Advances the clock.</summary>
    public void Step(float deltaTime)
    {
        Seconds += deltaTime;
        if (Phase == WhipPhase.Lashing && Seconds >= WhipConfig.LashSeconds)
        {
            var past = Seconds - WhipConfig.LashSeconds;
            Enter(WhipPhase.Returning, _whip);
            Seconds = past;
        }
        else if (Phase == WhipPhase.Returning && _hold > 0f)
        {
            Seconds = MathF.Max(0f, Seconds - _hold);
            _hold = MathF.Max(0f, _hold - deltaTime);
        }
        else if (Phase == WhipPhase.Returning && Seconds >= MathF.Max(WhipConfig.GatherSeconds, WhipConfig.ArmReturnSeconds))
        {
            Enter(WhipPhase.Carried, _whip);
        }
    }

    /// <summary>What the body code draws: every term zero while the whip is carried.</summary>
    internal BladeSwingFrame Frame
    {
        get
        {
            var arm = Now();
            if (arm.Joints.X <= 0f) return BladeSwingFrame.None;
            return new BladeSwingFrame
            {
                Stroke = arm.Joints.X, ArmYaw = arm.Joints.Y, Shoulder = arm.Joints.Z, Elbow = arm.Joints.W,
                RootYaw = arm.Body.X, TorsoTwist = arm.Body.Y, TorsoRoll = arm.Body.Z, Lean = arm.Body.W,
                Dip = arm.Weight.X, ShoulderPull = new Vector3(arm.Weight.Y, arm.Weight.Z, arm.Weight.W),
            };
        }
    }

    private float WindupSeconds => _whip?.WindupSeconds ?? WhipConfig.DefaultWindupSeconds;

    private void Enter(WhipPhase phase, WhipProfile? whip)
    {
        _from = Now();
        _whip = whip;
        Phase = phase;
        Seconds = 0f;
        if (phase != WhipPhase.Returning) _hold = 0f;
    }

    private Arm Now() => Phase switch
    {
        WhipPhase.Raised => Raised(),
        // The arm is thrown over by three quarters of the lash's time, ahead of the tip it whips round
        WhipPhase.Lashing => Arm.Lerp(_from, Struck, MathUtils.EaseInOutCubic(Seconds / (WhipConfig.LashSeconds * 0.75f))),
        WhipPhase.Returning => Arm.Lerp(Struck, Struck.Rested, MathUtils.SmoothStep(Seconds / WhipConfig.ArmReturnSeconds)),
        _ => Arm.Lerp(_from, _from.Rested, MathUtils.SmoothStep(Seconds / WhipConfig.ArmReturnSeconds)),
    };

    private Arm Raised()
    {
        var u = WindupShare;
        var arm = u < OutAt ? Eased(Carry, Out, u / OutAt)
            : u < UpAt ? Through(Carry, Out, Up, Back, (u - OutAt) / (UpAt - OutAt))
            : u < 1f ? Through(Out, Up, Back, Back, (u - UpAt) / (1f - UpAt))
            : Arm.Lerp(Back, Strained, MathUtils.SmoothStep(Charge));
        // Wound up again before the last lash was gathered in, the arm comes from where it was
        if (Seconds < WhipConfig.ArmBlendSeconds)
            arm = Arm.Lerp(_from, arm, MathUtils.SmoothStep(Seconds / WhipConfig.ArmBlendSeconds));
        var tremble = MathF.Sin(Seconds * TremblePerSecond) * TrembleRadians * Charge;
        return arm with { Joints = arm.Joints + new Vector4(0f, tremble, tremble * 0.6f, 0f) };
    }

    // The first stretch starts at rest and runs on into the next at speed
    private static Arm Eased(in Arm from, in Arm to, float t) => Arm.Lerp(from, to, t * t * (2f - t));

    // A smooth curve through b and c, on its way from a to d
    private static Arm Through(in Arm a, in Arm b, in Arm c, in Arm d, float t) => new(
        Through(a.Joints, b.Joints, c.Joints, d.Joints, t), Through(a.Body, b.Body, c.Body, d.Body, t),
        Through(a.Weight, b.Weight, c.Weight, d.Weight, t));

    private static Vector4 Through(Vector4 a, Vector4 b, Vector4 c, Vector4 d, float t) =>
        0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
}
