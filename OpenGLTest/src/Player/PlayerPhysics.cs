using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player.Dodge;
using VoxelEngine.Player.Grapple;
using VoxelEngine.Player.Ledge;
using VoxelEngine.Player.Swimming;

namespace VoxelEngine.Player;

/// <summary>
/// The player's movement simulation, extracted from <see cref="Camera"/>: walk/fly/swim input
/// to a body position (moved through the voxel world by <see cref="BodyCollision"/>, which also
/// holds the auto-step), knockback, the water state probes and the damage <see cref="ViewShake"/>
/// it ticks. It reads and mutates the <see cref="Camera"/>'s pose and state through the
/// public/internal members Camera exposes, so the camera keeps owning the body while the
/// per-frame movement logic lives here.
/// </summary>
internal sealed class PlayerPhysics
{
    public const float BaseSpeed = 8f;
    // Shift while walking is a regular sprint; the giga boost is flight-only.
    public const float SprintMultiplier = 1.5f;
    private const float FlyBoostMultiplier = 10f;
    // Internal, like the swim speeds below, so the server's movement rules are tested against the
    // very motion the client simulates (MovementRulesTests)
    internal const float Gravity = 34f;
    internal const float JumpSpeed = 11f;
    public const float PlayerHeight = 1.8f;
    public const float PlayerRadius = 0.30f;
    // How fast a mob knockback shove decays; larger stops the slide sooner.
    private const float KnockbackDamping = 6f;

    /// <summary>The knockback speed whose decaying shove slides a standing player <paramref name="blocks"/> along the
    /// ground before it dies out (a wall or the player's own steps aside): a mob that must not push a player past an
    /// edge asks for the speed of the distance it may (<c>GustPush</c>).</summary>
    public static float KnockbackSpeedFor(float blocks) => MathF.Max(0f, blocks) * KnockbackDamping;

    /// <summary>How far a horizontal knockback of <paramref name="speed"/> slides a body before it has died away: the
    /// inverse of <see cref="KnockbackSpeedFor"/>.</summary>
    public static float KnockbackBlocksFor(float speed) => MathF.Max(0f, speed) / KnockbackDamping;
    private const float GroundMinResponse = 0.02f;
    private const float GroundSlideScale = 10f;
    private const float AirAccelRate = 6f;
    private const float FlyAccelRate = 6f;

    // Auto-step heights: sprinting runs up a full block, plain walking only half a block,
    // so a one-block terrain step still has to be jumped (or run at) on foot.
    private const float WalkStepHeight = 0.5f;
    internal const float SprintStepHeight = 1f;

    // Swimming. Water has no gravity term: vertical speed eases toward a target instead, so it
    // stays capped by SwimUpSpeed/SinkSpeed however long the player stays under. The stroke, the
    // paddle and the boost are SwimStroke's rules (tuning in SwimConfig). Shallow water still uses the
    // swim factor for its steady rise-and-paddle.
    internal const float SwimSpeedFactor = 0.5f;
    internal const float SwimUpSpeed = 4f;
    // Reaching a bank still lifts the swimmer out through SwimExitBoost below; a boost's kick stays
    // under the server's rise cap (SwimConfig.MaxSpeed).

    private readonly SwimStroke _swim = new();
    // Water depth states (WaterImmersion). A swimmer stays on the swim physics, off the ground, even
    // while a stroke up bobs it out above the float band, so it is caught by the buoyancy on the way
    // back down instead of falling through the surface; landing on ground ends the latch. A heading
    // down dives: the dive keeps the slow sink under water once the swimmer stops, until the eye
    // surfaces again, while a body under water that never dived floats back up.
    private bool _swimLatched;
    private bool _diving;
    private WaterPhase _lastPhase;

    /// <summary>Counts strokes started (boosted or paddled), so the body can start its stroke animation on the same
    /// frame.</summary>
    public int SwimStrokeCount => _swim.StrokeCount;

    /// <summary>Counts boost strokes (sprint held in water), each of which kicked the body and paid stamina.</summary>
    public int SwimBoostCount => _swim.BoostCount;

    /// <summary>Counts jumps taken (a land jump, or one off the bottom of a shallow puddle; see
    /// <see cref="Camera.JumpCount"/>).</summary>
    public int JumpCount { get; private set; }

    /// <summary>Counts air jumps taken (the cloud boots' one free jump per airtime). Kept apart from
    /// <see cref="JumpCount"/>: an air jump starts from no ground.</summary>
    public int AirJumpCount { get; private set; }

    // Space as it was last frame: the air jump needs a fresh press, so a Space held through a ground
    // jump (or across a closed menu) never fires it.
    private bool _spaceWasDown;
    // The one air jump this airtime still has: spent in the air, back on landing (and in water or flight).
    private bool _airJumpReady;
    // A climb over a ledge ended with Space still held: no ground jump until it is let go
    private bool _jumpAwaitsRelease;
    internal const float SinkSpeed = -2f;
    // Pushing into a bank while holding Space lifts the player over it, so getting out of
    // water never needs a ramp
    internal const float SwimExitBoost = 6f;
    // How far above the feet a fluid surface has to reach before it counts as swimmable; the
    // server's PlayerBodyProbe.InWater reads the same depth
    internal const float SwimDepth = 0.9f;
    // How hard a flow carries a swimmer along it, in blocks/s
    internal const float FlowPushSpeed = 2f;

    // The damage view shake; Camera feeds it through AddShake and Update ticks it once a frame.
    internal ViewShake Shake { get; } = new();

    /// <summary>Whether the last <see cref="Update"/> held the body on something it climbs (a rope) instead of
    /// letting it fall.</summary>
    public bool IsClimbing { get; private set; }

    private float _verticalVelocity;
    // Averaged flow of the fluid cells the body is in, refreshed by UpdateWaterState
    private Vector3 _waterFlow;
    // Decaying horizontal shove from a mob hit, integrated into the walk each frame
    private Vector3 _knockback;
    private Vector2 _horizontalVelocity;
    // Flight's own vertical speed, and whether the body flew last frame (a fall goes on from it once flight ends)
    private float _flightClimb;
    private bool _wasFlying;
    // The unit (x, z) heading the dodge in progress carries the body along, fixed as it starts
    private Vector2 _dodgeHeading;

    /// <summary>Vertical speed in blocks/s (positive up).</summary>
    public float VerticalVelocity => _verticalVelocity;
    /// <summary>Horizontal (x, z) speed in blocks/s.</summary>
    public Vector2 HorizontalVelocity => _horizontalVelocity;

    /// <summary>Feet-relative eye height of the body being simulated.</summary>
    public const float EyeHeight = Camera.EyeHeight;

