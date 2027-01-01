using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the panda, the bamboo forest's one animal (<see cref="Deer"/>'s kin): it heeds nobody (no alert and no flee
/// range), so a player may walk right up to it, and runs only when it is hurt. Distances are blocks, times seconds.
/// </summary>
public static class PandaConfig
{
    public static readonly GrazerTuning Tuning = new(1.4f, 0.48f, 1.05f, 5f, 8f, 0.8f, 0f, 0f, RestShare: 0.22f);

    // Its share among the species a turn inside a bamboo forest can pick; it lives nowhere else
    public const float SpawnWeight = 6f;
    // Ones and twos
    public const int GroupMin = 1;
    public const int GroupMax = 2;

    // A stroll that would leave the forest turns back to its middle, as long as the forest is within this many blocks
    public const int HomeRangeBlocks = 24;

    // Heard within this many blocks of the camera, every few seconds from this range
    public const float CallRangeBlocks = 20f;
    public const float CallMinSeconds = 16f;
    public const float CallMaxSeconds = 45f;
}
