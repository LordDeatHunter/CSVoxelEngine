using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Ledge;

/// <summary>
/// One player's hold on a ledge, GL-free: the caught <see cref="Grip"/> and how far along its climb path the body is
/// (<see cref="Progress"/>, 0 hanging, 1 standing on top). <see cref="Step"/> moves it each frame: Space alone hangs,
/// paying <see cref="LedgeConfig.HangDrainPerSecond"/>; Space and forward pull up along the path at
/// <see cref="LedgeConfig.ClimbSpeed"/>, paying <see cref="LedgeConfig.ClimbDrainPerSecond"/>; forward let go slides the
/// body back toward the hang at <see cref="LedgeConfig.SlideBackSpeed"/>, for free. Space let go, a pool run dry or
/// exhausted, or the ledge gone lets go. The local <see cref="Camera"/> owns one, which <see cref="PlayerPhysics"/> moves
/// the body by; the progress is what a client reports to its server and the others pose its body with
/// (<see cref="ToWire"/>).
/// </summary>
public sealed class LedgeClimb
{
    // Where the body caught the ledge, relative to the path: eased away to nothing, so the catch settles onto the hang
    private Vector3 _settle;

    /// <summary>Whether the body hangs from (or is climbing) a ledge.</summary>
    public bool IsActive { get; private set; }

    /// <summary>The ledge held, or the last one.</summary>
    public LedgeGrip Grip { get; private set; }

    /// <summary>How far along the climb path the body is, 0 (hanging) to 1 (standing on top).</summary>
    public float Progress { get; private set; }

    /// <summary>Whether the body has the room to climb the held ledge (<see cref="LedgeRules.CanClimb"/>): judged at the
    /// grab, and again while forward is held on a ledge judged unclimbable, so room made meanwhile is seen.</summary>
    public bool CanClimb { get; private set; }

    /// <summary>Whether forward was held and the body pulled up on the last step.</summary>
    public bool IsPullingUp { get; private set; }

    /// <summary>How many ledges have been caught, ever: a reader compares it with the count it saw last to play each once.</summary>
    public int GrabCount { get; private set; }

    /// <summary>The eye where the hold puts the body now: along the path, plus what is left of the catch's settle.</summary>
    public Vector3 Eye => Grip.EyeAt(Progress) + _settle;

    /// <summary>Whether a grip may start with <paramref name="stamina"/>: free, or a pool with something in it and not exhausted.</summary>
    public static bool CanGrip(PlayerStamina? stamina, bool free) =>
        free || stamina == null || (!stamina.IsExhausted && stamina.Current > 0f);

    /// <summary>
    /// Catches <paramref name="grip"/> with the body's eye at <paramref name="eye"/>: hanging, at the start of the path,
    /// with the room to climb judged here.
    /// </summary>
    public void Grab(in LedgeGrip grip, Vector3 eye, ChunkManager chunks)
    {
        Grip = grip;
        Progress = 0f;
        _settle = eye - grip.HangEye;
        CanClimb = LedgeRules.CanClimb(grip, chunks);
        IsPullingUp = false;
        IsActive = true;
        GrabCount++;
    }

    /// <summary>Lets go of the ledge (the body falls from where it is).</summary>
    public void Release()
    {
        IsActive = false;
        IsPullingUp = false;
        _settle = Vector3.Zero;
    }

    /// <summary>
    /// One frame as the player's physics runs it: lets go unless <paramref name="allowed"/> (the gear worn, and no
    /// flight, water, dodge or rope that wins over a ledge); an airborne body that holds Space without a hold catches the
    /// ledge in front of it along <paramref name="heading"/> if it can (<see cref="CanGrip"/>,
    /// <see cref="LedgeRules.TryGrab"/>); a hold then takes its <see cref="Step"/>. A body something else moved off the hold
    /// since the last frame (<paramref name="eye"/> is not <see cref="Eye"/>: a falling block's or a door's shove) lets go
    /// from there. <see cref="LedgeStep.Released"/> means no hold this frame, and the body moves as usual.
    /// </summary>
    public LedgeStep Update(float deltaTime, Vector3 eye, Vector3 heading, float verticalVelocity, bool grounded,
        bool allowed, bool spaceHeld, bool forwardHeld, ChunkManager chunks, PlayerStamina? stamina, bool free)
    {
        if (!allowed || (IsActive && Vector3.DistanceSquared(eye, Eye) > 1e-6f))
        {
            Release();
            return LedgeStep.Released;
        }
        if (!IsActive)
        {
            if (!spaceHeld || grounded || !CanGrip(stamina, free)
                || !LedgeRules.TryGrab(eye, heading, verticalVelocity, chunks, out var grip))
                return LedgeStep.Released;
            Grab(grip, eye, chunks);
        }
        return Step(deltaTime, spaceHeld, forwardHeld, chunks, stamina, free);
    }

