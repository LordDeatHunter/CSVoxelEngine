using VoxelEngine.Player;

namespace VoxelEngine.Tests.Support;

/// <summary>Runs an unload to its end: the manager spreads one over frames
/// (<see cref="StreamingConfig.ChunkUnloadScanPerFrame"/>).</summary>
internal static class ChunkUnloads
{
    /// <summary>Runs frames around the camera until its unload scan is done.</summary>
    internal static void UpdateUntilUnloaded(this ChunkManager manager, Camera camera)
    {
        do manager.Update(camera);
        while (manager.IsUnloading);
    }
}
