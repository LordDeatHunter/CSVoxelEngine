namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the fish of fresh water (<c>Fish</c>'s <c>Trout</c> and <c>Catfish</c>): their bodies, how they swim and
/// where they spawn (<c>WildlifeSpawnRules.Sea</c>). The shared fish numbers (the dart, the alarm, the school spread)
/// are <see cref="WildlifeConfig"/>'s. Speeds are blocks per second.
/// </summary>
public static class FreshwaterFishConfig
{
    // --- Trout: the cold and temperate land's rivers and lakes; small, quick and in schools of TroutSchoolMin..Max.
    // It keeps anywhere from just over the bed to a few blocks above it, so a shallow river shows it. ---
    public const float TroutSpawnWeight = 4f;
    public const float TroutHeight = 0.36f;
    public const float TroutHalfExtent = 0.18f;
    public const float TroutCruiseSpeed = 3.4f;
    public const float TroutHoverMinBlocks = 0.3f;
    public const float TroutHoverMaxBlocks = 3f;
    public const int TroutMinWaterDepthBlocks = 2;
    public const int TroutSchoolMin = 3;
    public const int TroutSchoolMax = 6;

    // --- Catfish: lakes, rivers, swamps and mangroves of the warm land; larger and slow, alone, nosing along the
    // bottom (a hover band just over the bed, its floor the shared fish clearance). ---
    public const float CatfishSpawnWeight = 2.5f;
    public const float CatfishHeight = 0.5f;
    public const float CatfishHalfExtent = 0.3f;
    public const float CatfishCruiseSpeed = 1.3f;
    public const float CatfishHoverMinBlocks = 0.3f;
    public const float CatfishHoverMaxBlocks = 0.9f;
    public const int CatfishMinWaterDepthBlocks = 2;
}
