using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// One organic sky island before it is built: where it stands, its <see cref="Form"/>, the lobes and tubes its body is
/// made of and the feature it rolled. Small and cheap, so the spacing (<see cref="SkyIslandSites"/>) can weigh islands
/// against each other without building any; <see cref="Body"/> is the finished land. Immutable, a pure function of its
/// cell and the seed; two plans with the same roll in the same place are equal.
/// </summary>
public sealed record SkyIslandPlan
{
    /// <summary>How far past its surface a lobe or tube can still carry land: the density the noise is faded out at.</summary>
    internal const float NoiseReach = 0.24f;

    /// <summary>The blocks of open sky a body keeps inside its bounds: the interpolated lattice reaches under two steps
    /// past its last solid point.</summary>
    internal const int Margin = 6;

    /// <summary>Least and most the relief noise scales a lobe's land by.</summary>
    internal const float MinRelief = 0.4f, MaxRelief = 1.7f;

    /// <summary>The roll everything about the island comes from.</summary>
    internal ulong Hash { get; init; }

    /// <summary>The size tier, 0 the biggest (<see cref="SkyIslandBodyConfig.CellBlocks"/>).</summary>
    public int Tier { get; init; }

    /// <summary>The build of the body.</summary>
    public SkyIslandForm Form { get; init; }

    /// <summary>The nominal reach of the island from its center, in blocks: its size.</summary>
    public float Size { get; init; }

    /// <summary>The feature it rolled; its <see cref="SkyIslandBody.Feature"/> is what its land allowed.</summary>
    internal SkyIslandFeature Rolled { get; init; }

    internal SkyLobe[] Lobes { get; init; } = [];
    internal SkyTube[] Tubes { get; init; } = [];
    internal SkyDisc[] Discs { get; init; } = [];

    /// <summary>Whether stalactites hang under it: a few islands only.</summary>
    internal bool Stalactites { get; init; }

    /// <summary>The open air it keeps round itself.</summary>
    internal float Space { get; init; }

    /// <summary>No land lies farther than this from its center in plan, over its ground level or under it.</summary>
    internal int Radius { get; init; }
    internal int Rise { get; init; }
    internal int Drop { get; init; }

    /// <summary>How much farther down than its land its feature may hang: a grove's trees, a fall. 0 on most.</summary>
    internal int Hang { get; init; }

    /// <summary>The world column of its center and its ground level.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }

    /// <summary>The finished land, built on first use and cached (<see cref="SkyIslandBodies"/>).</summary>
    public SkyIslandBody Body => SkyIslandBodies.Of(this);

    /// <summary>Whether <paramref name="other"/> stands closer than the space the two keep.</summary>
    internal bool Crowds(SkyIslandPlan other)
    {
        var space = 0.5f * (Space + other.Space);
        float dx = other.X - X, dy = other.Y - Y, dz = other.Z - Z;
        var reach = Radius + other.Radius + space;
        if (MathF.Abs(dx) > reach || MathF.Abs(dz) > reach) return false;
        foreach (var mine in Discs)
        foreach (var theirs in other.Discs)
            if (mine.GapTo(theirs, dx, dy, dz) < space) return true;
        return false;
    }

    /// <summary>Whether <paramref name="other"/> is the same island: the same roll in the same place.</summary>
    public bool Equals(SkyIslandPlan? other) => other != null && other.Hash == Hash && other.X == X && other.Y == Y && other.Z == Z;

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Hash, X, Y, Z);
}
