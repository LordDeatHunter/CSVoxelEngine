using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The boulders a Magma Elemental's smash shakes loose from its volcano chamber's walls, on the authoritative side only
/// (singleplayer and the server): <see cref="Shake"/> plans <see cref="MobConfig.MagmaElementalRockfallRocks"/> falls,
/// one onto every player standing in the arena and the rest onto random footing (<see cref="VolcanoArena.FootingDistance"/>),
/// each leaving the wall high over the lava near its landing's bearing (<see cref="LaunchPoint"/>) on an arc solved to
/// come down there (<see cref="LaunchVelocity"/>), staggered over the first moments. Each boulder flies as a plain
/// <see cref="ThrownProjectile"/> of the <c>volcanic_boulder</c> item (a big charred stone cube), so a client mirrors and
/// draws it like any mob missile. A boulder that falls on a player, or comes down beside one (on footing or splashing
/// into the lava), hurts them (<see cref="Hits"/>, billed by the cave manager). GL-free, main thread only.
/// </summary>
internal sealed class VolcanoRockfall
{
    /// <summary>The item a boulder flies as.</summary>
    public const string BoulderItem = "volcanic_boulder";

    private const int Surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;

    private readonly ushort _boulderId;
    // Half the boulder's drawn edge, which its touch matches
    private readonly float _halfExtent;
    private readonly List<PendingRock> _pending = [];
    private readonly List<ThrownProjectile> _flying = [];
    private readonly List<RockHit> _hits = [];
    private readonly List<Vector3> _aims = [];

    /// <summary>The boulders in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Flying => _flying;

    /// <summary>The non-immune targets the boulders fell on during the most recent <see cref="Update"/>.</summary>
    public IReadOnlyList<RockHit> Hits => _hits;

    public VolcanoRockfall()
    {
        _boulderId = ContentRegistry.RequireItem(BoulderItem).Id;
        _halfExtent = (ItemRegistry.TryGet(_boulderId)?.ThrowSize ?? 1f) * 0.5f;
    }

    /// <summary>Plans one smash's fall in <paramref name="site"/>'s chamber: a boulder onto the feet of every target
    /// standing in its arena (up to <see cref="MobConfig.MagmaElementalRockfallAimJitter"/> off), the rest onto random
    /// footing, each leaving within <see cref="MobConfig.MagmaElementalRockfallSpreadSeconds"/>.</summary>
    public void Shake(VolcanoSite site, IReadOnlyList<IMobTarget> targets, Random random)
    {
        _aims.Clear();
        for (var t = 0; t < targets.Count && _aims.Count < MobConfig.MagmaElementalRockfallRocks; t++)
        {
            var feet = targets[t].Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            if (targets[t].IsImmune || !InArena(site, feet)) continue;
            var angle = random.NextSingle() * MathF.Tau;
            var off = random.NextSingle() * MobConfig.MagmaElementalRockfallAimJitter;
            _aims.Add(feet + new Vector3(MathF.Cos(angle) * off, 0f, MathF.Sin(angle) * off));
        }
        for (var i = 0; i < MobConfig.MagmaElementalRockfallRocks; i++)
        {
            var landing = i < _aims.Count ? _aims[i] : RandomLanding(site, random);
            var from = LaunchPoint(site, landing, random);
            _pending.Add(new PendingRock(random.NextSingle() * MobConfig.MagmaElementalRockfallSpreadSeconds, from,
                LaunchVelocity(from, landing, MobConfig.MagmaElementalRockfallFlightSeconds)));
        }
    }

    /// <summary>The launch velocity that carries a body under <see cref="ThrownProjectile.Gravity"/> from
    /// <paramref name="from"/> to <paramref name="to"/> in <paramref name="seconds"/>.</summary>
    public static Vector3 LaunchVelocity(Vector3 from, Vector3 to, float seconds) =>
        (to - from) / seconds + new Vector3(0f, 0.5f * ThrownProjectile.Gravity * seconds, 0f);

    /// <summary>Where a boulder bound for <paramref name="landing"/> leaves the chamber's wall:
    /// <see cref="MobConfig.MagmaElementalRockfallLaunchHeight"/> over the lava,
    /// <see cref="MobConfig.MagmaElementalRockfallWallInset"/> in from the wall, at the landing's bearing from the axis
    /// turned up to <see cref="MobConfig.MagmaElementalRockfallBearingDegrees"/> either way.</summary>
    public static Vector3 LaunchPoint(VolcanoSite site, Vector3 landing, Random random)
    {
        var axis = new Vector2(site.Deep.AxisX + 0.5f, site.Deep.AxisZ + 0.5f);
        var turn = (random.NextSingle() * 2f - 1f) * MobConfig.MagmaElementalRockfallBearingDegrees * (MathF.PI / 180f);
        var bearing = MathF.Atan2(landing.Z - axis.Y, landing.X - axis.X) + turn;
        var y = Surface + 1 + (int)MobConfig.MagmaElementalRockfallLaunchHeight;
        var radius = (float)VolcanoShape.InteriorRadius(y) - MobConfig.MagmaElementalRockfallWallInset;
        return new Vector3(axis.X + MathF.Cos(bearing) * radius, y + 0.5f, axis.Y + MathF.Sin(bearing) * radius);
    }

