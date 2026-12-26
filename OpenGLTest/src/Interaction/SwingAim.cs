using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Interaction;

/// <summary>
/// What the crosshair ray of one left click rests on, and so which mobs the click may go to (GL-free, read by
/// <see cref="Combat.GatherTargets"/> alone). A block standing before a mob on that ray takes the click, however much of
/// the mob shows past its edges. The forgiving reach of a swing stands when the ray rests on a mob, meets no block in
/// reach, or meets one behind the mob; and for a mob whose feet the ray only just misses (the floor within
/// <see cref="CombatConfig.AimFloorMargin"/> of its body), so a small one close by is no harder to hit.
/// </summary>
internal readonly struct SwingAim
{
    private readonly Vector3 _origin;
    private readonly Vector3 _direction;
    // How far the ray runs clear: to the block it meets, else its whole range
    private readonly float _clear;
    private readonly bool _meetsBlock;
    // The height of the top face the ray came down on; null when it met a side, an underside or nothing
    private readonly float? _floorY;
    private readonly bool _onMob;

    /// <summary>Casts the crosshair ray from <paramref name="origin"/> along the unit <paramref name="direction"/> at the
    /// blocks within <see cref="World.InteractionReach"/> and at <paramref name="mobs"/>. A block that does not block
    /// sight (grass, a flower) and a fluid are looked through, as a swing goes through them.</summary>
    public SwingAim(IReadOnlyList<Mob> mobs, Vector3 origin, Vector3 direction, ChunkManager chunks)
    {
        _origin = origin;
        _direction = direction;
        _meetsBlock = BlockRaycaster.Raycast(origin, direction, World.InteractionReach, 0f, stopAtRange: false, chunks,
            out _, out var normal, out _, out var blockT, includeFluids: false, sightOnly: true);
        _clear = _meetsBlock ? blockT : World.InteractionReach;
        _floorY = _meetsBlock && normal.Y > 0.5f ? origin.Y + direction.Y * blockT : null;
        _onMob = false;
        foreach (var mob in mobs)
        {
            // The label's own margin, so a click goes to the mob the look-at label names
            if (mob.AimPointFrom(origin) is null || !Meets(mob, HudConfig.LookLabelMobMargin)) continue;
            _onMob = true;
            break;
        }
    }

    /// <summary>Whether the crosshair leaves the click to <paramref name="mob"/>, struck at <paramref name="aimPoint"/>
    /// (<see cref="Mob.AimPointFrom"/>), rather than to a block before it.</summary>
    public bool Grants(Mob mob, Vector3 aimPoint)
    {
        if (_onMob || !_meetsBlock) return true;
        if (Vector3.Dot(aimPoint - _origin, _direction) <= _clear) return true;
        // Only the floor it stands on is forgiven: a block that rises above its feet is cover
        return _floorY is { } floorY && floorY <= mob.Position.Y - mob.BodyHalfHeight + CombatConfig.AimFloorStep
               && Meets(mob, CombatConfig.AimFloorMargin);
    }

    /// <summary>Whether the ray meets the body of <paramref name="mob"/> itself with nothing in the way.</summary>
    public bool RestsOn(Mob mob) => Meets(mob, 0f);

    private bool Meets(Mob mob, float margin) => mob.RayMeetsBody(_origin, _direction, _clear, margin, out _);
}
