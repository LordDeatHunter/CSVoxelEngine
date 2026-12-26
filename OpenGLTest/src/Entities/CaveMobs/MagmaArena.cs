using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental's side of its arena: every geometric question its fight asks, answered from one place. Inside a
/// volcano (<see cref="Of"/>) it reads the chamber through <see cref="VolcanoArena"/> alone: a round lava lake with a
/// deck hanging over it (the well in its middle, the core ring round the well, the outer ring's eighths round the
/// core, four walks out to the gallery, each a span with a breakable wing along either side), a shore at the lava's
/// level and a gallery at the deck's. Anywhere else (<see cref="Flat"/>: a scenario spawn, a test) it is the same plan
/// laid flat at the body's own lava level. Walks are numbered from the entrance's (0) round the axis, a quarter turn
/// apart; the deck's round part is cut into <see cref="MagmaElementalConfig.EruptSectors"/> sectors from walk 0's
/// bearing, the outer ring's eighths; the breakable pieces (<see cref="PieceAt"/>) are those eighths and the wings, each
/// with the ribs that stick out from it over the lake (<see cref="Ribs"/>).
/// Authoritative side only (a client runs no worldgen). GL-free.
/// </summary>
internal sealed class MagmaArena
{
    /// <summary>The well's edge: open lava inside it, the deck's round part from it out to <see cref="RimRadius"/>.</summary>
    public const float WellRadius = WorldGenerationConfig.VolcanoArenaWellRadius + 0.5f;

    /// <summary>The edge of the deck's round part: the lake beyond it, crossed by the walks.</summary>
    public const float RimRadius = WorldGenerationConfig.VolcanoArenaDeckRadius + 0.5f;

    /// <summary>How far out a walk runs: to where the gallery begins.</summary>
    public const float WalkTip = WorldGenerationConfig.VolcanoArenaRadius + 0.5f;

    /// <summary>Half a walk's width: its span and a wing either side.</summary>
    public const float WalkHalfWidth = SpanHalfWidth + WorldGenerationConfig.VolcanoArenaWingWidth;

    /// <summary>How many breakable pieces the deck has: the outer ring's eighths, then two wings to a walk.</summary>
    public const int PieceCount = VolcanoArena.BreakablePieces;

    private const float CoreRadius = WorldGenerationConfig.VolcanoArenaCoreRadius + 0.5f;
    private const float PoolRadius = WorldGenerationConfig.VolcanoArenaPoolRadius + 0.5f;
    private const float SpanHalfWidth = WorldGenerationConfig.VolcanoArenaSpanHalfWidth + 0.5f;

    private readonly VolcanoSite _site;
    private readonly bool _real;
    private readonly List<Vector2> _stations = [];

    /// <summary>The arena's axis: the middle of the well.</summary>
    public Vector2 Center { get; }

    /// <summary>The height of the lava's surface, where the body's feet are.</summary>
    public float LavaTop { get; }

    /// <summary>The height a body stands at on the deck: over the lava in a volcano, level with it laid flat.</summary>
    public float DeckTop { get; }

    /// <summary>The bearing (atan2 of z over x) of walk 0, the entrance's.</summary>
    public float ArmAngle { get; }

    /// <summary>Where the body may surface: the well first, then the lake's bays.</summary>
    public IReadOnlyList<Vector2> Stations => _stations;

    private MagmaArena(VolcanoSite site, bool real, Vector2 center, float lavaTop, float armAngle)
    {
        _site = site;
        _real = real;
        Center = center;
        LavaTop = lavaTop;
        DeckTop = real ? VolcanoArena.DeckLevel : lavaTop;
        ArmAngle = armAngle;
        if (real)
        {
            foreach (var (x, z) in VolcanoArena.RisingSpots(site)) _stations.Add(center + new Vector2((float)x, (float)z));
            return;
        }
        _stations.Add(center);
        for (var bay = 0; bay < VolcanoArena.Bays; bay++)
        {
            var (a, b) = VolcanoArena.Bay(bay);
            _stations.Add(PointAt((float)a, (float)b));
        }
    }

    /// <summary>The arena of <paramref name="site"/>'s chamber.</summary>
    public static MagmaArena Of(VolcanoSite site)
    {
        var (x, _, z) = VolcanoArena.OpeningCell(site);
        var (forwardX, forwardZ) = VolcanoLayout.Forward(site);
        return new MagmaArena(site, true, new Vector2(x + 0.5f, z + 0.5f), VolcanoArena.LavaTop,
            MathF.Atan2(forwardZ, forwardX));
    }

    /// <summary>The same plan laid flat round <paramref name="center"/> at <paramref name="lavaTop"/>, walk 0 along
    /// +X: the arena of a boss outside any volcano.</summary>
    public static MagmaArena Flat(Vector2 center, float lavaTop) => new(default, false, center, lavaTop, 0f);

    /// <summary>The arena a body at <paramref name="position"/> fights in: its volcano's when it stands in the chamber's
    /// lake, else a flat one round where it is, with its feet (<paramref name="feetY"/>) as the lava's level.</summary>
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

    /// <summary>The unit direction walk <paramref name="arm"/> (0..3) runs out from the axis.</summary>
    public Vector2 ArmDirection(int arm)
    {
        var (sin, cos) = MathF.SinCos(ArmYaw(arm));
        return new Vector2(cos, sin);
    }

    /// <summary>The bearing of walk <paramref name="arm"/>.</summary>
    public float ArmYaw(int arm) => ArmAngle + arm * MathF.PI / 2f;

    /// <summary>Whether a point lies over one of the walks past the deck's rim (within <paramref name="margin"/> of its
    /// edge), which, and how far out along it.</summary>
    public bool TryArm(Vector2 point, float margin, out int arm, out float along) =>
        TryWalk(point, margin, out arm, out along, out _);

