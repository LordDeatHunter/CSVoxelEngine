namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the platforms the sky people hung under their islands (<c>WorldGen/Sky/Wonders/Platforms</c>), a feature of an
/// organic island beside the ones of <see cref="SkyWonderConfig"/>, and of the waystone terraces under the large ones.
/// </summary>
public static class HangingPlatformConfig
{
    /// <summary>The chance of a platform on an island that may bear a feature of at least <see cref="MinReach"/>, and of a second
    /// one under an island of <see cref="SecondMinReach"/>.</summary>
    public const float Chance = 0.14f;
    public const float MinReach = 28f;
    public const float SecondChance = 0.5f;
    public const float SecondMinReach = 48f;

    /// <summary>How far a platform may hang under its island's land.</summary>
    public const int Hang = 30;

    // --- The search for a place (HangingSiteSearch) ---

    /// <summary>The designs an island tries in the order it rolls them, the places it tries for each, and the places it
    /// tries for the small lookout when none of them fits.</summary>
    public const int StylesTried = 4;
    public const int TriesPerStyle = 14;
    public const int LookoutTries = 40;

    /// <summary>The share of the tries that go down over the rim; the others go down a shaft through the rock.</summary>
    public const float RimShare = 0.6f;

    /// <summary>The fewest rows of air over a floor, and how many more it may roll.</summary>
    public const int MinClear = 5;
    public const int ClearRoll = 5;

    /// <summary>The longest strand a corner may hang by, and the longest any strand grows where the rock over it is gone.</summary>
    public const int MaxStrand = 20;
    public const int StrandLimit = 40;

    /// <summary>The longest climb down from the land to a floor, and the thickest rock a shaft goes through.</summary>
    public const int MaxClimb = 36;
    public const int ShaftMost = 26;

    /// <summary>The columns between two platforms of one island.</summary>
    public const int Apart = 6;

    // --- The waystone terraces (Platforms/Terrace), a feature of their own ---

    /// <summary>The chance of a terrace on an island of at least <see cref="TerraceMinReach"/> that rolled no other feature.</summary>
    public const float TerraceChance = 0.35f;
    public const float TerraceMinReach = 60f;

    /// <summary>The places an island tries for its terrace, and the sizes and heights it tries for each smaller deck round it.</summary>
    public const int TerraceTries = 160;
    public const int TerraceWingTries = 6;

    /// <summary>The fewest smaller decks a terrace is worth having for.</summary>
    public const int TerraceLeastWings = 2;

    /// <summary>The longest strand a terrace's posts may hang by, and the longest climb down to it.</summary>
    public const int TerraceMaxStrand = 26;
    public const int TerraceMaxClimb = 44;

    // --- What stands on them ---

    /// <summary>The share of the platforms of more than a lookout's size with a chest, and of those chests that hold heirlooms.</summary>
    public const float ChestChance = 0.45f;
    public const float HeirloomShare = 0.18f;

    /// <summary>The share of a floor's plain cells worn down to half boards or rough stone, and of a rail's cells gone.</summary>
    public const float WornShare = 0.09f;
    public const float RailGapShare = 0.07f;

    /// <summary>The share of a broken platform's boards that have fallen.</summary>
    public const float FallenShare = 0.17f;

    /// <summary>Within this many blocks of a platform the sky's hostile mobs spawn as rarely as near a home of the sky people
    /// (<see cref="MobConfig.SkyHomeSpawnShare"/>).</summary>
    public const float CalmRadiusBlocks = 24f;
}
