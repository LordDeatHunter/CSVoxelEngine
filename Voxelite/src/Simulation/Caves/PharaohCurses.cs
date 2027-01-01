using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.PyramidMobs;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The pharaohs' cursed orbs in flight, on the authoritative side: plain <see cref="MobMissiles"/> that fly straight, but for
/// the ones that turn after somebody (<see cref="PharaohShot.Hunts"/>), slowly enough to run round. An obelisk stops one like
/// a wall would, and all of a pharaoh's vanish with its fight. What a hit does is the owner's to bill (<see cref="Missiles"/>).
/// Main thread only.
/// </summary>
internal sealed class PharaohCurses
{
    private readonly ushort _itemId = ContentRegistry.RequireItem("cursed_orb").Id;
    private readonly List<(ThrownProjectile Orb, Pharaoh From, IMobTarget? Hunts)> _orbs = [];

    /// <summary>The orbs and their hits.</summary>
    public MobMissiles Missiles { get; } = new();

    /// <summary>Lets <paramref name="shot"/> of <paramref name="pharaoh"/> fly.</summary>
    public void Launch(Pharaoh pharaoh, in PharaohShot shot) =>
        _orbs.Add((Missiles.Launch(_itemId, shot.Origin, shot.Velocity, shot.Damage, 0f, shot.LifeSeconds), pharaoh, shot.Hunts));

    /// <summary>Turns the hunting ones and stops the ones that struck an obelisk, before they fly on; one whose pharaoh is
    /// no longer among <paramref name="mobs"/>, is dying or has nobody left to fight is gone.</summary>
    public void Steer(float deltaTime, IReadOnlyList<CaveMob> mobs)
    {
        for (var i = _orbs.Count - 1; i >= 0; i--)
        {
            var (orb, pharaoh, hunts) = _orbs[i];
            if (IndexOf(orb) < 0 || pharaoh.IsDying || !mobs.Contains(pharaoh) || pharaoh.Combat is not { Fighters.Count: > 0 }
                || PharaohGround.Stops(pharaoh.Marks, orb.Position))
            {
                Drop(i);
                continue;
            }
            if (hunts is { IsDead: false }) orb.Redirect(Turned(orb.Velocity, RealmMob.ChestOf(hunts.Eye) - orb.Position, deltaTime));
        }
    }

    private static Vector3 Turned(Vector3 velocity, Vector3 to, float deltaTime)
    {
        var speed = velocity.Length();
        if (speed < 1e-3f || to.LengthSquared() < 1e-4f) return velocity;
        var way = velocity / speed;
        var goal = Vector3.Normalize(to);
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(way, goal), -1f, 1f));
        var most = PharaohMovesConfig.OrbTurnRate * deltaTime;
        if (angle <= most) return goal * speed;
        var turned = Vector3.Lerp(way, goal, most / angle);
        return turned.LengthSquared() < 1e-4f ? velocity : Vector3.Normalize(turned) * speed;
    }

    private void Drop(int index)
    {
        var at = IndexOf(_orbs[index].Orb);
        if (at >= 0) Missiles.Drop(at);
        _orbs.RemoveAt(index);
    }

    private int IndexOf(ThrownProjectile orb)
    {
        for (var i = 0; i < Missiles.Flying.Count; i++)
            if (ReferenceEquals(Missiles.Flying[i], orb)) return i;
        return -1;
    }
}
