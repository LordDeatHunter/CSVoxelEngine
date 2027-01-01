namespace VoxelEngine.Config;

/// <summary>Tuning of the vanished sky people's homes and hamlets (<c>WorldGen/Sky/Homes</c>), Dynamic worlds only.</summary>
public static class SkyHomeConfig
{
    public static readonly bool SkyHomesEnabled = WorldgenSwitches.IsOn("SkyHomes");

    /// <summary>The cells one home (or bell pavilion) and one hamlet are looked for in, in blocks a side. A site never leaves
    /// its cell.</summary>
    public const int HomeCellBlocks = 400;
    public const int HamletCellBlocks = 1000;

    /// <summary>How many rings of cells <c>/locate</c> asks for a home and for a hamlet.</summary>
    public const int HomeLocateRings = 4;
    public const int HamletLocateRings = 2;

    /// <summary>How many islands a home cell asks, and how many yards a hamlet cell tries, before it stays empty.</summary>
    public const int HomeIslandTries = 24;
    public const int HamletTries = 48;

    /// <summary>The spots tried on one landmass and on one island for one building.</summary>
    public const int SpotTries = 40;

    /// <summary>What a home cell looks for first, as shares of the cells: a bell pavilion with its gate, a cliff house, a
    /// tiered hall, a round lodge; the rest, and whoever finds no room, a small home.</summary>
    public const float ShrineShare = 0.14f;
    public const float CliffShare = 0.18f;
    public const float HallShare = 0.12f;
    public const float LodgeShare = 0.13f;

    /// <summary>The share of a cliff house's back wall that must have rock behind it.</summary>
    public const float CliffBackShare = 0.8f;

    /// <summary>The smallest organic island a home stands on, by its size.</summary>
    public const float MinIslandSize = 14f;

    /// <summary>The most the land may fall away under a building, filled by its stone foot, and the most a path is built up
    /// over it or cut into it.</summary>
    public const int MaxFoot = 4;
    public const int MaxPathFill = 5;
    public const int MaxPathCut = 3;

    /// <summary>The longest path from a door out to the open land, and from one to a hamlet's yard.</summary>
    public const int LoneWalkMax = 14;
    public const int HamletWalkMax = 46;

    /// <summary>The rows a path keeps open over it.</summary>
    public const int PathHeadroom = 3;

    /// <summary>The open sky a site keeps over its roofs, and the columns it keeps from any ruin, waystone, citadel, garden
    /// and other site.</summary>
    public const int Overhead = 8;
    public const int Clearance = 6;

    /// <summary>The smallest organic island a hamlet stands on.</summary>
    public const float MinHamletIslandSize = 34f;

    /// <summary>A hamlet's yard: its radius, and the most the land under it may stray from its height.</summary>
    public const int YardMinRadius = 7;
    public const int YardMaxRadius = 9;
    public const int YardMaxStep = 3;

    /// <summary>The fewest homes a hamlet has and the most it tries for.</summary>
    public const int HamletMinHomes = 3;
    public const int HamletMaxHomes = 5;

    /// <summary>The most a building may stand over or under the yard it faces.</summary>
    public const int HamletMaxRise = 7;

    /// <summary>How many places are tried for each building round a yard.</summary>
    public const int HamletPlaceTries = 28;

    /// <summary>How near a player a pavilion or gate draws a shrine fox, and how far from it the fox appears.</summary>
    public const float FoxDrawRadius = 72f;
    public const float FoxMinRadius = 5f;
    public const float FoxMaxRadius = 16f;

    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