    private bool TryWalk(Vector2 point, float margin, out int arm, out float along, out float across)
    {
        var offset = point - Center;
        for (arm = 0; arm < 4; arm++)
        {
            var direction = ArmDirection(arm);
            along = Vector2.Dot(offset, direction);
            across = offset.X * direction.Y - offset.Y * direction.X;
            if (along > RimRadius && along <= WalkTip + margin && MathF.Abs(across) <= WalkHalfWidth + margin) return true;
        }
        arm = -1;
        along = 0f;
        across = 0f;
        return false;
    }

    /// <summary>The ribs that stick out from the deck's breakable pieces, in the arena's own frame (<see cref="PointAt"/>).</summary>
    public static IReadOnlyList<VolcanoRib> Ribs => VolcanoArena.Ribs;

    /// <summary>The point <paramref name="a"/> out along walk 0 and <paramref name="b"/> to its side, the arena's own frame.</summary>
    public Vector2 PointAt(float a, float b)
    {
        var (sin, cos) = MathF.SinCos(ArmAngle);
        return Center + new Vector2(a * cos - b * sin, a * sin + b * cos);
    }

    private bool TryRib(Vector2 point, out VolcanoRib rib)
    {
        var offset = point - Center;
        var (sin, cos) = MathF.SinCos(ArmAngle);
        return VolcanoArena.TryRib(offset.X * cos + offset.Y * sin, offset.Y * cos - offset.X * sin, out rib);
    }

    /// <summary>The walk breakable piece <paramref name="piece"/> is a wing of, or -1 for one of the outer ring's.</summary>
    public static int WalkOfPiece(int piece) =>
        piece < VolcanoArena.RingPieces ? -1 : (piece - VolcanoArena.RingPieces) / 2;

    /// <summary>The walk a point is on past the deck's rim: over it within <paramref name="margin"/> of its edge, or on a
    /// rib of one of its wings; -1 for none.</summary>
    public int WalkUnder(Vector2 point, float margin)
    {
        if (TryArm(point, margin, out var arm, out _)) return arm;
        return TryRib(point, out var rib) ? WalkOfPiece(rib.Piece) : -1;
    }

    /// <summary>The walk whose line a point lies nearest to, wherever it stands.</summary>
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

    /// <summary>The sector (0..<see cref="MagmaElementalConfig.EruptSectors"/> - 1) of the deck's round part a
    /// point's bearing falls in.</summary>
    public int SectorOf(Vector2 point)
    {
        var offset = point - Center;
        var turn = MathF.Atan2(offset.Y, offset.X) - ArmAngle;
        turn -= MathF.Floor(turn / MathF.Tau) * MathF.Tau;
        return Math.Min(MagmaElementalConfig.EruptSectors - 1, (int)(turn / SectorSpan));
    }

    /// <summary>The bearing of the middle of sector <paramref name="sector"/>.</summary>
    public float SectorYaw(int sector) => ArmAngle + (sector + 0.5f) * SectorSpan;

    /// <summary>The angle one sector spans.</summary>
    public static float SectorSpan => MathF.Tau / MagmaElementalConfig.EruptSectors;

    /// <summary>
    /// The breakable piece of the deck over a point (0 to <see cref="PieceCount"/> - 1), or -1 where the deck never
    /// breaks or there is none: an eighth of the outer ring, or a wing of a walk over the lake, with their ribs.
    /// </summary>
    public int PieceAt(Vector2 point)
    {
        if (_real)
            return VolcanoArena.PieceAt(_site, (int)MathF.Floor(point.X), VolcanoArena.DeckLevel - 1, (int)MathF.Floor(point.Y));
        var radius = (point - Center).Length();
        if (radius > CoreRadius && radius <= RimRadius) return SectorOf(point);
        if (!TryWalk(point, 0f, out var arm, out var along, out var across)) return TryRib(point, out var rib) ? rib.Piece : -1;
        if (along > PoolRadius || MathF.Abs(across) <= SpanHalfWidth) return -1;
        return VolcanoArena.RingPieces + arm * 2 + (across < 0f ? 1 : 0);
    }

    /// <summary>The cells of breakable piece <paramref name="piece"/> in a volcano; none laid flat.</summary>
    public List<(int X, int Y, int Z)> PieceCells(int piece) => _real ? VolcanoArena.PieceCells(_site, piece) : [];

    /// <summary>Whether a point stands on footing as the arena was built: the deck, or the rock round the lake.</summary>
    public bool OnFooting(Vector2 point)
    {
        var offset = point - Center;
        if (_real) return VolcanoArena.FootingDistance(_site, offset.X, offset.Y) <= 0;
        var radius = offset.Length();
        return radius > PoolRadius || (radius > WellRadius && radius <= RimRadius) || TryArm(point, 0f, out _, out _)
               || TryRib(point, out _);
    }

    /// <summary>The height a body stands at over a point: the deck's or the gallery's, a rib's half a block lower, a
    /// stair's step, the shore's, or
    /// the lava's surface over open lava.</summary>
    public float HeightAt(Vector2 point) =>
        _real ? (float)VolcanoArena.GroundHeight(_site, point.X - Center.X, point.Y - Center.Y) : LavaTop;

    /// <summary>A point at the height a body stands at there (<see cref="HeightAt"/>).</summary>
    public Vector3 OnGround(Vector2 point) => new(point.X, HeightAt(point), point.Y);

    /// <summary>Whether a body whose feet are at <paramref name="feet"/> is in the fight: inside the chamber, from a
    /// little under the lava up to its roof (not the shaft over it).</summary>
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
