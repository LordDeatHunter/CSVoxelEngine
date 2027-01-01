namespace VoxelEngine.Config;

/// <summary>
/// The hardware thresholds the recommended graphics preset is picked by (<c>PresetRecommender</c>). Each
/// component caps the preset on its own and the weakest wins, so every list below is ascending: the memory or count
/// a machine needs before it may get Medium, High and Ultra. RAM thresholds sit a little under the round sizes,
/// since the OS reports a "16 GB" machine as somewhat less.
/// </summary>
public static class GraphicsConfig
{
    /// <summary>Dedicated video memory (MB) a dedicated GPU needs for Medium, High and Ultra. A 4 GB card of the
    /// Quadro T1000 class runs a forest at ~20 fps with fancy leaves and ~49 without, so it stays at Medium.</summary>
    public static readonly int[] DedicatedVramMb = [2048, 6144, 10240];

    /// <summary>Logical cores needed for Medium, High and Ultra: the mesh and worldgen workers run beside the frame.</summary>
    public static readonly int[] CpuCores = [4, 6, 8];

    /// <summary>System RAM (MB) needed for Medium, High and Ultra.</summary>
    public static readonly int[] RamMb = [5500, 11000, 14500];

    /// <summary>The most an integrated GPU (shared memory, laptop or APU) is ever given.</summary>
    public const int IntegratedMaxTier = 1;

    /// <summary>Cores and RAM (MB) an integrated GPU's machine needs for its top tier; below either it gets Low.</summary>
    public const int IntegratedTopCores = 8;
    public const int IntegratedTopRamMb = 14500;

    /// <summary>The tier a GPU gets when it cannot be classified, or a dedicated one whose memory is not reported:
    /// the safe middle (Medium).</summary>
    public const int UnknownGpuTier = 1;
}