    // A random standing point on the arena's footing (the ring, an arm or a stone), at its surface; open lava when no
    // try finds footing
    private static Vector3 RandomLanding(VolcanoSite site, Random random)
    {
        var dx = 0f;
        var dz = 0f;
        for (var attempt = 0; attempt < 16; attempt++)
        {
            var angle = random.NextSingle() * MathF.Tau;
            var radius = MathF.Sqrt(random.NextSingle()) * WorldGenerationConfig.VolcanoArenaRadius;
            (dx, dz) = (MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
            if (VolcanoArena.FootingDistance(site, dx, dz) <= 0) break;
        }
        var surface = VolcanoArena.ArmSurface2(MathF.Sqrt(dx * dx + dz * dz)) * 0.5f;
        return new Vector3(site.Deep.AxisX + 0.5f + dx, surface, site.Deep.AxisZ + 0.5f + dz);
    }

    // Whether a target's feet stand over the arena's pool, from the lava up to the arms' reach
    private static bool InArena(VolcanoSite site, Vector3 feet)
    {
        var dx = feet.X - (site.Deep.AxisX + 0.5f);
        var dz = feet.Z - (site.Deep.AxisZ + 0.5f);
        return dx * dx + dz * dz <= VolcanoArena.PoolRadius * VolcanoArena.PoolRadius
               && feet.Y >= Surface && feet.Y <= Surface + 2 + WorldGenerationConfig.VolcanoArenaArmRise
               + WorldGenerationConfig.VolcanoShaftHeadroom;
    }

    /// <summary>
    /// One frame: launches the boulders whose moment has come, flies every one, and refills <see cref="Hits"/>: a
    /// boulder that touches a target falls on it, one that strikes footing or splashes into the lava crushes every
    /// target within <see cref="MobConfig.MagmaElementalRockfallImpactRadius"/> of where it came down. Each is spent
    /// then, or when its flight runs out.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        _hits.Clear();
        Launch(deltaTime);
        for (var i = _flying.Count - 1; i >= 0; i--)
        {
            var rock = _flying[i];
            var alive = rock.Update(deltaTime, chunks, null, out _);
            var touched = false;
            for (var t = 0; t < targets.Count; t++)
            {
                if (!MobTargets.BodyTouches(targets[t].Eye, rock.Position, _halfExtent)) continue;
                touched = true;
                if (!targets[t].IsImmune) _hits.Add(new RockHit(targets[t], rock.Position));
            }
            var sunk = rock.Position.Y < Surface + 1;
            if (!touched && alive && !sunk) continue;
            if (!touched && (sunk || rock.Landed)) Crush(rock.Position, targets);
            _flying.RemoveAt(i);
        }
    }

    private void Launch(float deltaTime)
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var rock = _pending[i];
            rock.Delay -= deltaTime;
            _pending[i] = rock;
            if (rock.Delay > 0f) continue;
            _flying.Add(new ThrownProjectile(_boulderId, rock.From, rock.Velocity, 0f, 1f,
                lifeSeconds: MobConfig.MagmaElementalRockfallFlightSeconds + 2f));
            _pending.RemoveAt(i);
        }
    }

    // A boulder that came down: every non-immune target whose feet stand within the impact radius of it
    private void Crush(Vector3 at, IReadOnlyList<IMobTarget> targets)
    {
        const float reach = MobConfig.MagmaElementalRockfallImpactRadius;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune) continue;
            var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            var flat = new Vector2(feet.X - at.X, feet.Z - at.Z);
            if (flat.LengthSquared() > reach * reach || feet.Y < at.Y - 1.5f || feet.Y > at.Y + reach) continue;
            _hits.Add(new RockHit(target, at));
        }
    }

    private struct PendingRock(float delay, Vector3 from, Vector3 velocity)
    {
        public float Delay = delay;
        public readonly Vector3 From = from;
        public readonly Vector3 Velocity = velocity;
    }

    /// <summary>One boulder landing on a target: who, and where the boulder was (the shove's source).</summary>
    public readonly record struct RockHit(IMobTarget Target, Vector3 Position);
}