    // The swimmer's vertical speed this frame. A paddle with the eye under (or any heading down) eases toward the
    // heading's own vertical paddle at the glide drag, so a boost's climb or dive glides off rather than stopping.
    // Otherwise it glides toward the gentle sink for a diver, and toward the float height for everyone else
    // (floating at the top of deep water, or under it without having dived), so the surface bob stays as it was.
    private float SwimVerticalTarget(Camera camera, Vector3 heading, bool eyeUnder, bool backing, float statusFactor,
        float deltaTime)
    {
        if (heading != Vector3.Zero && (eyeUnder || heading.Y < 0f))
        {
            var factor = camera.MovementFactor * statusFactor * camera.GearMoveFactor
                         * camera.FluidSwimFactor;
            var target = SwimStroke.PaddleVelocity(heading, backing, factor).Y;
            // A swimmer that never dived still floats up unless it heads down
            if (!_diving && heading.Y >= 0f)
                target = MathF.Max(target, WaterImmersion.BuoyancySpeed(camera.ImmersionShare));
            return MathUtils.Damp(_verticalVelocity, target,
                SwimStroke.EaseRate(new Vector3(0f, _verticalVelocity, 0f), new Vector3(0f, target, 0f)), deltaTime);
        }
        return _diving
            ? MathUtils.Damp(_verticalVelocity, SinkSpeed, SwimConfig.GlideDrag, deltaTime)
            : MathUtils.Damp(_verticalVelocity, WaterImmersion.BuoyancySpeed(camera.ImmersionShare),
                PlayerConfig.FloatSettleRate, deltaTime);
    }

    // A climb grows with the square of the launch speed, so this one tops a plain jump by the extra blocks
    private static readonly float SpringJumpFactor =
        MathF.Sqrt(1f + GearConfig.SpringJumpExtraBlocks * 2f * Gravity / (JumpSpeed * JumpSpeed));

    /// <summary>What worn gear multiplies a jump's speed by: more with <see cref="Items.GearAbility.SpringJump"/>
    /// (<paramref name="springs"/>), else 1. The body and the server's movement rules both read it here.</summary>
    internal static float GearJumpFactor(bool springs) => springs ? SpringJumpFactor : 1f;

    // What a jump's speed is multiplied by: a self cast's light step and spring boots lift it, an ice shell allows none
    private static float JumpFactor(Camera camera) =>
        (camera.Effects?.Ward.JumpFactor ?? 1f) * GearJumpFactor(camera.GearSpringJump);

    /// <summary>Clears the vertical, horizontal and knockback velocity (a teleport is not a fall).</summary>
    public void ResetMotion()
    {
        _verticalVelocity = 0f;
        _knockback = Vector3.Zero;
        _horizontalVelocity = Vector2.Zero;
        _flightClimb = 0f;
    }

    /// <summary>
    /// Knocks the player back from a mob hit: a horizontal shove that decays over a few tenths of
    /// a second — the normal collision still stops it, so a hit can never push the player through
    /// a wall — plus a small upward pop. Flight ignores both (and cannot be hit).
    /// </summary>
    public void AddKnockback(Camera camera, Vector3 horizontalDirection, float horizontalSpeed, float lift)
    {
        // Planted feet or a stone skin (a self cast's ward) take less of the shove, or none
        horizontalSpeed *= camera.Effects?.Ward.KnockbackFactor ?? 1f;
        horizontalDirection.Y = 0f;
        if (horizontalDirection.LengthSquared() > 1e-6f)
        {
            horizontalDirection = Vector3.Normalize(horizontalDirection);
            _knockback.X = horizontalDirection.X * horizontalSpeed;
            _knockback.Z = horizontalDirection.Z * horizontalSpeed;
        }
        if (!camera.IsFlying && lift > 0f)
            _verticalVelocity = MathF.Max(_verticalVelocity, lift);
    }

