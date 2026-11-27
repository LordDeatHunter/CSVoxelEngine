namespace VoxelEngine.Config;

/// <summary>Lantern storage and relative fuel tuning; coal duration comes from item fuel data.</summary>
public static class LanternConfig
{
    public const int Slots = 8;
    public const float CarryShoulder = 1.35f;
    public const float CarryElbow = 0.5f;
    public const float HangTilt = -0.28f;
    public const float SlimeDurationShare = 0.25f;
    // How often the authoritative world sweeps newly loaded chunks for generated lanterns to stock (LanternManager)
    public const float StockSweepSeconds = 1f;
}
