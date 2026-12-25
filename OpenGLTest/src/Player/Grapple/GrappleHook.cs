using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// The local player's grappling hook, GL-free: the [R] key read as a tap or a hold, the hook's flight, its bite and its
/// rope. A tap throws the hook from the hand along the look; it flies out at <see cref="GrappleConfig.FlightSpeed"/> up to
/// its reach and bites the first cell <see cref="GrappleRules.Bites"/>, or winds back; a hook that strikes
/// (<see cref="GrappleProfile.Strike"/>) also winds back from the first mob it meets, which it never holds. A tap while it flies, or while it
/// holds, lets go. Held past <see cref="GrappleConfig.TapSeconds"/> while it holds, the key reels the rope in, speeding up
/// toward the hook's reel speed and stopping <see cref="GrappleConfig.MinRopeBlocks"/> short of it; crouched, it lets
/// rope out up to the reach instead; a hold never lets go. The hook pulls loose when its block is gone or when terrain
/// cuts the rope's straight line for <see cref="GrappleConfig.BlockedReleaseSeconds"/>. The body's swing on the rope is
/// <see cref="GrappleSwing"/>'s, run by <see cref="PlayerPhysics"/>. Owned by <see cref="Camera"/>; main thread only.
/// </summary>
public sealed class GrappleHook
{
    private bool _wasDown;
    private float _pressSeconds;
    private bool _pressStartedAttached;
    private float _travelled;
    private float _blockedSeconds;
    private float _cooldown;

    /// <summary>Where the hook is.</summary>
    public GrappleState State { get; private set; }

    /// <summary>The hook's point: flying or winding back, where it is; holding, the anchor it bit (just inside the cell).</summary>
    public Vector3 Tip { get; private set; }

    /// <summary>The unit line the hook was thrown along (the anchor's bite faces back against it).</summary>
    public Vector3 Direction { get; private set; } = Vector3.UnitX;

    /// <summary>The rope's length while the hook holds: the hand may be no farther from the anchor.</summary>
    public float RopeLength { get; private set; }

    /// <summary>How fast the reel winds the rope in right now (0 when it does not).</summary>
    public float ReelSpeed { get; private set; }

    /// <summary>Whether the hook holds: the rope limits the body.</summary>
    public bool IsAttached => State == GrappleState.Attached;

    /// <summary>Whether the reel is winding: while it does, the rope holds the body to the reel's speed both ways, so it
    /// is pulled in at that speed and slows to a stop with the reel short of the hook.</summary>
    public bool IsReeling { get; private set; }

    /// <summary>The speed the rope pulls the body in at: the reel's, easing to nothing as the rope nears its shortest.</summary>
    public float PullSpeed => IsAttached ? ReelSpeed : 0f;

    /// <summary>Moves on every throw, so the thrower's sounds and the wire can tell one.</summary>
    public int ThrowCount { get; private set; }

    /// <summary>Moves on every bite.</summary>
    public int BiteCount { get; private set; }

    /// <summary>Moves every time a striking hook meets a mob (<see cref="Struck"/>), so its blow is dealt once
    /// (<see cref="HookStrikes"/>).</summary>
    public int StrikeCount { get; private set; }

    /// <summary>The mob the hook struck last.</summary>
    public Mob? Struck { get; private set; }

    /// <summary>The hook thrown last, whatever is worn since: its reach, its reel, its look and its blow.</summary>
    public GrappleProfile? Thrown { get; private set; }

    private float Reach => Thrown?.Reach ?? 0f;

    /// <summary>
    /// One frame of the hook. <paramref name="keyDown"/> is the hook key, <paramref name="crouch"/> the crouch key,
    /// <paramref name="eye"/> and <paramref name="look"/> the body's eye and unit look, <paramref name="hook"/> the worn
    /// hook (null for none, which lets go of a held or flying hook and throws nothing), <paramref name="mobs"/> the living
    /// mobs a striking hook may meet.
    /// </summary>
    public void Update(float deltaTime, bool keyDown, bool crouch, Vector3 eye, Vector3 look, GrappleProfile? hook,
        ChunkManager chunks, IReadOnlyList<Mob>? mobs = null)
    {
        _cooldown = MathF.Max(0f, _cooldown - deltaTime);
        if (hook == null && State is GrappleState.Flying or GrappleState.Attached) LetGo();
        var hand = GrappleRules.Hand(eye);
        var pressed = keyDown && !_wasDown;
        var released = !keyDown && _wasDown;
        _wasDown = keyDown;
        if (pressed)
        {
            _pressSeconds = 0f;
            _pressStartedAttached = IsAttached;
            if (State == GrappleState.Idle && hook != null && _cooldown <= 0f) Throw(hand, look, hook);
            else if (State == GrappleState.Flying) LetGo();
        }
        if (keyDown) _pressSeconds += deltaTime;
        if (released && _pressStartedAttached && IsAttached && _pressSeconds < GrappleConfig.TapSeconds) LetGo();
        var held = keyDown && _pressSeconds >= GrappleConfig.TapSeconds;

        switch (State)
        {
            case GrappleState.Flying:
                Fly(deltaTime, hand, chunks, mobs);
                break;
            case GrappleState.Returning:
                WindBack(deltaTime, hand);
                break;
            case GrappleState.Attached:
                Hold(deltaTime, hand, held, crouch, chunks);
                break;
        }
    }

