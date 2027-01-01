using System;
using System.Numerics;

namespace VoxelEngine.Player.Swimming;

/// <summary>
/// GL-free swim rules, ticked by <see cref="PlayerPhysics"/> while the body swims: where the held keys head the
/// swimmer (<see cref="Heading"/>), the stroke clock, and the boost a stroke gives when sprint is held and the
/// stamina pays for it. A stroke is due every <see cref="SwimConfig.StrokeSeconds"/> while a heading is held; it
/// always starts the arm stroke (<see cref="StrokeCount"/>), and with sprint held it kicks the body along the
/// heading (<see cref="BoostCount"/>, <see cref="Kick"/>). Without sprint the body paddles toward the heading at
/// <see cref="SwimConfig.PaddleSpeed"/> (<see cref="PaddleVelocity"/>).
/// </summary>
internal sealed class SwimStroke
{
    private float _timer = SwimConfig.StrokeSeconds;

    /// <summary>Counts strokes started, boosted or not, so the body starts its stroke animation on the same frame.</summary>
    public int StrokeCount { get; private set; }

    /// <summary>Counts boost strokes, the ones that kicked the body and paid stamina.</summary>
    public int BoostCount { get; private set; }

    /// <summary>Out of the water: the next stroke is ready the moment the body swims again.</summary>
    public void Leave() => _timer = SwimConfig.StrokeSeconds;

    /// <summary>
    /// The unit swim heading the held keys give, or zero with none held. <paramref name="look"/> is the 3D look
    /// direction and <paramref name="right"/> its level right axis. With <paramref name="eyeUnder"/> forward and back
    /// follow the look in 3D (looking straight down and pressing forward heads straight down); at the surface they
    /// stay level unless the look points down past <see cref="SwimConfig.SurfaceDivePitchDegrees"/>. Strafing is
    /// always level; <paramref name="up"/> and <paramref name="down"/> (Space, Ctrl) add straight up and down.
    /// </summary>
    public static Vector3 Heading(Vector3 look, Vector3 right, bool eyeUnder, bool forward, bool back, bool left,
        bool strafeRight, bool up, bool down)
    {
        var axis = look;
        if (!eyeUnder && look.Y > -MathF.Sin(MathUtils.ToRadians(SwimConfig.SurfaceDivePitchDegrees)))
            axis = new Vector3(look.X, 0f, look.Z);
        axis = axis.LengthSquared() > 1e-6f ? Vector3.Normalize(axis) : Vector3.Zero;
        right = new Vector3(right.X, 0f, right.Z);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.Zero;

        var heading = Vector3.Zero;
        if (forward) heading += axis;
        if (back) heading -= axis;
        if (strafeRight) heading += right;
        if (left) heading -= right;
        if (up) heading += Vector3.UnitY;
        if (down) heading -= Vector3.UnitY;
        return heading.LengthSquared() > 1e-4f ? Vector3.Normalize(heading) : Vector3.Zero;
    }

    /// <summary>The steady paddle velocity toward <paramref name="heading"/> without a boost, scaled by
    /// <paramref name="factor"/> (the block, status, gear and lava slowdowns) and by
    /// <see cref="SwimConfig.BackFactor"/> while <paramref name="backing"/>.</summary>
    public static Vector3 PaddleVelocity(Vector3 heading, bool backing, float factor) =>
        heading * (SwimConfig.PaddleSpeed * factor * (backing ? SwimConfig.BackFactor : 1f));

    /// <summary>The per-second rate a swimming <paramref name="velocity"/> eases toward its
    /// <paramref name="paddle"/>: faster than the paddle it glides down at <see cref="SwimConfig.GlideDrag"/>
    /// (momentum), otherwise it picks up at <see cref="SwimConfig.PaddleAccelRate"/>.</summary>
    public static float EaseRate(Vector3 velocity, Vector3 paddle) =>
        velocity.LengthSquared() > paddle.LengthSquared() ? SwimConfig.GlideDrag : SwimConfig.PaddleAccelRate;

    /// <summary>
    /// The velocity after a boost stroke's kick: <see cref="SwimConfig.BoostSpeed"/> along <paramref name="heading"/>
    /// added to the <paramref name="velocity"/> the body already has (momentum carries), its length capped at
    /// <see cref="SwimConfig.MaxSpeed"/> (scaled like the kick) unless the body was already faster.
    /// </summary>
    public static Vector3 Kick(Vector3 velocity, Vector3 heading, bool backing, float factor)
    {
        var scale = factor * (backing ? SwimConfig.BackFactor : 1f);
        var kicked = velocity + heading * (SwimConfig.BoostSpeed * scale);
        var cap = MathF.Max(SwimConfig.MaxSpeed * scale, velocity.Length());
        var speed = kicked.Length();
        return speed > cap ? kicked * (cap / speed) : kicked;
    }

    /// <summary>
    /// Advances the stroke clock by <paramref name="deltaTime"/> and starts a stroke when one is due and a
    /// <paramref name="heading"/> is held. The stroke is a boost when <paramref name="boostHeld"/> (sprint) and the
    /// <paramref name="stamina"/> pays <see cref="CombatConfig.SwimBoostCost"/> (free when <paramref name="free"/>;
    /// an exhausted or short pool refuses and the stroke is only a paddle). Returns whether this frame boosted.
    /// </summary>
    public bool Tick(float deltaTime, Vector3 heading, bool boostHeld, PlayerStamina? stamina, bool free)
    {
        _timer += Math.Max(0f, deltaTime);
        if (_timer < SwimConfig.StrokeSeconds || heading == Vector3.Zero)
            return false;
        _timer = 0f;
        StrokeCount++;
        if (!boostHeld || !CanPay(stamina, free))
            return false;
        BoostCount++;
        return true;
    }

    private static bool CanPay(PlayerStamina? stamina, bool free) =>
        free || stamina == null || stamina.CanSprint && stamina.TrySpend(CombatConfig.SwimBoostCost, free);
}
