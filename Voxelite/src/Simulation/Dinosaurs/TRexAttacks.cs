using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>
/// What a <see cref="TRex"/> does to players, billed for the <see cref="WildlifeManager"/> as each blow lands: the bite, the
/// grab and the hold that follows (<see cref="TRexGrip"/>), the tail, the stomp, the roar that staggers, and the stones it
/// shakes loose (<see cref="Rocks"/>, mob missiles). No blow of its body passes a wall. GL-free, authoritative side only,
/// main thread only.
/// </summary>
internal sealed class TRexAttacks(FrostAttacks.Biller hit)
{
    /// <summary>The item the falling stones fly as.</summary>
    public const string RockItem = "cave_boulder";

    /// <summary>The effect its roar staggers with.</summary>
    public const string StaggerEffect = "slowness";

    private readonly MobMissiles _rocks = new();
    private ushort _rockItem;

    /// <summary>The stones in the air; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Rocks => _rocks.Flying;

    /// <summary>Bills what <paramref name="mob"/>'s clips did this frame, and its hold on somebody.</summary>
    public void Take(Animal mob, IReadOnlyList<IMobTarget> targets, ChunkManager chunks, float deltaTime)
    {
        if (mob is not TRex rex) return;
        if (rex.TryTakeBlow(out var blow)) Land(rex, blow, targets, chunks);
        if (rex.Grip is { } grip) Hold(rex, grip, deltaTime);
    }

    /// <summary>Flies the stones one frame and bills each one that landed on somebody in the name of
    /// <paramref name="thrower"/>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, string? thrower)
    {
        if (_rocks.Flying.Count == 0) return;
        _rocks.Update(deltaTime, chunks, targets);
        foreach (var landed in _rocks.Hits)
            hit(landed.Target, landed.Damage, HitKind.Projectile, landed.Position, TRexConfig.RockKnockbackSpeed, 0f, thrower);
    }