    /// <summary>
    /// The per-frame movement simulation. Camera.Awake calls this with the input; the body pose
    /// and modes (<see cref="Camera.Position"/>, Yaw, IsFlying, IsCreative) are read and written
    /// here.
    /// </summary>
    /// <param name="platforms">The live mobs; the body stands on the platforms among them (<see cref="MobPlatforms"/>)
    /// and a striking grappling hook may meet any of them.</param>
    public void Update(Camera camera, float deltaTime, IKeyboard? keyboard, ChunkManager chunkManager,
        IReadOnlyList<Mob>? platforms = null)
    {
        camera.Dodge.Update(deltaTime);
        if (keyboard == null)
        {
            camera.MarkTogglesHeld();
            _spaceWasDown = true;
        }
        if (keyboard == null || chunkManager == null)
            return;

        var spaceDown = keyboard.IsKeyPressed(Key.Space);
        var spaceEdge = spaceDown && !_spaceWasDown;
        _spaceWasDown = spaceDown;
        if (!spaceDown) _jumpAwaitsRelease = false;
        // A creative double tap may turn flight on or off this frame; that tap is never an air jump
        var flyingAtStart = camera.IsFlying;

        camera.UpdateCreativeToggle(keyboard);
        camera.UpdateFlightToggle(deltaTime, keyboard);
        // Flight that just ended, by a key or by the server, lets the body go at the speed it was climbing or sinking
        // at, though no faster upward than a jump
        if (_wasFlying && !camera.IsFlying)
            _verticalVelocity = MathF.Min(_flightClimb, JumpSpeed);
        _wasFlying = camera.IsFlying;
        camera.UpdateShoulderToggle(keyboard);
        camera.UpdateSprintLatch(keyboard.IsKeyPressed(Key.ShiftLeft));
        camera.SetShoulderBlendT(Math.Clamp(camera.ShoulderBlendT
            + (camera.IsShoulderSurf ? deltaTime : -deltaTime) / Camera.ShoulderTransitionSeconds, 0f, 1f));
        UpdateWaterState(camera, chunkManager);
        _knockback.X = MathUtils.Damp(_knockback.X, 0f, KnockbackDamping, deltaTime);
        _knockback.Z = MathUtils.Damp(_knockback.Z, 0f, KnockbackDamping, deltaTime);

        // On foot sprinting needs forward: holding only A or D (a side-sprint) runs at walking speed.
        // Flying sprints in any direction, backward, sideways and up or down included.
        // Free of stamina while creative or flying; an exhausted body cannot sprint until it has rested
        var staminaFree = camera.IsCreative || camera.IsFlying;
        // A raised guard or a charging heavy blow walks slowly and never sprints
        var guarding = (camera.Guard?.IsRaised == true || camera.ChargingHeavy) && !camera.IsFlying;
        // A drawn bow or slingshot, or a throw being wound up, walks slowly and never sprints too
        var aimingCharge = camera.ThrowCharge.HasValue && !camera.IsFlying;
        var sprinting = camera.SprintHeld && (camera.IsFlying || keyboard.IsKeyPressed(Key.W))
                        && (staminaFree || camera.Stamina?.CanSprint != false) && !guarding && !aimingCharge;
        var moveSpeed = BaseSpeed * (sprinting ? (camera.IsFlying ? FlyBoostMultiplier : SprintMultiplier) : 1f);
        var direction = camera.IsOrbit ? camera.ViewDirection : camera.GetForwardVector();
        var right = Vector3.Normalize(Vector3.Cross(direction, Vector3.UnitY));
        var forward = Vector3.Normalize(new Vector3(direction.X, 0f, direction.Z));

        Vector3 moveInput = Vector3.Zero;
        if (keyboard.IsKeyPressed(Key.W)) moveInput += forward;
        if (keyboard.IsKeyPressed(Key.S)) moveInput -= forward;
        if (keyboard.IsKeyPressed(Key.A)) moveInput -= right;
        if (keyboard.IsKeyPressed(Key.D)) moveInput += right;

        if (moveInput.LengthSquared() > 1f)
            moveInput = Vector3.Normalize(moveInput);

        // Orbit faces its motion, so it is always walking forward, never backing up.
        var backing = !camera.IsOrbit && keyboard.IsKeyPressed(Key.S) && !keyboard.IsKeyPressed(Key.W);
        if (backing && !camera.IsFlying) moveSpeed *= PlayerConfig.BackingSpeedFactor;

        // In orbit the body turns toward the motion (or, after a click, toward the aim)
        // while the camera orbits freely; everywhere else it already faces the camera. On a ledge it
        // turns to the wall instead, since W climbs there whichever way the camera looks.
        var moving = moveInput.LengthSquared() > 0.01f;
        if (camera.IsOrbit)
        {
            if (camera.Ledge.IsActive)
            {
                camera.SetOrbitPlayerYaw(MathUtils.DampAngle(camera.OrbitPlayerYaw, camera.Ledge.Grip.WallYaw, Camera.OrbitTurnRate, deltaTime));
            }
            else if (moving)
            {
                var motionYaw = MathUtils.ToDegrees(MathF.Atan2(moveInput.Z, moveInput.X));
                camera.SetOrbitPlayerYaw(MathUtils.DampAngle(camera.OrbitPlayerYaw, motionYaw, Camera.OrbitTurnRate, deltaTime));
            }
            else if (camera.HasActionTarget)
            {
                camera.SetOrbitPlayerYaw(MathUtils.DampAngle(camera.OrbitPlayerYaw, camera.ActionYaw, Camera.OrbitTurnRate, deltaTime));
                var remaining = camera.ActionYaw - camera.OrbitPlayerYaw;
                remaining -= MathF.Round(remaining / 360f) * 360f;
                if (Math.Abs(remaining) < 0.5f)
                    camera.ClearActionTarget();
            }
        }
        else
        {
            camera.SetOrbitPlayerYaw(camera.Yaw);
        }

        // Flight ignores the water entirely, so a submerged player can still fly out.
        // Creative mode on foot swims like survival. Floating and swimming stroke; wading (under
        // half the body in, a one-block pool) walks, slowed, and jumps as on land.
        var phase = camera.WaterPhase;
        var swimming = camera.IsInWater && !camera.IsFlying
                       && (phase >= WaterPhase.Float || (_swimLatched && !camera.IsGrounded));
        var wading = camera.IsInWater && !camera.IsFlying && !swimming;
        if (camera.IsFlying || camera.IsGrounded && !swimming)
            _swimLatched = false;
        else if (swimming)
            _swimLatched = true;
        // The dive ends once the eye is back above the surface, or the body out of the swim
        if (!swimming && !_swimLatched || _lastPhase == WaterPhase.Swim && phase != WaterPhase.Swim)
            _diving = false;
        _lastPhase = phase;
        // The air jump's charge is spent in the air and comes back on landing; water and flight refill it too
        if (camera.IsGrounded || camera.IsInWater || camera.IsFlying)
            _airJumpReady = true;
        // Ctrl on foot crouches: slower, never sprinting. While flying Ctrl is "down" instead.
        var sneaking = keyboard.IsKeyPressed(Key.ControlLeft) && !camera.IsFlying && !swimming;
        camera.SetSneaking(sneaking);
        var velocity = Velocity;
        _grapple.Update(camera, deltaTime, keyboard, chunkManager, platforms, ref velocity);
        Velocity = velocity;
        // While the hook holds, Space is its reel and nothing else (no jump, dodge, glider, ledge, climb or stroke), and
        // one still held when it lets go starts no jump
        if (camera.Grapple.IsAttached)
        {
            _jumpAwaitsRelease |= spaceDown;
            spaceDown = false;
            spaceEdge = false;
        }
        // A fresh Space press with back held alone, or with sprint held and a side key (with or without back), is a
        // dodge, not a jump: a slide along the ground that way, through which no blow lands (PlayerDodge)
        if (spaceEdge && camera.IsGrounded && !camera.IsFlying && !camera.IsInWater && !camera.IsOrbit && !sneaking
            && !guarding
            && DodgeRules.DirectionOf(keyboard.IsKeyPressed(Key.W), keyboard.IsKeyPressed(Key.S),
                keyboard.IsKeyPressed(Key.A), keyboard.IsKeyPressed(Key.D),
                sprinting: camera.SprintHeld && (staminaFree || camera.Stamina?.CanSprint != false)) is { } dodgeDirection
            && camera.Dodge.TryStart(dodgeDirection, camera.Stamina, staminaFree))
            _dodgeHeading = DodgeRules.Heading(dodgeDirection, forward, right);
        var dodging = camera.Dodge.IsActive && !camera.IsFlying && !swimming;
        camera.SetSprinting(sprinting && moving && !camera.IsFlying && !swimming && camera.IsGrounded && !sneaking);
        // Sprint held in the water is the boost swim: it refills nothing, and each boost stroke pays its own cost
        var swimBoostHeld = swimming && camera.SprintHeld && !guarding && !aimingCharge
                            && (staminaFree || camera.Stamina?.CanSprint != false);
        camera.Stamina?.Tick(deltaTime,
            PlayerStamina.Classify(camera.IsSprinting, !camera.IsGrounded && !camera.IsInWater, moving,
                swimBoosting: swimBoostHeld && moving, clinging: camera.Ledge.IsActive), staminaFree);
        // Worn ledge_climb gear: a ledge caught at head height holds the body, and the frame is the hold's alone
        if (StepLedge(camera, deltaTime, keyboard, chunkManager, spaceDown, swimming || wading, dodging, staminaFree))
            return;
        if (StepGrapple(camera, deltaTime, chunkManager, moveInput, swimming || wading, dodging))
            return;
        // A worn glider: Space in the air opens it, but only once the cloud boots' air jump is spent, and folds it
        if (StepGlide(camera, deltaTime, chunkManager, platforms, moveInput, swimming || wading, dodging,
                opens: spaceEdge && !flyingAtStart && !AirJumpReady(camera, staminaFree), folds: spaceEdge, out var folded))
            return;
        if (folded) spaceEdge = false;
        if (swimming) moveSpeed *= SwimSpeedFactor;
        if (wading) moveSpeed *= PlayerConfig.WadeSpeedFactor;
        // The crouch replaces a sprint or a wade, but stacks on backing up
        if (sneaking)
            moveSpeed = BaseSpeed * PlayerConfig.SneakSpeedFactor * (backing ? PlayerConfig.BackingSpeedFactor : 1f);
        if (guarding)
            moveSpeed *= camera.ChargingHeavy ? CombatConfig.HeavyChargeMoveFactor : CombatConfig.GuardMoveFactor;
        if (aimingCharge) moveSpeed *= PlayerConfig.ChargeMoveFactor;
        // Pass-through blocks scale the walk instead of blocking it; flight is noclip.
        // A slowing status effect (frostburn) or the cold scales the same way, the slower of the two; flight ignores them.
        camera.SetMovementFactor(BlockMoveFactor(camera, chunkManager));
        // A self cast's quickening (a ward's speed factor) lifts the walk on top of whatever slows it
        var statusFactor = Math.Min(camera.Effects?.MoveFactor ?? 1f, camera.ClimateMoveFactor)
                           * (camera.Effects?.Ward.SpeedFactor ?? 1f);
        if (!camera.IsFlying) moveSpeed *= camera.MovementFactor * statusFactor * camera.GearMoveFactor;
        // A thick fluid (lava, oil) drags the walk (and the stroke below) by its swim speed on body contact,
        // so a sprint cannot carry through a shallow dip.
        if (!camera.IsFlying) moveSpeed *= camera.FluidSwimFactor;
        var wish = new Vector2(moveInput.X * moveSpeed, moveInput.Z * moveSpeed);
        float accelRate;
        var shallowRise = false;
        // The swim heading (SwimStroke.Heading): the look in 3D with the eye under, level at the surface
        var swimHeading = Vector3.Zero;
        var eyeUnder = phase == WaterPhase.Swim;
        if (camera.IsFlying)
            accelRate = FlyAccelRate;
        else if (swimming)
        {
            // In shallow water Space swims straight up at once, no stroke to wait for, and the WASD
            // direction paddles steadily at the swim pace, so a ledge ahead is pushed against and climbed out at once
            shallowRise = !_diving && spaceDown
                          && PlayerBodyProbe.GroundedWithin(camera.Position, PlayerConfig.ShallowSwimDepth, chunkManager);
            if (shallowRise)
            {
                accelRate = AirAccelRate;
                _swim.Leave();
            }
            else
            {
                // A steady slow paddle toward the heading; sprint held turns each stroke into a boost that adds
                // to the speed the body has, which the water then eases back toward the paddle
                swimHeading = SwimStroke.Heading(direction, right, eyeUnder, keyboard.IsKeyPressed(Key.W),
                    keyboard.IsKeyPressed(Key.S), keyboard.IsKeyPressed(Key.A), keyboard.IsKeyPressed(Key.D),
                    spaceDown, keyboard.IsKeyPressed(Key.ControlLeft));
                var swimFactor = camera.MovementFactor * statusFactor * camera.GearMoveFactor
                                 * camera.FluidSwimFactor;
                var paddle = SwimStroke.PaddleVelocity(swimHeading, backing, swimFactor);
                wish = new Vector2(paddle.X, paddle.Z);
                if (_swim.Tick(deltaTime, swimHeading, swimBoostHeld, camera.Stamina, staminaFree))
                {
                    var kicked = SwimStroke.Kick(new Vector3(_horizontalVelocity.X, _verticalVelocity,
                        _horizontalVelocity.Y), swimHeading, backing, swimFactor);
                    _horizontalVelocity = new Vector2(kicked.X, kicked.Z);
                    _verticalVelocity = kicked.Y;
                }
                accelRate = SwimStroke.EaseRate(new Vector3(_horizontalVelocity.X, 0f, _horizontalVelocity.Y),
                    new Vector3(paddle.X, 0f, paddle.Z));
                if (swimHeading.Y < -SwimConfig.DiveHeadingShare)
                    _diving = true;
            }
        }
        else if (camera.IsGrounded)
        {
            camera.SetGroundFriction(SampleGroundFriction(camera, chunkManager));
            accelRate = GroundAccelRate(camera.GroundFriction);
        }
        else
        {
            accelRate = AirAccelRate;
        }
        if (!swimming) _swim.Leave();
        if (dodging)
        {
            // The dodge commits the body: its own speed along the heading it started on, whatever is held
            _horizontalVelocity = _dodgeHeading * (DodgeRules.SpeedAt(camera.Dodge.Progress)
                * camera.MovementFactor * statusFactor * camera.GearMoveFactor);
        }
        else if (_grapple.Coasting && !camera.IsGrounded && !swimming && !camera.IsFlying)
        {
            // Let go of a rope, the body coasts on the swing's momentum until it lands (GrappleSwing.Coast)
            _horizontalVelocity = GrappleSwing.Coast(_horizontalVelocity, wish, accelRate, deltaTime);
        }
        else
        {
            _grapple.Land();
            _horizontalVelocity.X = MathUtils.Damp(_horizontalVelocity.X, wish.X, accelRate, deltaTime);
            _horizontalVelocity.Y = MathUtils.Damp(_horizontalVelocity.Y, wish.Y, accelRate, deltaTime);
        }

        var intendedSpeed = _horizontalVelocity.Length();
        camera.UpdateHeadMotion(deltaTime, intendedSpeed, moving, swimming, sprintHeld: sprinting,
            strafe: Vector3.Dot(moveInput, right));
        Shake.Update(deltaTime);

        var frameMovement = new Vector3(_horizontalVelocity.X * deltaTime, 0f, _horizontalVelocity.Y * deltaTime);
        IsClimbing = false;

        // Mob knockback rides the walk like the water flow below: a decaying horizontal shove that
        // the same axis moves still stop against a wall. Flight clears it (it cannot be hit).
        if (camera.IsFlying)
        {
            _knockback = Vector3.Zero;
        }
        else
        {
            frameMovement.X += _knockback.X * deltaTime;
            frameMovement.Z += _knockback.Z * deltaTime;
        }

        // Flowing water carries the player with it, swimming or wading. Added before the horizontal
        // moves below, so the push is still stopped by a wall rather than shoving the player through it.
        if (swimming || wading)
        {
            frameMovement.X += _waterFlow.X * FlowPushSpeed * deltaTime;
            frameMovement.Z += _waterFlow.Z * FlowPushSpeed * deltaTime;
        }

        if (camera.IsFlying)
        {
            var verticalInput = 0f;
            if (spaceDown) verticalInput += 1f;
            if (keyboard.IsKeyPressed(Key.ControlLeft)) verticalInput -= 1f;
            _verticalVelocity = 0f;
            _flightClimb = verticalInput * moveSpeed;
            frameMovement.Y = _flightClimb * deltaTime;
        }
        else if (swimming)
        {
            // Standing on the bottom of a shallow puddle still jumps, so wading out of one works
            if (camera.IsGrounded && spaceDown && PayJump(camera, staminaFree))
            {
                _verticalVelocity = JumpSpeed * JumpFactor(camera);
                JumpCount++;
                camera.SetGrounded(false);
            }
            else
            {
                // Only while the body is still well under: at the surface the rise would lift it out and
                // hop it along the top, so there Space does nothing (a bank is left through SwimExitBoost)
                if (shallowRise && camera.ImmersionShare > PlayerConfig.WaterFloatRestShare + 0.05f)
                    _verticalVelocity = MathF.Max(_verticalVelocity, SwimUpSpeed);
                _verticalVelocity = SwimVerticalTarget(camera, swimHeading, eyeUnder, backing, statusFactor,
                    deltaTime);
            }

            frameMovement.Y = _verticalVelocity * deltaTime;
        }
        else if (!dodging && PlayerBodyProbe.OnClimbable(camera.Position, chunkManager)
                 && (spaceDown || !camera.IsGrounded))
        {
            // On a rope gravity lets go: Space climbs, crouch descends, neither hangs still. A body standing at the
            // rope's foot stays on the ordinary ground path until it starts up. The air jump is ready again
            var climb = (spaceDown ? 1f : 0f) - (keyboard.IsKeyPressed(Key.ControlLeft) ? 1f : 0f);
            _verticalVelocity = ClimbVelocity(climb, camera.SprintHeld, camera.Stamina, staminaFree, deltaTime);
            _airJumpReady = true;
            IsClimbing = true;
            frameMovement.Y = _verticalVelocity * deltaTime;
        }
        else
        {
            // A dodge stays down in its slide: no jump of either kind starts until it is over
            if (!dodging && camera.IsGrounded && spaceDown && !_jumpAwaitsRelease && PayJump(camera, staminaFree))
            {
                _verticalVelocity = JumpSpeed * JumpFactor(camera);
                JumpCount++;
                camera.SetGrounded(false);
            }
            else if (!dodging && spaceEdge && _airJumpReady && camera.GearAirJump && !flyingAtStart && !camera.IsFlying
                     && !camera.IsInWater && PayJump(camera, staminaFree))
            {
                // The cloud boots' air jump, a fresh Space press while airborne: as high as a ground jump,
                // the horizontal speed (sprint momentum) kept, and JumpCount never moved
                _verticalVelocity = JumpSpeed * JumpFactor(camera);
                _airJumpReady = false;
                AirJumpCount++;
            }

            _verticalVelocity -= Gravity * (camera.Effects?.Ward.GravityFactor ?? 1f) * deltaTime;
            // A cobweb (or any block with a fall speed) holds the fall to a crawl
            var fallCap = PlayerBodyProbe.FallCap(camera.Position, chunkManager);
            if (fallCap > 0f && _verticalVelocity < -fallCap)
                _verticalVelocity = -fallCap;
            frameMovement.Y = _verticalVelocity * deltaTime;
        }

        // Flight is noclip: it moves straight through walls, so no axis stepping.
        if (camera.IsFlying)
        {
            camera.MoveBy(frameMovement);
            camera.SetGrounded(false);
            _platform = null;
            camera.UpdateShoulderOffset(chunkManager, deltaTime);
            camera.RefreshEyeWaterState(chunkManager);
            return;
        }

        var horizontalStart = camera.Position;
        // A crouched body on the ground slows as its footing runs out toward an edge (CrouchEdge), per axis, so it
        // creeps up to the edge, walks along one at full speed and only tips off if it keeps pushing. Only the
        // frame's move is scaled, not the velocity, so the slowdown is the same at every frame rate. Jumping,
        // flying, swimming and climbing are not grounded walking and skip it.
        if (sneaking && camera.IsGrounded && !swimming && !IsClimbing)
        {
            var edgeStart = camera.Position;
            frameMovement.X *= CrouchEdge.SpeedFactor(edgeStart, 0, frameMovement.X, chunkManager);
            frameMovement.Z *= CrouchEdge.SpeedFactor(edgeStart, 2, frameMovement.Z, chunkManager);
        }
        var afterX = BodyCollision.MoveOnAxis(camera.Position, frameMovement.X, 0, chunkManager, out var collidedX);
        var afterZ = BodyCollision.MoveOnAxis(afterX, frameMovement.Z, 2, chunkManager, out var collidedZ);
        camera.SetPosition(afterZ);

        // Auto-step: on foot and grounded, a low ledge is climbed instead of stopping the
        // move — sprinting clears a full block, walking only half. The raised attempt replays
        // the frame's horizontal move from the pre-move spot, so the climb never overshoots.
        var steppedThisFrame = false;
        if (!swimming && camera.IsGrounded && (collidedX || collidedZ)
            && BodyCollision.TryStepUp(horizontalStart, frameMovement,
                camera.IsSprinting ? SprintStepHeight : WalkStepHeight, chunkManager) is { } stepped)
        {
            camera.SetPosition(stepped);
            steppedThisFrame = true;
        }
        if (!steppedThisFrame)
        {
            if (collidedX) _horizontalVelocity.X = 0f;
            if (collidedZ) _horizontalVelocity.Y = 0f;
        }

        // Swimming into a wall while holding Space climbs it. The boost is applied before the
        // vertical move so the lift lands in the same frame as the collision.
        if (swimming && (collidedX || collidedZ) && spaceDown)
        {
            _verticalVelocity = MathF.Max(_verticalVelocity, SwimExitBoost);
            frameMovement.Y = _verticalVelocity * deltaTime;
        }

        var feetBefore = camera.Position.Y - EyeHeight;
        var afterY = BodyCollision.MoveOnAxis(camera.Position, frameMovement.Y, 1, chunkManager, out var collidedY);
        camera.SetPosition(afterY);
        // A fall from high up goes through a lily pad into the water; the pad breaks where the world is authoritative
        if (collidedY && frameMovement.Y < 0f && LilyPads.Plunge(chunkManager, camera.Position, -_verticalVelocity) is { } plunged)
        {
            camera.SetPosition(plunged);
            collidedY = false;
        }
        // A swimmer surfacing gently (Space, no sprint) under a lily pad that stops its rise is pulled up onto it
        if (swimming && collidedY && frameMovement.Y > 0f && spaceDown && !camera.SprintHeld
            && LilyPads.ClimbOnto(chunkManager, camera.Position) is { } onPad)
        {
            camera.SetPosition(onPad);
            collidedY = false;
            _verticalVelocity = 0f;
        }

        if (collidedY)
        {
            if (frameMovement.Y < 0f)
            {
                camera.SetGrounded(true);
                // A bounce block (a slime block) springs the body back up at a share of its
                // impact; the grounded frame is what the fall tracker reads as a cushioned
                // landing, so it never bills damage. Anything else stops dead.
                var impact = -_verticalVelocity;
                _verticalVelocity = impact >= PlayerConfig.SlimeBlockBounceMinSpeed
                                    && BounceBelow(camera, chunkManager)
                    ? impact * PlayerConfig.SlimeBlockBounceRestitution
                    : 0f;
            }
            else
            {
                _verticalVelocity = 0f;
            }
        }
        else
        {
            camera.SetGrounded(false);
        }

        if (frameMovement.Y <= 0f)
            HoldInSinkLayer(camera, chunkManager, feetBefore, deltaTime);

        RidePlatform(camera, platforms, chunkManager, feetBefore, deltaTime);
        var tethered = Velocity;
        GrappleMotion.Tether(camera, chunkManager, ref tethered);
        Velocity = tethered;

        camera.UpdateShoulderOffset(chunkManager, deltaTime);
        camera.RefreshEyeWaterState(chunkManager);
    }

