using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental's side of its arena: every geometric question its fight asks, answered from one place. Inside a
/// volcano (<see cref="Of"/>) it reads the chamber's platform through <see cref="VolcanoArena"/> alone (the opening's
/// cell for the axis and the lava's height, the chest's cell for the arms' bearing, the footing distance, the arms'
/// rise and the stepping stones), so the chamber may stand at any height; anywhere else (<see cref="Flat"/>: a scenario
/// spawn, a test) it is the same ring and X of arms laid flat at the body's own lava level. Arms are numbered from the
/// chest's (0) round the axis, a quarter turn apart; the ring is cut into <see cref="MagmaElementalConfig.EruptSectors"/>
/// sectors from arm 0's bearing. Authoritative side only (a client runs no worldgen). GL-free.
/// </summary>
internal sealed class MagmaArena
{
    private const float Ring = WorldGenerationConfig.VolcanoArenaRingRadius;
    private const float Opening = WorldGenerationConfig.VolcanoArenaOpeningRadius;
    private const float Reach = WorldGenerationConfig.VolcanoArenaRadius;
    private const float ArmHalfWidth = (float)WorldGenerationConfig.VolcanoArenaArmHalfWidth;
    private const float StoneRadius = (float)WorldGenerationConfig.VolcanoArenaStoneRadius;

    private readonly VolcanoSite _site;
    private readonly bool _real;
    private readonly List<(Vector2 At, float Feet)> _stones = [];
    private readonly List<Vector2> _stations = [];

    /// <summary>The arena's axis: the middle of the lava opening.</summary>
    public Vector2 Center { get; }

    /// <summary>The height of the lava's surface, where the body's feet are and the ring's floor lies.</summary>
    public float LavaTop { get; }

    /// <summary>The bearing (atan2 of z over x) of arm 0, the chest's.</summary>
    public float ArmAngle { get; }

    /// <summary>Where the body may surface: the opening first, then every usable bay.</summary>
    public IReadOnlyList<Vector2> Stations => _stations;

    private MagmaArena(VolcanoSite site, bool real, Vector2 center, float lavaTop, float armAngle)
    {
        _site = site;
        _real = real;
        Center = center;
        LavaTop = lavaTop;
        ArmAngle = armAngle;
        if (real)
            foreach (var (x, z, feet) in VolcanoArena.Stones(site))
                _stones.Add((center + new Vector2((float)x, (float)z), feet));

        _stations.Add(center);
        for (var bay = 0; bay < 4; bay++)
        {
            var (sin, cos) = MathF.SinCos(armAngle + MathF.PI / 4f + bay * MathF.PI / 2f);
            var offset = new Vector2(cos, sin) * MagmaElementalConfig.BayRadius;
            if (!real || VolcanoArena.IsOpenLava(site, offset.X, offset.Y,
                    MagmaElementalConfig.HalfExtent + MagmaElementalConfig.BayClearance))
                _stations.Add(center + offset);
        }
    }

    /// <summary>The arena of <paramref name="site"/>'s chamber.</summary>
    public static MagmaArena Of(VolcanoSite site)
    {
        var (x, y, z) = VolcanoArena.OpeningCell(site);
        var (chestX, _, chestZ) = VolcanoArena.ChestCellOf(site);
        return new MagmaArena(site, true, new Vector2(x + 0.5f, z + 0.5f), y + 1,
            RefineArmAngle(site, MathF.Atan2(chestZ - z, chestX - x)));
    }

    /// <summary>The same ring and arms laid flat round <paramref name="center"/> at <paramref name="lavaTop"/>, arm 0
    /// along +X: the arena of a boss outside any volcano.</summary>
    public static MagmaArena Flat(Vector2 center, float lavaTop) => new(default, false, center, lavaTop, 0f);

    /// <summary>The arena a body at <paramref name="position"/> fights in: its volcano's when it stands in the chamber's
    /// pool, else a flat one round where it is, with its feet (<paramref name="feetY"/>) as the lava's level.</summary>
    public static MagmaArena At(Vector3 position, float feetY)
    {
        var site = VolcanoSites.At(position.X, position.Z);
        if (site.Exists && site.Deep.Exists)
        {
            var arena = Of(site);
            if (MathF.Abs(feetY - arena.LavaTop) <= MagmaElementalConfig.ArenaBelow
                && Vector2.Distance(arena.Center, new Vector2(position.X, position.Z)) <= VolcanoArena.PoolRadius)
                return arena;
        }
        return Flat(new Vector2(position.X, position.Z), feetY);
    }

    /// <summary>Whether this is a volcano's chamber and which.</summary>
    public bool TryGetSite(out VolcanoSite site)
    {
        site = _site;
        return _real;
    }

    // The chest's cell is rounded to the grid, so its bearing is up to a degree off the arm's line: the bearing near it
    // that lies deepest inside the arm, well out from the ring
    private static float RefineArmAngle(VolcanoSite site, float rough)
    {
        const float probe = 22f;
        var best = rough;
        var deepest = double.MaxValue;
        for (var step = -20; step <= 20; step++)
        {
            var angle = rough + step * (0.1f * MathF.PI / 180f);
            var (sin, cos) = MathF.SinCos(angle);
            var distance = VolcanoArena.FootingDistance(site, cos * probe, sin * probe);
            if (distance >= deepest) continue;
            deepest = distance;
            best = angle;
        }
        return best;
    }

