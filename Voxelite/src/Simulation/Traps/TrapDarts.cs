using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation.Traps;

/// <summary>The darts the wall traps of one kind of structure shot, in flight: each strikes the first player
/// (<see cref="MobMissiles"/>) or mob it touches. Authoritative side, main thread only.</summary>
internal sealed class TrapDarts
{
    private static readonly ushort DartItemId = ContentRegistry.RequireItem("flint_arrow").Id;

    private readonly MobMissiles _missiles = new();

    /// <summary>The darts in flight; drawn and mirrored like the player's own throws.</summary>
    internal IReadOnlyList<ThrownProjectile> Flying => _missiles.Flying;

    /// <summary>Shoots a dart out of the face of the wall trap at the cell, level along (<paramref name="dx"/>,
    /// <paramref name="dz"/>).</summary>
    internal void Fire(int x, int y, int z, int dx, int dz, Action<string, Vector3>? playSound)
    {
        var dir = new Vector3(dx, 0f, dz);
        var origin = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + dir * 0.7f;
        _missiles.Launch(DartItemId, origin, dir * TrapConfig.DartSpeed, TrapConfig.DartDamage, gravityScale: 0f);
        playSound?.Invoke(SfxLibrary.TrapDartGroup, origin);
    }

    /// <summary>Flies the darts one frame; returns the damage they dealt to players.</summary>
    internal int Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        var dealt = 0;
        _missiles.Update(deltaTime, chunks, targets);
        foreach (var hit in _missiles.Hits)
        {
            var eye = hit.Target.Eye;
            if (hit.Target.TakeHit(hit.Damage, HitKind.Projectile, new Vector3(eye.X - hit.Position.X, 0f, eye.Z - hit.Position.Z),
                    2f, 0f, "a dart trap"))
                dealt += hit.Damage;
        }
        for (var i = _missiles.Flying.Count - 1; i >= 0; i--)
        {
            var dart = _missiles.Flying[i];
            foreach (var mob in mobs)
            {
                if (mob.IsDying || mob.IsAmbient || !mob.OverlapsBox(dart.Position, ThrownProjectile.HalfExtent)) continue;
                mob.TakeDamage(TrapConfig.DartDamage);
                _missiles.Drop(i);
                break;
            }
        }
        return dealt;
    }
}
