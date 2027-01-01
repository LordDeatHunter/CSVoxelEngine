namespace VoxelEngine.Config;

/// <summary>Kiln tuning (a kiln's own numbers are its block's <c>kiln</c> object).</summary>
public static class KilnConfig
{
    /// <summary>How long a kiln's bake chamber takes over what a campfire cooks, as a share of the campfire's time, unless
    /// a file in <c>recipes/bake</c> says otherwise.</summary>
    public const float CampfireTimeShare = 5f / 6f;

    /// <summary>Milliliters of liquid fuel a hearth draws from its tank at a time.</summary>
    public const int LiquidSipMl = 10;
}