    /// <summary>The unit direction arm <paramref name="arm"/> (0..3) runs out from the axis.</summary>
    public Vector2 ArmDirection(int arm)
    {
        var (sin, cos) = MathF.SinCos(ArmAngle + arm * MathF.PI / 2f);
        return new Vector2(cos, sin);
    }

    /// <summary>The bearing of arm <paramref name="arm"/>.</summary>
    public float ArmYaw(int arm) => ArmAngle + arm * MathF.PI / 2f;

    /// <summary>Whether a point lies over one of the arms past the ring (within <paramref name="margin"/> of its edge),
    /// which, and how far out along it.</summary>
    public bool TryArm(Vector2 point, float margin, out int arm, out float along)
    {
        var offset = point - Center;
        for (arm = 0; arm < 4; arm++)
        {
            var direction = ArmDirection(arm);
            along = Vector2.Dot(offset, direction);
            var across = offset.X * direction.Y - offset.Y * direction.X;
            if (along > Ring && along <= Reach + margin && MathF.Abs(across) <= ArmHalfWidth + margin) return true;
        }
        arm = -1;
        along = 0f;
        return false;
    }

    /// <summary>The arm whose line a point lies nearest to, wherever it stands.</summary>
    public int NearestArm(Vector2 point)
    {
        var offset = point - Center;
        var best = 0;
        var most = float.MinValue;
        for (var arm = 0; arm < 4; arm++)
        {
            var along = Vector2.Dot(offset, ArmDirection(arm));
            if (along <= most) continue;
            most = along;
            best = arm;
        }
        return best;
    }

    /// <summary>The ring sector (0..<see cref="MagmaElementalConfig.EruptSectors"/> - 1) a point's bearing falls in.</summary>
    public int SectorOf(Vector2 point)
    {
        var offset = point - Center;
        var turn = MathF.Atan2(offset.Y, offset.X) - ArmAngle;
        turn -= MathF.Floor(turn / MathF.Tau) * MathF.Tau;
        return Math.Min(MagmaElementalConfig.EruptSectors - 1, (int)(turn / SectorSpan));
    }

    /// <summary>The bearing of the middle of ring sector <paramref name="sector"/>.</summary>
    public float SectorYaw(int sector) => ArmAngle + (sector + 0.5f) * SectorSpan;

    /// <summary>The angle one ring sector spans.</summary>
    public static float SectorSpan => MathF.Tau / MagmaElementalConfig.EruptSectors;

    /// <summary>Whether a point stands on solid footing: the ring (not its opening), an arm or a stepping stone.</summary>
    public bool OnFooting(Vector2 point)
    {
        var offset = point - Center;
        var radius = offset.Length();
        if (radius <= Ring) return radius > Opening;
        if (_real) return VolcanoArena.FootingDistance(_site, offset.X, offset.Y) <= 0;
        return TryArm(point, 0f, out _, out _);
    }

    /// <summary>The height a body stands at over a point: the ring's floor, an arm's or a stone's surface there, the
    /// lava's surface over open lava.</summary>
    public float HeightAt(Vector2 point)
    {
        if (!_real || (point - Center).Length() <= Ring) return LavaTop;
        if (TryArm(point, 0f, out _, out var along)) return VolcanoArena.ArmSurface2(along) * 0.5f;
        foreach (var (at, feet) in _stones)
            if (Vector2.DistanceSquared(at, point) <= StoneRadius * StoneRadius) return feet;
        return LavaTop;
    }

    /// <summary>A point at the height a body stands at there (<see cref="HeightAt"/>).</summary>
    public Vector3 OnGround(Vector2 point) => new(point.X, HeightAt(point), point.Y);

    /// <summary>Whether a body whose feet are at <paramref name="feet"/> is in the fight: over the pool, from a little
    /// under the lava up through the chamber.</summary>
    public bool InFight(Vector3 feet) =>
        Vector2.DistanceSquared(Center, new Vector2(feet.X, feet.Z))
        <= MagmaElementalConfig.ArenaRadius * MagmaElementalConfig.ArenaRadius
        && feet.Y >= LavaTop - MagmaElementalConfig.ArenaBelow && feet.Y <= LavaTop + MagmaElementalConfig.ArenaAbove;

    /// <summary>Where a boulder bound for <paramref name="landing"/> leaves the chamber's wall: high over the lava, a
    /// little in from the wall, at the landing's bearing turned by <paramref name="turn"/> radians.</summary>
    public Vector3 WallPoint(Vector3 landing, float turn)
    {
        var bearing = MathF.Atan2(landing.Z - Center.Y, landing.X - Center.X) + turn;
        var y = LavaTop + MagmaElementalConfig.BoulderLaunchHeight;
        var wall = _real ? (float)VolcanoShape.InteriorRadius((int)y) : MagmaElementalConfig.ArenaRadius;
        var radius = wall - MagmaElementalConfig.BoulderWallInset;
        return new Vector3(Center.X + MathF.Cos(bearing) * radius, y + 0.5f, Center.Y + MathF.Sin(bearing) * radius);
    }
}
