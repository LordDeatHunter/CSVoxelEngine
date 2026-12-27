using System;
using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>A player of a simulated fight in a <see cref="PharaohHall"/>: they walk no faster than a player does, strike as
/// often as a sword or a bow lets them, are thrown about by what lands on them, and may read the marks on the floor.</summary>
internal sealed class FightBot(PharaohHall hall, StubTarget body, bool dodges)
{
    private const float Reach = 3.2f;
    private const float SwordSeconds = 0.9f;
    private const float WalkSpeed = 7f;

    private int _hits;
    private float _cooldown;

    public StubTarget Body => body;

    /// <summary>The damage its own blows did.</summary>
    public int Dealt { get; private set; }

    /// <summary>What armor takes off every hit.</summary>
    public int Armor { get; init; } = 22;

    /// <summary>What got through it.</summary>
    public int Suffered { get; private set; }

    /// <summary>One tick with a sword: up to the pharaoh and at it, out of the marks when it reads them.</summary>
    public void Fight(int damage)
    {
        Bear();
        var here = body.Eye;
        var pharaoh = hall.Pharaoh;
        var away = Flat(pharaoh.Position - here);
        var goal = dodges ? Refuge(here) : null;
        // One who minds the marks backs off while he swings, and comes in again for the opening
        if (goal == null && dodges && Swings()) goal = away.Length() < 5.5f ? Clear(here - away) : here;
        else if (goal == null && away.Length() > Reach - 0.8f) goal = here + away;
        Step(goal);
        _cooldown -= PharaohHall.Step;
        if (_cooldown > 0f || Flat(pharaoh.Position - body.Eye).Length() > Reach) return;
        _cooldown = SwordSeconds;
        Dealt += hall.Shoot(damage, body.Eye);
    }

    /// <summary>One tick with a bow: round the hall at a run, as far from the pharaoh as it goes.</summary>
    public void Kite(int damage, float drawSeconds)
    {
        Bear();
        var (along, across) = hall.Arena.Locate(body.Eye);
        var (from, _) = hall.Arena.Locate(hall.Pharaoh.Position);
        var end = from > hall.Arena.Length * 0.5f ? 2f : hall.Arena.Length - 2f;
        _turn = MathF.Abs(across) > 8f ? -MathF.Sign(across) : _turn;
        Step(hall.EyeAt(MathF.Abs(along - end) < 1f ? along : end, across + _turn * 3f));
        _cooldown -= PharaohHall.Step;
        if (_cooldown > 0f) return;
        _cooldown = drawSeconds;
        Dealt += hall.Shoot(damage, body.Eye);
    }

    // Whether the pharaoh's blade is going, or about to
    private bool Swings()
    {
        foreach (var mark in hall.Pharaoh.Marks)
            if (mark.Kind is PharaohMarkKind.Cut or PharaohMarkKind.Cleave or PharaohMarkKind.Spin or PharaohMarkKind.Landing) return true;
        return false;
    }

    private Vector3? Clear(Vector3 at) => IsStruck(hall, at, 1f) ? null : at;

    private float _turn = 1f;

    // What landed since the last tick throws it back, or to his feet
    private void Bear()
    {
        if (body.HitsTaken == _hits) return;
        _hits = body.HitsTaken;
        Suffered += Math.Max(1, body.DamageTaken - _taken - Armor);
        _taken = body.DamageTaken;
        Place(body.Eye + body.LastKnockback / PlayerPhysics.KnockbackSpeedFor(1f));
    }

    private int _taken;

    /// <summary>Whether a mark strikes, or is about to strike, somebody at a point.</summary>
    public static bool IsStruck(PharaohHall hall, Vector3 at, float soon)
    {
        foreach (var mark in hall.Pharaoh.Marks)
        {
            if (mark.Kind == PharaohMarkKind.Swarm ? !mark.IsRunning : !mark.IsRunning && mark.Left - mark.Run > soon) continue;
            if (mark is { Kind: PharaohMarkKind.Obelisk, IsRunning: true }) continue;
            if (PharaohGround.Covers(hall.Pharaoh.Marks, mark, at, mark.Kind is PharaohMarkKind.Storm or PharaohMarkKind.Judgment ? 0f : 0.5f)) return true;
        }
        return false;
    }

    // The nearest ground no mark is about to strike; null when it stands on such
    private Vector3? Refuge(Vector3 here)
    {
        const float soon = 1.5f;
        if (!IsStruck(hall, here, soon)) return null;
        for (var radius = 0.6f; radius < 20f; radius += 0.6f)
        for (var turn = 0; turn < 16; turn++)
        {
            var at = here + PharaohMark.DirectionOf(turn * MathF.Tau / 16f) * radius;
            if (hall.Arena.Contains(at) && !IsStruck(hall, at, soon)) return at;
        }
        return null;
    }

    private void Step(Vector3? goal)
    {
        var way = goal is { } to ? Flat(to - body.Eye) : Vector3.Zero;
        var step = MathF.Min(way.Length(), WalkSpeed * PharaohHall.Step);
        body.Velocity = step > 1e-3f ? Vector3.Normalize(way) * (step / PharaohHall.Step) : Vector3.Zero;
        Place(body.Eye + body.Velocity * PharaohHall.Step);
    }

    private void Place(Vector3 eye) => body.Eye = hall.Arena.Clamp(eye, 0.4f) with { Y = body.Eye.Y };

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };
}