    /// <summary>
    /// One frame of the hold. Returns <see cref="LedgeStep.Released"/> when Space is up, the pool is empty or exhausted
    /// (unless <paramref name="free"/>) or the ledge no longer holds, <see cref="LedgeStep.Finished"/> once the body
    /// stands on top, else <see cref="LedgeStep.Holding"/>. Pulling up stops short of anything the body would run into,
    /// and ends there once the body is over the edge and stands on the top (<see cref="LedgeRules.StandsAt"/>).
    /// </summary>
    public LedgeStep Step(float deltaTime, bool spaceHeld, bool forwardHeld, ChunkManager chunks, PlayerStamina? stamina,
        bool free)
    {
        if (!IsActive) return LedgeStep.Released;
        deltaTime = Math.Max(0f, deltaTime);
        if (!spaceHeld || !CanGrip(stamina, free) || !LedgeRules.StillHolds(Grip, chunks))
        {
            Release();
            return LedgeStep.Released;
        }

        _settle *= MathF.Exp(-LedgeConfig.SettleRate * deltaTime);
        if (_settle.LengthSquared() < 1e-6f || BodyCollision.BodyCollides(Eye, chunks)) _settle = Vector3.Zero;

        const float length = LedgeGrip.PathLength;
        if (forwardHeld && !CanClimb) CanClimb = LedgeRules.CanClimb(Grip, chunks);
        IsPullingUp = forwardHeld && CanClimb;
        float target;
        float drain;
        if (IsPullingUp)
        {
            target = MathF.Min(1f, Progress + LedgeConfig.ClimbSpeed / length * deltaTime);
            drain = LedgeConfig.ClimbDrainPerSecond;
        }
        else if (Progress > 0f)
        {
            // The slide back to the hang is free; the hang itself is not
            target = MathF.Max(0f, Progress - LedgeConfig.SlideBackSpeed / length * deltaTime);
            drain = 0f;
        }
        else
        {
            target = 0f;
            drain = LedgeConfig.HangDrainPerSecond;
        }
        if (!free) stamina?.Drain(drain * deltaTime);

        // Never into a block in the way: the body holds where it is, or stands there once it is on the top (a stair's
        // riser stops the move over the edge short)
        if (!BodyCollision.BodyCollides(Grip.EyeAt(target) + _settle, chunks))
            Progress = target;
        else if (IsPullingUp && LedgeRules.StandsAt(Grip, Progress, chunks))
        {
            Release();
            return LedgeStep.Finished;
        }
        if (Progress < 1f) return LedgeStep.Holding;
        Release();
        return LedgeStep.Finished;
    }

    // The wire byte: 0 for no hold, else 1 + the wall's axis (0..3, a quarter turn each) times the progress steps + 1,
    // plus the progress in ProgressSteps steps
    private const int ProgressSteps = 62;

    /// <summary>The byte a client reports its hold in: 0 for none, else the held wall's axis (from
    /// <paramref name="wallYaw"/>, <see cref="LedgeGrip.WallYaw"/>) and the climb's progress.</summary>
    public static byte ToWire(bool active, float progress, float wallYaw)
    {
        if (!active) return 0;
        var axis = ((int)MathF.Round(wallYaw / 90f) % 4 + 4) % 4;
        return (byte)(1 + axis * (ProgressSteps + 1) + (int)MathF.Round(MathUtils.Clamp01(progress) * ProgressSteps));
    }

    /// <summary>The progress and the wall yaw (0, 90, 180 or 270) a reported byte (<see cref="ToWire"/>) holds, or null
    /// for none.</summary>
    public static (float Progress, float WallYaw)? FromWire(byte value)
    {
        if (value == 0) return null;
        var packed = value - 1;
        var axis = Math.Min(3, packed / (ProgressSteps + 1));
        var step = Math.Min(ProgressSteps, packed - axis * (ProgressSteps + 1));
        return (step / (float)ProgressSteps, axis * 90f);
    }
}
