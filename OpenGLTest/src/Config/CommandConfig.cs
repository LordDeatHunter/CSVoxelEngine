namespace VoxelEngine.Config;

/// <summary>Chat command tuning: how far <c>/spawn</c> looks for the block under the crosshair and where it puts a
/// creature when the look hits nothing, and the widest radius <c>/killmobs</c> takes.</summary>
public static class CommandConfig
{
    // --- /spawn without coordinates (SpawnCommand.LookSpawnPoint) ---
    // The look ray stops at SpawnReachBlocks; a ray that hits nothing puts the creature's feet
    // SpawnMissBlocks along the look from the eye instead, close enough to see it fall.
    public const float SpawnReachBlocks = 64f;
    public const float SpawnMissBlocks = 4f;

    // --- /killmobs <radius> ---
    public const int KillMobsMaxRadius = 1024;
}
