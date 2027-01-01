using System;
using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Glide;

/// <summary>
/// The local player's glider, held open overhead or folded away, and how it flies: <see cref="PlayerPhysics"/> opens and
/// folds it (Space in the air; landing, water, damage and anything else that holds the body fold it) and moves the body by
/// what <see cref="Step"/> returns. It turns after the look, trades height for speed as the look goes down and never climbs:
/// a rise it is opened in ends there. One that is a parachute (<see cref="GlideProfile.Parachute"/>) sinks straight down
/// instead, drifting only where the movement keys steer it. GL-free. The server checks the same glide by
/// <see cref="Networking.ServerSide.GlideClaim"/>.
/// </summary>
public sealed class GlideWing
{
    // Seconds until it may open again
    private float _rest;
    // A parachute's way over the ground, blocks a second along x and z
    private Vector2 _drift;

    /// <summary>Whether it is open and carries the body.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The glider opened last, kept while it folds away; null before the first.</summary>
    public GlideProfile? Profile { get; private set; }

    /// <summary>Moves on every opening.</summary>
    public int OpenCount { get; private set; }

    /// <summary>Moves on every fold of an open one.</summary>
    public int FoldCount { get; private set; }

    /// <summary>The speed over the ground, blocks a second.</summary>
    public float Speed { get; private set; }

    /// <summary>The speed downward, blocks a second, never negative.</summary>
    public float Sink { get; private set; }

    /// <summary>The yaw it flies toward, in degrees (the camera's convention); a parachute has none and faces as its
    /// body does.</summary>
    public float Heading { get; private set; }

    /// <summary>How far it banks into its turn, -1 (left) to 1 (right).</summary>
    public float Bank { get; private set; }

    /// <summary>How fast it flies, 0 (its slowest float) to 1 (its steepest dive).</summary>
    public float SpeedShare => IsOpen && Profile is { } wing ? GlideRules.SpeedShare(wing, Speed) : 0f;

    /// <summary>Whether it flies faster than its level glide.</summary>
    public bool IsDiving => IsOpen && Profile is { Parachute: false } wing && Speed > wing.Speed * 1.1f;

    /// <summary>One frame of the rest after a fold; run whether it is open or not.</summary>
    public void Tick(float deltaTime) => _rest = MathF.Max(0f, _rest - deltaTime);

    /// <summary>Opens <paramref name="wing"/> over a body moving at <paramref name="velocity"/>, which keeps the part of
    /// its speed along the <paramref name="look"/> (under a parachute all of it) and its fall, but no rise. False while it
    /// rests or is open.</summary>
    public bool TryOpen(GlideProfile wing, Vector3 velocity, Vector3 look)
    {
        if (IsOpen || _rest > 0f) return false;
        IsOpen = true;
        Profile = wing;
        OpenCount++;
        Heading = GlideRules.Angles(look).Yaw;
        Bank = 0f;
        var forward = Vector3Utils.FromYawPitch(Heading, 0f);
        _drift = new Vector2(velocity.X, velocity.Z);
        Speed = wing.Parachute ? _drift.Length() : MathF.Max(0f, velocity.X * forward.X + velocity.Z * forward.Z);
        Sink = MathF.Max(0f, -velocity.Y);
        return true;
    }

    /// <summary>Folds it away; the body goes on by its own physics.</summary>
    public void Fold()
    {
        if (!IsOpen) return;
        IsOpen = false;
        Bank = 0f;
        FoldCount++;
        _rest = GlideConfig.ReopenSeconds;
    }

    /// <summary>One frame of the open glide steered by the unit <paramref name="look"/>, or for a parachute by the
    /// movement keys (<paramref name="steer"/>, along x and z, at most 1 long) under a body facing
    /// <paramref name="bodyYaw"/>, no faster over the ground than <paramref name="topSpeed"/> (a slowed body's pace).
    /// Returns the body's velocity, which never points up.</summary>
    public Vector3 Step(float deltaTime, Vector3 look, Vector2 steer, float bodyYaw, float topSpeed = float.PositiveInfinity)
    {
        if (!IsOpen || Profile is not { } wing) return Vector3.Zero;
        if (wing.Parachute) return StepParachute(wing, deltaTime, steer, bodyYaw, topSpeed);
        var (yaw, pitch) = GlideRules.Angles(look);
        Heading = GlideRules.Turn(Heading, yaw, deltaTime);
        Bank = GlideRules.BankOf(Heading, yaw);
        var (speed, sink) = GlideRules.Settled(wing, pitch);
        Speed = MathF.Min(topSpeed, MathUtils.Damp(Speed, speed,
            speed > Speed ? GlideConfig.SpeedGainRate : GlideConfig.SpeedLossRate, deltaTime));
        EaseSink(sink, deltaTime);
        return Vector3Utils.FromYawPitch(Heading, 0f) * Speed - new Vector3(0f, Sink, 0f);
    }

    private Vector3 StepParachute(GlideProfile wing, float deltaTime, Vector2 steer, float bodyYaw, float topSpeed)
    {
        _drift = Vector2.Lerp(steer * MathF.Min(wing.Speed, topSpeed), _drift,
            MathF.Exp(-GlideConfig.ParachuteSteerRate * deltaTime));
        if (_drift.Length() > topSpeed) _drift *= topSpeed / _drift.Length();
        Speed = _drift.Length();
        Heading = bodyYaw;
        Bank = GlideRules.LeanOf(wing, _drift, bodyYaw);
        EaseSink(wing.Sink, deltaTime);
        return new Vector3(_drift.X, -Sink, _drift.Y);
    }

    private void EaseSink(float sink, float deltaTime) =>
        Sink = MathUtils.Damp(Sink, sink, sink > Sink ? GlideConfig.SinkGainRate : GlideConfig.SinkBrakeRate, deltaTime);

    /// <summary>A wall took part of the speed: the glide goes on at what is <paramref name="left"/> of it, along x and
    /// z.</summary>
    public void SlowTo(Vector2 left)
    {
        _drift = left;
        Speed = MathF.Min(Speed, left.Length());
    }
}
