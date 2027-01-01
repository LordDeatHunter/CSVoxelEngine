using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>
/// What becomes of the forest ent's body (<c>EntDecay</c>, shown by <c>GardenBossDeaths</c>), in seconds since the killing blow.
/// Its death clip ends lying at about 5 s. Its crown goes to autumn while it still falls and is bare soon after, its eyes go
/// out, then the wood grays, moss takes it from the ground up, and it comes apart. Colors named linear are linear.
/// </summary>
public static class EntDeathConfig
{
    public const float Seconds = 11.5f;

    /// <summary>Its leaves turn, then let go one by one.</summary>
    public const float AutumnFrom = 0.5f;
    public const float AutumnTo = 3f;
    public const float LeafFallFrom = 1.9f;
    public const float LeafFallTo = 6.6f;

    public const float EyesOutFrom = 4.5f;
    public const float EyesOutTo = 5.5f;

    public const float GrayFrom = 4.6f;
    public const float GrayTo = 7.2f;
    public const float GrayShare = 0.75f;
    public const float MossFrom = 5.8f;
    public const float MossTo = 8.6f;
    public const float DissolveFrom = 8.9f;
    public const float DissolveTo = 11.4f;

    /// <summary>How high over the ground the lying body reaches.</summary>
    public const float LyingTopBlocks = 2.4f;

    public static readonly Vector3 AutumnLinear = new(0.420f, 0.140f, 0.030f);
    public static readonly Vector3 GrayLinear = new(0.170f, 0.150f, 0.125f);
    public static readonly Vector3 EyeLinear = new(0.030f, 0.018f, 0.012f);

    /// <summary>The leaves that sail off it as they let go, and what it comes apart into.</summary>
    public const float LeavesPerSecond = 26f;
    public const float CrumbsPerSecond = 120f;
    /// <summary>Their colors, sRGB.</summary>
    public static readonly Vector3[] LeafColors = [new(0.80f, 0.42f, 0.13f), new(0.68f, 0.27f, 0.10f), new(0.86f, 0.62f, 0.20f)];
}
