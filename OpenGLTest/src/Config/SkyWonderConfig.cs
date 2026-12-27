namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the strange islands of a Dynamic world's sky (<c>WorldGen/Sky/Wonders</c>): the hollow islands, the hanging
/// groves and the falls that spill over a rim. Each is one feature of an organic island
/// (<c>SkyIslandFeatures.Roll</c>), so an island never carries two.
/// </summary>
public static class SkyWonderConfig
{
    // --- Rolls: shares of the islands of the two bigger tiers; the land refuses some, so what stands is less ---

    /// <summary>The chance of a hollow, on an island of at least <see cref="HollowMinReach"/>.</summary>
    public const float HollowChance = 0.16f;
    public const float HollowMinReach = 32f;

    /// <summary>The chance of a hanging grove, on an island of at least <see cref="GroveMinReach"/>.</summary>
    public const float GroveChance = 0.15f;
    public const float GroveMinReach = 28f;

    /// <summary>The chance of a pond or lake that spills over the rim.</summary>
    public const float FallsChance = 0.05f;

    /// <summary>Entries and generations of the cache of what hangs and stands on such an island.</summary>
    public const int GrowthCacheCapacity = 128;
    public const int GrowthCacheGenerations = 4;

    // --- Hollows (HollowCarver) ---

    /// <summary>Spots an island tries for its room.</summary>
    public const int HollowTries = 40;

    /// <summary>The room's reach as a share of its island's, and its least and most in blocks.</summary>
    public const float RoomShare = 0.34f;
    public const float RoomMinReach = 10f;
    public const float RoomMaxReach = 21f;

    /// <summary>The room's height as a share of its reach, and its least and most.</summary>
    public const float RoomHeightShare = 0.85f;
    public const float RoomMinHeight = 9f;
    public const float RoomMaxHeight = 16f;

    /// <summary>The fewest cells of rock left over the room and under it.</summary>
    public const int RoomRoof = 4;
    public const int RoomBase = 4;

    /// <summary>Half the width of the side mouth at the room and how much wider it is at the flank, and its height.</summary>
    public const float MouthMinHalf = 5f;
    public const float MouthMaxHalf = 8f;
    public const float MouthFlare = 1.35f;
    public const float MouthMinHeight = 8f;
    public const float MouthMaxHeight = 12f;

    /// <summary>The longest way through the rock from the room's edge to the flank: longer is a tunnel, not a mouth.</summary>
    public const int MouthMaxLength = 13;

    /// <summary>The share of the rooms that open through the belly too, and the hole's radius.</summary>
    public const float BellyChance = 0.35f;
    public const float BellyMinRadius = 3.5f;
    public const float BellyMaxRadius = 5.5f;

    /// <summary>The most rock a hole through the belly or the roof goes through.</summary>
    public const int ShaftMaxLength = 16;

    /// <summary>The share of the rooms with a hole in the roof that lets a shaft of light down, and its radius.</summary>
    public const float SkylightChance = 0.6f;
    public const float SkylightMinRadius = 2.2f;
    public const float SkylightMaxRadius = 4f;

    /// <summary>Least and most radius of the room's pool, and its depth.</summary>
    public const float RoomPoolMinRadius = 3f;
    public const float RoomPoolMaxRadius = 6f;
    public const int RoomPoolDepth = 2;

    /// <summary>The fewest floor columns a hollow is worth having for.</summary>
    public const int RoomMinFloor = 170;

    // --- The hanging garden in a hollow (HollowGarden, SkyCover) ---

    /// <summary>The share of the floor that is glowing moss, and that grows a plant.</summary>
    public const float GlowMossShare = 0.07f;
    public const float RoomPlantShare = 0.5f;

    /// <summary>The share of the ceiling that hangs a vine, from its thin patches to its thick ones.</summary>
    public const float RoomVineMin = 0.04f;
    public const float RoomVineMax = 0.34f;

    /// <summary>One ceiling column in this many hangs a string of glowing fruit or a bellflower.</summary>
    public const int RoomLampRate = 38;

    /// <summary>The air a ceiling's plants leave over the floor, but along the walls.</summary>
    public const int RoomHeadroom = 4;

    /// <summary>The longest vine of a ceiling.</summary>
    public const int RoomVineMaxLength = 11;

    /// <summary>The share of the hollows that hide a chest.</summary>
    public const float CacheChance = 0.4f;

    /// <summary>How far <c>/locate</c> looks for a strange island, in blocks.</summary>
    public const int LocateBlocks = 1600;

    // --- Hanging groves (HangingGrove) ---

    /// <summary>How far a grove may hang under its island's land.</summary>
    public const int GroveHang = 30;

    /// <summary>Least and most radius of a root ledge, and how far under the hull one is slung.</summary>
    public const float GroveLedgeMinRadius = 2.2f;
    public const float GroveLedgeMaxRadius = 3.4f;
    public const int GroveLedgeDepth = 7;

    /// <summary>The blocks between two ledges, and how much a bridge sags for its length.</summary>
    public const float GroveLegBlocks = 13f;
    public const float GroveBridgeSag = 0.12f;

    /// <summary>The thickest rim a way down hangs over.</summary>
    public const int GroveRimMost = 14;

    /// <summary>The trees of the smallest and of the largest grove, the blocks between two, and the share that are windcedars.</summary>
    public const float GroveMinTrees = 6f;
    public const float GroveMaxTrees = 22f;
    public const int GroveTreeSpacing = 8;
    public const float GroveCedarShare = 0.35f;

    /// <summary>The share of the hull that hangs a vine, from its thin patches to its thick ones, and the longest one.</summary>
    public const float GroveVineMin = 0.03f;
    public const float GroveVineMax = 0.42f;
    public const float GroveVineMaxLength = 24f;

    /// <summary>The share of the lowest wood of roots and boughs that hangs a strand.</summary>
    public const float GroveBoughVineShare = 0.2f;

    /// <summary>One column of the hull in this many hangs a light.</summary>
    public const int GroveLampRate = 70;

    // --- Edge waterfalls (FallDigger, SkyFall) ---

    /// <summary>The places tried for a pond at the rim, and the shortest and longest fall, in blocks.</summary>
    public const int FallTries = 60;
    public const int FallMinLength = 30;
    public const int FallMaxLength = 115;

    /// <summary>The air between the end of a fall and any land under it, trees and roofs included.</summary>
    public const int FallClearance = 26;

    /// <summary>The size of an island from which a stream may run five lanes wide instead of three.</summary>
    public const float FallWideReach = 34f;

    /// <summary>Least and most radius of the pond, the most of the island it takes, its depth and the slope it bears.</summary>
    public const float FallPondMinRadius = 4f;
    public const float FallPondMaxRadius = 10f;
    public const float FallPondMaxShare = 0.28f;
    public const int FallPondDepth = 4;
    public const int FallPondMaxSlope = 3;

    /// <summary>Least and most length of the stream from the pond to the rim, how far it may step down in all, and the
    /// highest swell of the ground it cuts through.</summary>
    public const float FallStreamMin = 3f;
    public const float FallStreamMax = 14f;
    public const int FallStreamMaxDescent = 6;
    public const int FallStreamMaxCut = 3;
}