    /// <summary>
    /// The ledge hold's frame (<see cref="LedgeClimb"/>, <see cref="LedgeRules"/>): an airborne body with Space held
    /// catches a ledge in reach, then rides the hold instead of the walk and the fall, held still, pulled up with W or
    /// slid back without it. Flight, water, a rope or a dodge wins over a ledge and lets go of one. A climb that ends on
    /// top stands the body there with no ground jump until Space is let go. Returns whether the hold took the frame.
    /// </summary>
    private bool StepLedge(Camera camera, float deltaTime, IKeyboard keyboard, ChunkManager chunks, bool spaceDown,
        bool inWater, bool dodging, bool free)
    {
        var ledge = camera.Ledge;
        var allowed = camera.GearLedgeClimb && !camera.IsFlying && !inWater && !dodging
                      && !PlayerBodyProbe.OnClimbable(camera.Position, chunks);
        var yaw = MathUtils.ToRadians(camera.PlayerYaw);
        var step = ledge.Update(deltaTime, camera.Position, new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw)),
            _verticalVelocity, camera.IsGrounded, allowed, spaceDown, keyboard.IsKeyPressed(Key.W), chunks,
            camera.Stamina, free);
        if (step == LedgeStep.Released) return false;

        ResetMotion();
        IsClimbing = false;
        _platform = null;
        camera.Glide.Fold();
        camera.SetSneaking(false);
        camera.SetPosition(ledge.Eye);
        camera.SetGrounded(step == LedgeStep.Finished);
        _jumpAwaitsRelease |= step == LedgeStep.Finished;
        SettleView(camera, deltaTime, chunks);
        return true;
    }

    /// <summary>
    /// The swing's frame (<see cref="GrappleMotion.Swing"/>): a body the held hook hangs or reels swings on the rope
    /// instead of walking and falling. Returns whether the swing took the frame.
    /// </summary>
    private bool StepGrapple(Camera camera, float deltaTime, ChunkManager chunks, Vector3 moveInput, bool inWater,
        bool dodging)
    {
        var velocity = Velocity;
        if (GrappleMotion.Swing(camera, deltaTime, chunks, moveInput, inWater, dodging, ref velocity) is not { } grounded)
            return false;
        Velocity = velocity;
        IsClimbing = false;
        _platform = null;
        camera.Glide.Fold();
        camera.SetSprinting(false);
        camera.SetGrounded(grounded);
        SettleView(camera, deltaTime, chunks);
        return true;
    }

    // Whether a press of Space in the air is the cloud boots' air jump, which goes before the glider
    private bool AirJumpReady(Camera camera, bool free) =>
        camera.GearAirJump && _airJumpReady
        && (free || camera.GearSpringJump || camera.Stamina == null || camera.Stamina.Current >= CombatConfig.JumpCost);

    /// <summary>
    /// The glide's frame (<see cref="Glide.GlideWing"/>): a body in the air under its open glider flies after the look
    /// (under a parachute it sinks, steered by <paramref name="moveInput"/>) instead of walking and falling, stopped by
    /// walls and carried by a mob's shove. A press (<paramref name="opens"/>)
    /// opens it; another (<paramref name="folds"/>), the ground, water, flight, a dodge, something to climb, a block that
    /// slows or holds the body and a glider taken off or changed for another fold it. <paramref name="folded"/> says a press was spent on folding.
    /// Returns whether the glide took the frame.
    /// </summary>
    private bool StepGlide(Camera camera, float deltaTime, ChunkManager chunks, IReadOnlyList<Mob>? platforms,
        Vector3 moveInput, bool inWater, bool dodging, bool opens, bool folds, out bool folded)
    {
        folded = false;
        var glide = camera.Glide;
        glide.Tick(deltaTime);
        if (camera.GearGlide is not { } wing || camera.IsFlying || camera.IsGrounded || inWater || dodging
            || (glide.IsOpen ? glide.Profile != wing : !opens) || PlayerBodyProbe.OnClimbable(camera.Position, chunks)
            || BlockMoveFactor(camera, chunks) < 1f || BodyCollision.BodyCollides(camera.Position, chunks))
        {
            glide.Fold();
            return false;
        }
        if (glide.IsOpen && folds)
        {
            glide.Fold();
            folded = true;
            return false;
        }
        if (!glide.IsOpen && !glide.TryOpen(wing, Velocity, camera.ViewDirection)) return false;

        // A slowed body glides no faster than it could run, which is what the server holds it to (MovementRules.SlowedPace)
        var slow = Math.Min(camera.Effects?.MoveFactor ?? 1f, camera.ClimateMoveFactor);
        var velocity = glide.Step(deltaTime, camera.ViewDirection, new Vector2(moveInput.X, moveInput.Z), camera.PlayerYaw,
            slow < 1f ? BaseSpeed * SprintMultiplier * slow : float.PositiveInfinity);
        _grapple.Land();
        var move = (velocity + _knockback) * deltaTime;
        var feetBefore = camera.Position.Y - EyeHeight;
        var position = BodyCollision.MoveOnAxis(camera.Position, move.X, 0, chunks, out var hitX);
        position = BodyCollision.MoveOnAxis(position, move.Z, 2, chunks, out var hitZ);
        position = BodyCollision.MoveOnAxis(position, velocity.Y * deltaTime, 1, chunks, out var landed);
        camera.SetPosition(position);
        velocity = new Vector3(hitX ? 0f : velocity.X, landed ? 0f : velocity.Y, hitZ ? 0f : velocity.Z);
        if (hitX || hitZ) glide.SlowTo(new Vector2(velocity.X, velocity.Z));
        Velocity = velocity;
        IsClimbing = false;
        camera.SetSneaking(false);
        camera.SetSprinting(false);
        if (camera.IsOrbit) camera.SetOrbitPlayerYaw(glide.Heading);
        camera.SetGrounded(landed);
        HoldInSinkLayer(camera, chunks, feetBefore, deltaTime);
        RidePlatform(camera, platforms, chunks, feetBefore, deltaTime);
        // A dive widens the view as a sprint does, and a turn or a parachute's drift leans it
        SettleView(camera, deltaTime, chunks, glide.Speed, glide.IsDiving, glide.Bank);
        if (camera.IsGrounded) glide.Fold();
        return true;
    }

    // The view's end of a frame a hold took over (a ledge, the rope, a glider): the head and shake settle, the shoulder
    // camera and the eye's water follow the body; a glide hurries and leans the view
    private void SettleView(Camera camera, float deltaTime, ChunkManager chunks, float speed = 0f, bool hurried = false,
        float lean = 0f)
    {
        camera.UpdateHeadMotion(deltaTime, speed, moving: speed > 0f, swimming: false, sprintHeld: hurried, strafe: lean);
        Shake.Update(deltaTime);
        camera.UpdateShoulderOffset(chunks, deltaTime);
        camera.RefreshEyeWaterState(chunks);
    }

    // The grappling hook's hold on the motion
    private readonly GrappleMotion _grapple = new();

    // The body's whole velocity, the two stored parts together
    private Vector3 Velocity
    {
        get => new(_horizontalVelocity.X, _verticalVelocity, _horizontalVelocity.Y);
        set
        {
            _horizontalVelocity = new Vector2(value.X, value.Z);
            _verticalVelocity = value.Y;
        }
    }

    // The platform mob the body stood on at the end of the last update, or null
    private Mob? _platform;

    /// <summary>Whether the body stands on a platform mob (<see cref="MobPlatforms"/>).</summary>
    public bool IsOnPlatform => _platform != null;

    /// <summary>
    /// A platform mob (<see cref="MobPlatforms.Catch"/>, a sky jellyfish's bell) holds a body that came down onto
    /// its top: the feet rest on it and the body is carried along by the mob's velocity, a frame ahead since the
    /// mobs move after the player, through the collision sweep so the ride never pushes it into a block. The
    /// body counts as grounded, so it walks, jumps and lands there as on any ground. The frame it is caught the
    /// mob is told how hard (<see cref="Mob.LandedOn"/>).
    /// </summary>
    private void RidePlatform(Camera camera, IReadOnlyList<Mob>? platforms, ChunkManager chunkManager,
        float feetBefore, float deltaTime)
    {
        var ridden = _platform;
        _platform = platforms == null
            ? null
            : MobPlatforms.Catch(platforms, camera.Position, feetBefore, _verticalVelocity, _platform, deltaTime);
        if (_platform == null) return;
        if (!ReferenceEquals(_platform, ridden))
            _platform.LandedOn(MathF.Max(0f, _platform.Velocity.Y - _verticalVelocity));

        var carry = _platform.Velocity * deltaTime;
        var lift = MobPlatforms.TopOf(_platform) + carry.Y - (camera.Position.Y - EyeHeight);
        var position = BodyCollision.MoveOnAxis(camera.Position, lift, 1, chunkManager, out _);
        position = BodyCollision.MoveOnAxis(position, carry.X, 0, chunkManager, out _);
        position = BodyCollision.MoveOnAxis(position, carry.Z, 2, chunkManager, out _);
        camera.SetPosition(position);
        camera.SetGrounded(true);
        _verticalVelocity = 0f;
    }

    /// <summary>
    /// A sink block's soft top layer (<see cref="SinkLayer"/>, a cloud) holds a body whose feet stand
    /// in it: they descend no faster than <see cref="PlayerConfig.SinkBlockSpeed"/> (a fall is caught
    /// at the layer's top) until they rest on the block's solid part, and the body counts as grounded
    /// meanwhile, so it jumps, steps and lands as on any ground. The held point lies between where the
    /// feet were and where the collision sweep took them, so it is free.
    /// </summary>
    private void HoldInSinkLayer(Camera camera, ChunkManager chunkManager, float feetBefore, float deltaTime)
    {
        if (PlayerBodyProbe.SinkLayerTop(camera.Position, chunkManager) is not { } top)
            return;

        var feet = camera.Position.Y - EyeHeight;
        var held = SinkLayer.HoldFeet(feetBefore, feet, top, PlayerConfig.SinkBlockSpeed, deltaTime);
        if (held > feet)
            camera.SetPosition(camera.Position with { Y = held + EyeHeight });
        camera.SetGrounded(true);
        _verticalVelocity = MathF.Max(_verticalVelocity, -PlayerConfig.SinkBlockSpeed);
    }

    /// <summary>
    /// Whether the cell under the body's feet is a bounce block: the block the feet just landed
    /// on, read a hair below the feet so a body resting flush on a block top finds that block
    /// rather than its own (air) cell.
    /// </summary>
    public static bool BounceBelow(Camera camera, ChunkManager chunks)
    {
        var feetY = camera.Position.Y - EyeHeight;
        var cellY = MathUtils.FloorToInt(feetY - 0.05f);
        var id = chunks.GetBlockGlobal(MathUtils.FloorToInt(camera.Position.X), cellY,
            MathUtils.FloorToInt(camera.Position.Z));
        return BlockType.BouncesAt(id);
    }

    /// <summary>
    /// Recomputes <see cref="Camera.IsInWater"/> and <see cref="Camera.IsEyeInWater"/> from the
    /// fluid cells the body overlaps, and averages those cells' flow directions into the push
    /// applied while swimming. A fluid surface sits below its cell top (8/9 of a block for a
    /// source, less for a flowing skirt), so both tests compare real surface heights instead of
    /// merely asking whether the cell holds water. The highest surface over the whole body sets
    /// <see cref="Camera.ImmersionShare"/> and <see cref="Camera.WaterPhase"/> (<see cref="WaterImmersion"/>).
    /// </summary>
    public void UpdateWaterState(Camera camera, ChunkManager chunkManager)
    {
        var position = camera.Position;
        var feetY = position.Y - EyeHeight;

        var swimMin = new Vector3(position.X - PlayerRadius, feetY, position.Z - PlayerRadius);
        var swimMax = new Vector3(position.X + PlayerRadius, feetY + SwimDepth, position.Z + PlayerRadius);
        VoxelCoords.CellRange(swimMin, swimMax, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        // The whole body's cells, for how much of it is under (the swim band is their lower part)
        var scanTopY = Math.Max(maxY, MathUtils.FloorToInt(feetY + PlayerHeight));

        // One pass over the footprint answers all three questions: whether any cell in the swim
        // band is deep enough to swim in, which way the ones that are actually flow, and how high
        // the highest fluid surface over the body reaches
        var inWater = false;
        var flowSum = Vector3.Zero;
        var flowCells = 0;
        var surfaceTop = float.NegativeInfinity;
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= scanTopY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var surface = chunkManager.GetFluidSurfaceGlobal(x, y, z);
            if (surface > surfaceTop) surfaceTop = surface;
            if (y > maxY || surface <= feetY) continue;

            inWater = true;

            var cellFlow = chunkManager.GetFluidFlowGlobal(x, y, z);
            if (cellFlow == Vector3.Zero) continue; // a still cell must not dilute the average

            flowSum += cellFlow;
            flowCells++;
        }

        _waterFlow = flowCells > 0 ? flowSum / flowCells : Vector3.Zero;
        camera.SetInWater(inWater);
        var (eyeX, eyeY, eyeZ) = position.BlockCell();
        camera.SetEyeInWater(PlayerBodyProbe.EyeInFluid(position, chunkManager, out var eyeFluid));
        camera.SetEyeFluid(eyeFluid);

        camera.UpdateEyeWaterSurface(chunkManager, eyeX, eyeY, eyeZ);
        var share = WaterImmersion.Share(feetY, surfaceTop);
        camera.SetImmersion(share, WaterImmersion.PhaseOf(share, camera.IsEyeInWater));

        // Lava burns on body contact, not just eye contact: a wade through a shallow pool
        // keeps the eye dry but still has to hurt. The one rule lives in PlayerBodyProbe, which
        // the server also reads for every connected player.
        camera.SetInLava(PlayerBodyProbe.InLava(position, chunkManager));
        camera.SetFluidSwimFactor(PlayerBodyProbe.SwimFactor(position, chunkManager));
    }

    /// <summary>
    /// Movement speed multiplier from the pass-through blocks the body currently occupies: the
    /// smallest <see cref="BlockType.MovementSpeedOf"/> among them, or 1 when none. A block with a
    /// positive movement speed does not collide (see <see cref="BodyCollision.BodyCollides"/>) but scales the
    /// player's speed while they wade through it, so leaves slow a walk without stopping it.
    /// </summary>
    private float BlockMoveFactor(Camera camera, ChunkManager chunkManager)
    {
        var position = camera.Position;
        var min = new Vector3(position.X - PlayerRadius, position.Y - EyeHeight, position.Z - PlayerRadius);
        var max = new Vector3(position.X + PlayerRadius, position.Y - EyeHeight + PlayerHeight, position.Z + PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);

        var factor = 1f;
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var speed = BlockType.MovementSpeedOf(chunkManager.GetBlockGlobal(x, y, z));
            if (speed > 0f && speed < factor)
                factor = speed;
        }

        return factor;
    }

    internal static float GroundAccelRate(float friction)
    {
        var clamped = Math.Clamp(friction, 0f, 1f);
        var tau = GroundMinResponse + (1f - clamped) * GroundSlideScale;
        tau = Math.Clamp(tau, GroundMinResponse, GroundSlideScale);
        return Math.Clamp(1f / tau, 0.1f, 50f);
    }

    private float SampleGroundFriction(Camera camera, ChunkManager chunkManager)
    {
        var position = camera.Position;
        var feetY = position.Y - EyeHeight;
        var groundY = MathUtils.FloorToInt(feetY - 0.02f);
        var minX = MathUtils.FloorToInt(position.X - PlayerRadius);
        var maxX = MathUtils.FloorToInt(position.X + PlayerRadius);
        var minZ = MathUtils.FloorToInt(position.Z - PlayerRadius);
        var maxZ = MathUtils.FloorToInt(position.Z + PlayerRadius);

        var friction = BlockType.DefaultFriction;
        var found = false;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var id = chunkManager.GetBlockGlobal(x, groundY, z);
            if (!BlockType.IsSolidCell(id, chunkManager.GetStateGlobal(x, groundY, z))) continue;
            var candidate = BlockType.FrictionOf(id);
            if (!found || candidate < friction)
                friction = candidate;
            found = true;
        }

        return found ? friction : BlockType.DefaultFriction;
    }

    /// <summary>
    /// The vertical speed on a rope for a climb input (+1 up, -1 down, 0 hanging). Sprint held makes a descent the
    /// slide (<see cref="PlayerConfig.RopeSlideSpeed"/>) and an ascent the faster climb
    /// (<see cref="PlayerConfig.ClimbSprintSpeed"/>), which drains <paramref name="stamina"/> like a sprint
    /// (<see cref="PlayerConfig.ClimbSprintDrainFactor"/>) unless <paramref name="free"/>; with none left (or
    /// exhausted) it is the plain climb. Singleplayer, a client's own prediction and the server's accepted states all
    /// run the same body, so there is one rule.
    /// </summary>
    internal static float ClimbVelocity(float climb, bool sprintHeld, PlayerStamina? stamina, bool free, float deltaTime)
    {
        if (!sprintHeld || climb == 0f)
            return climb * PlayerConfig.ClimbSpeed;
        if (climb < 0f)
            return -PlayerConfig.RopeSlideSpeed;
        if (!free && stamina is { CanSprint: false })
            return PlayerConfig.ClimbSpeed;
        if (!free)
            stamina?.Drain(CombatConfig.SprintDrainPerSecond * PlayerConfig.ClimbSprintDrainFactor * deltaTime);
        return PlayerConfig.ClimbSprintSpeed;
    }

    // A jump is paid from stamina first: a body too tired to cover CombatConfig.JumpCost stays on its feet.
    // A body with no pool (a camera no world has wired) jumps for free, and so does one in spring boots.
    private static bool PayJump(Camera camera, bool free) =>
        camera.Stamina?.TrySpend(CombatConfig.JumpCost, free || camera.GearSpringJump) ?? true;
}
