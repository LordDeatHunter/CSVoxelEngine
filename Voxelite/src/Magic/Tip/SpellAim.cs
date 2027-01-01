using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Tip;

/// <summary>
/// How a spell leaves a caster, GL-free and shared by the authoritative delivery, a client's preview and every drawn
/// channel: the aim stays with the crosshair, the spell leaves from the staff's tip.
/// <list type="number">
/// <item>The <see cref="Target"/> is what the crosshair points at: the first cell or mob a bolt flown from the eye
/// along the look would stop on, or the point at the spell's range.</item>
/// <item>The spell leaves the tip toward that point, unless the tip is not in the open (a bolt flown from the eye to
/// the tip lands on a cell: the staff pokes into a wall) or the way from the tip to the target is shut (a bolt flown
/// from the tip lands on a cell short of it: a corner the crosshair clears). Then it leaves along the look from just
/// ahead of the eye, as a spell without a staff tip does, so it never passes a wall the eye is behind and never stops
/// on a corner the crosshair is clear of.</item>
/// </list>
/// </summary>
/// <param name="Origin">Where the spell starts.</param>
/// <param name="Direction">The unit direction it flies along.</param>
/// <param name="Target">What the crosshair points at.</param>
/// <param name="FromTip">Whether it leaves the staff's tip rather than the eye.</param>
internal readonly record struct SpellAim(Vector3 Origin, Vector3 Direction, Vector3 Target, bool FromTip)
{
    /// <summary>
    /// The aim of a spell of <paramref name="range"/> blocks cast from <paramref name="eye"/> along
    /// <paramref name="forward"/> with the staff's tip at <paramref name="tip"/> (null: no tip, it leaves the eye).
    /// </summary>
    public static SpellAim Resolve(Vector3 eye, Vector3 forward, Vector3? tip, float range, ChunkManager chunks,
        IReadOnlyList<Mob>? mobs)
    {
        var look = forward.LengthSquared() < 1e-8f ? -Vector3.UnitZ : Vector3.Normalize(forward);
        var sight = new SpellProjectile(eye, look, SpellConfig.ProjectileSpeed, range);
        sight.Resolve(chunks, mobs);
        var target = sight.Position;
        var fromEye = new SpellAim(eye + look * SpellConfig.ProjectileLaunchOffsetBlocks, look, target, false);
        if (tip is not { } from || Shut(eye, from, 0f, chunks)
            || Shut(from, target, SpellConfig.AimLandingSlackBlocks, chunks))
            return fromEye;

        // A target at the tip itself gives no direction: the spell then leaves the tip along the look
        var reach = target - from;
        var direction = reach.Length() < SpellConfig.AimLandingSlackBlocks ? look : Vector3.Normalize(reach);
        return new SpellAim(from, direction, target, true);
    }

    // Whether a bolt flown from one point toward the other lands on a cell before it comes within slack of it
    private static bool Shut(Vector3 from, Vector3 to, float slack, ChunkManager chunks)
    {
        var way = to - from;
        var length = way.Length() - slack - SpellConfig.ProjectileMaxStepBlocks;
        if (length <= 0f) return false;
        return new SpellProjectile(from, way, SpellConfig.ProjectileSpeed, length).Resolve(chunks, null)
            == SpellFlight.HitCell;
    }
}