    /// <summary>Lets go: a held or flying hook winds back to the hand from where it is.</summary>
    public void LetGo()
    {
        if (State is GrappleState.Idle or GrappleState.Returning) return;
        State = GrappleState.Returning;
        ReelSpeed = 0f;
        IsReeling = false;
    }

    /// <summary>Puts the hook straight back on the belt (a teleport, a death, a mount): nothing winds back across the world.</summary>
    public void Drop()
    {
        State = GrappleState.Idle;
        ReelSpeed = 0f;
        IsReeling = false;
        _blockedSeconds = 0f;
    }

    private void Throw(Vector3 hand, Vector3 look, GrappleProfile hook)
    {
        if (look.LengthSquared() < 1e-6f) return;
        State = GrappleState.Flying;
        Direction = Vector3.Normalize(look);
        Tip = hand;
        _travelled = 0f;
        Thrown = hook;
        _cooldown = GrappleConfig.CooldownSeconds;
        ThrowCount++;
    }

    private void Fly(float deltaTime, Vector3 hand, ChunkManager chunks, IReadOnlyList<Mob>? mobs)
    {
        var step = MathF.Min(GrappleConfig.FlightSpeed * deltaTime, Reach - _travelled);
        var met = GrappleRules.FirstBite(Tip, Direction, step, chunks);
        if (Thrown?.Strike != null)
        {
            var clear = met is { } wall ? Vector3.Distance(Tip, wall) : step;
            if (GrappleRules.FirstMob(Tip, Direction, clear, GrappleConfig.TipHalfExtent, mobs) is var (mob, point))
            {
                Tip = point;
                Struck = mob;
                StrikeCount++;
                _cooldown = GrappleConfig.StrikeRestSeconds;
                LetGo();
                return;
            }
        }
        if (met is { } bite)
        {
            State = GrappleState.Attached;
            Tip = bite;
            RopeLength = MathF.Min(Reach, MathF.Max(GrappleConfig.MinRopeBlocks, Vector3.Distance(hand, bite)));
            ReelSpeed = 0f;
            IsReeling = false;
            _blockedSeconds = 0f;
            BiteCount++;
            return;
        }
        Tip += Direction * step;
        _travelled += step;
        if (_travelled >= Reach - 1e-4f) State = GrappleState.Returning;
    }

    private void WindBack(float deltaTime, Vector3 hand)
    {
        var toHand = hand - Tip;
        var distance = toHand.Length();
        var step = GrappleConfig.ReturnSpeed * deltaTime;
        if (distance <= step || distance < 0.3f)
        {
            Drop();
            return;
        }
        Tip += toHand / distance * step;
    }

    private void Hold(float deltaTime, Vector3 hand, bool held, bool crouch, ChunkManager chunks)
    {
        if (!GrappleRules.BitesAt(Tip, chunks))
        {
            LetGo();
            return;
        }
        _blockedSeconds = GrappleRules.LineCut(hand, Tip, chunks) ? _blockedSeconds + deltaTime : 0f;
        if (_blockedSeconds >= GrappleConfig.BlockedReleaseSeconds)
        {
            LetGo();
            return;
        }

        if (held && !crouch)
        {
            // A slack rope is taken up first, so the reel pulls at once
            RopeLength = MathF.Max(GrappleConfig.MinRopeBlocks, MathF.Min(RopeLength, Vector3.Distance(hand, Tip)));
            // It speeds up toward its top speed, and brakes as hard as it sped up to arrive at the stop at rest
            var braking = MathF.Sqrt(2f * GrappleConfig.ReelAcceleration * (RopeLength - GrappleConfig.MinRopeBlocks));
            ReelSpeed = MathF.Min(MathF.Min(Thrown?.ReelSpeed ?? 0f, ReelSpeed + GrappleConfig.ReelAcceleration * deltaTime), braking);
            RopeLength = MathF.Max(GrappleConfig.MinRopeBlocks, RopeLength - ReelSpeed * deltaTime);
            IsReeling = true;
            return;
        }
        ReelSpeed = 0f;
        IsReeling = false;
        if (held) RopeLength = MathF.Min(Reach, RopeLength + GrappleConfig.ExtendSpeed * deltaTime);
    }
}
