namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the shipwrecks on the wide beaches (<c>WorldGen/Coast/Wrecks</c>): half a wooden ship run aground, tilted
/// and part sunk, its broken end toward the sea and one chest in its hold. Lengths are blocks.
/// </summary>
public static class ShipwreckConfig
{
    /// <summary>Whether shipwrecks generate (<c>VOXEL_WORLDGEN_OFF=Shipwrecks</c> switches them off).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("Shipwrecks") && BeachConfig.Enabled;

    // --- Where: one hashed candidate cell of CellBlocks, which holds a wreck with Chance if one of SiteAttempts centers
    // lies on a wide beach and fits. Most cells hold no beach at all, so the attempts are many and cheap ---
    public const int CellBlocks = 192;
    public const int SiteAttempts = 40;
    public const float Chance = 0.35f;

    // --- The site: the ground under the hull lies within MaxStep of its middle's and is dry, and the middle stands no
    // higher than MaxGround over the sea, near the tide line ---
    public const int MaxStep = 1;
    public const int SampleStep = 3;
    public const int MaxGround = 4;

    // --- The hull, in the ship's own frame: Length from the break to the stem or the transom, HalfBeam at the widest,
    // Height from the keel to the rail, the deck at DeckHeight, planking PlankThickness thick ---
    public const float Length = 14f;
    public const float HalfBeam = 4.6f;
    public const float Height = 7.2f;
    public const float DeckHeight = 5.7f;
    public const float PlankThickness = 1.05f;

    /// <summary>How deep the keel lies under the sand amidships.</summary>
    public const float Sunk = 2.3f;

    // --- How it lies: a roll onto one side between the two, in degrees, and the end lifted by up to MaxPitch ---
    public const float MinRoll = 8f;
    public const float MaxRoll = 17f;
    public const float MinPitch = 2f;
    public const float MaxPitch = 6f;

    /// <summary>The share of plank lengths missing from the hull above the sand, and of the deck.</summary>
    public const float HoleChance = 0.07f;
    public const float DeckHoleChance = 0.16f;

    /// <summary>How many loose pieces are tried on the sand round the hull.</summary>
    public const int DebrisTries = 16;

    /// <summary>The farthest a wreck writes from its middle column.</summary>
    public const int Reach = 14;

    /// <summary>The lowest and highest cells a wreck writes, from its ground.</summary>
    public const int Depth = 4;
    public const int Top = 11;

    public const int SiteCacheCapacity = 128;
    public const int SiteCacheGenerations = 4;

    /// <summary>How many cells out <c>/locate shipwreck</c> searches.</summary>
    public const int LocateRings = 24;
}