    private void Land(TRex rex, TRexBlow blow, IReadOnlyList<IMobTarget> targets, ChunkManager chunks)
    {
        switch (blow)
        {
            case TRexBlow.Throw:
                Throw(rex);
                return;
            case TRexBlow.Ram:
                Jolt(rex, targets);
                Loosen(rex, targets, chunks, TRexConfig.RocksPerRam);
                return;
            case TRexBlow.Crash:
                Loosen(rex, targets, chunks, TRexConfig.RocksPerCrash);
                return;
        }

        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || !rex.Reaches(blow, target.Eye)) continue;
            // The roar goes through walls, nothing else does
            if (blow != TRexBlow.Roar && !IsOpenTo(rex, target, chunks)) continue;
            switch (blow)
            {
                case TRexBlow.Bite:
                    Strike(rex, target, TRexConfig.BiteDamage, HitKind.Heavy, TRexConfig.BiteKnockbackSpeed, TRexConfig.BiteKnockbackLift);
                    break;
                case TRexBlow.Tail:
                    Strike(rex, target, TRexConfig.TailDamage, HitKind.Heavy, TRexConfig.TailKnockbackSpeed, TRexConfig.TailKnockbackLift);
                    break;
                case TRexBlow.Stomp when target.IsGrounded:
                    Strike(rex, target, TRexConfig.StompDamage, HitKind.Area, TRexConfig.StompKnockbackSpeed, TRexConfig.StompKnockbackLift);
                    break;
                case TRexBlow.Roar when hit(target, 0, HitKind.Area, rex.Position, TRexConfig.RoarShoveSpeed, 0f, null):
                    StatusEffects.Apply(target, StaggerEffect, TRexConfig.RoarStaggerShare);
                    break;
                // One body fits between its jaws, and a guard or a dodge keeps it out
                case TRexBlow.Grab when rex.Grip == null
                                        && Strike(rex, target, TRexConfig.GrabDamage, HitKind.Heavy, 0f, 0f):
                    rex.Seize(target);
                    break;
            }
        }
    }

    private bool Strike(TRex rex, IMobTarget target, int damage, HitKind kind, float knockback, float lift) =>
        hit(target, rex.BlowDamage(damage), kind, rex.Position, knockback, lift, rex.LabelName);

    // Nothing solid between the middle of its body and theirs, or between its raised head and theirs (somebody on a ledge)
    private static bool IsOpenTo(TRex rex, IMobTarget target, ChunkManager chunks) =>
        MobTargets.MeleeLineClear(rex.Position, target.Eye, chunks)
        || MobTargets.MeleeLineClear(rex.HeadPoint, target.Eye, chunks);

    // --- The hold ---

    private void Hold(TRex rex, TRexGrip grip, float deltaTime)
    {
        if (grip.IsBeatenOff)
        {
            rex.LetGo(beatenOff: true);
            return;
        }
        if (!grip.Tick(deltaTime, rex.JawPoint, out var pull, out var shaken))
        {
            rex.LetGo(beatenOff: false);
            return;
        }
        var held = grip.Target;
        // A dodge slips the pull, and with it the jaws
        if (pull is { } drag
            && !hit(held, 0, HitKind.Area, held.Eye - drag with { Y = 0f }, new Vector2(drag.X, drag.Z).Length(), drag.Y, null))
        {
            rex.LetGo(beatenOff: false);
            return;
        }
        if (shaken) hit(held, rex.BlowDamage(TRexConfig.ShakeDamage), HitKind.Area, held.Eye, 0f, 0f, rex.LabelName);
    }

    // Tossed ahead and a little aside
    private void Throw(TRex rex)
    {
        if (rex.Grip is not { } grip) return;
        rex.LetGo(beatenOff: false);
        var forward = rex.FacingDirection;
        var way = forward + new Vector3(-forward.Z, 0f, forward.X) * 0.35f;
        hit(grip.Target, rex.BlowDamage(TRexConfig.ThrowDamage), HitKind.Area, grip.Target.Eye - way,
            TRexConfig.ThrowKnockbackSpeed, TRexConfig.ThrowKnockbackLift, rex.LabelName);
    }

    // --- The rock it rams ---

    // Whoever stands on or by the rock it rammed is jolted off it, toward the T-rex
    private void Jolt(TRex rex, IReadOnlyList<IMobTarget> targets)
    {
        var at = rex.SnoutPoint;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || !target.IsGrounded
                || !MobTargets.InShockwave(at, target.Eye, TRexConfig.RamJoltRadiusBlocks, TRexConfig.RamJoltHeightBlocks)) continue;
            var from = target.Eye * 2f - rex.Position;
            hit(target, rex.BlowDamage(TRexConfig.RamJoltDamage), HitKind.Area, from, TRexConfig.RamJoltSpeed,
                TRexConfig.RamJoltLift, rex.LabelName);
        }
    }

    // Stones come off the ceiling over everybody near, the first right over their head; under an open sky there are none
    private void Loosen(TRex rex, IReadOnlyList<IMobTarget> targets, ChunkManager chunks, int count)
    {
        if (_rockItem == 0) _rockItem = ContentRegistry.RequireItem(RockItem).Id;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune || Vector3.Distance(target.Eye, rex.Position) > TRexConfig.RockRangeBlocks) continue;
            for (var i = 0; i < count; i++)
            {
                var spread = i == 0 ? 0f : TRexConfig.RockSpreadBlocks;
                var over = target.Eye + new Vector3(Spread(spread), 0f, Spread(spread));
                if (CeilingOver(chunks, over) is not { } from) continue;
                _rocks.Launch(_rockItem, from, new Vector3(0f, -TRexConfig.RockStartSpeed * (1f + i * 0.5f), 0f),
                    rex.BlowDamage(TRexConfig.RockDamage), touchHalfExtent: TRexConfig.RockTouchHalfExtent);
            }
        }
    }

    private static float Spread(float by) => (Random.Shared.NextSingle() * 2f - 1f) * by;

    // Just under the first solid block over a point, or null
    private static Vector3? CeilingOver(ChunkManager chunks, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        for (var up = 1; up <= TRexConfig.RockCeilingBlocks; up++)
        {
            if (!chunks.TryGetCell(x, y + up, z, out var id, out var state)) return null;
            if (BlockType.IsSolidCell(id, state)) return at with { Y = y + up - 0.6f };
        }
        return null;
    }
}
