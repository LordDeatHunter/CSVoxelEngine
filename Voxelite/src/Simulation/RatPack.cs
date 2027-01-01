namespace VoxelEngine.Simulation;

/// <summary>The rules of a rat pack's make-up (<c>WildlifeManager</c>'s cave turn), GL-free: which packs a plague rat
/// leads and how many rats come.</summary>
public static class RatPack
{
    /// <summary>Whether the pack spawning at cave depth <paramref name="tier"/> is led by a plague rat for
    /// <paramref name="roll"/> (uniform in [0, 1)): never above <see cref="WildlifeConfig.PlagueRatMinTier"/>, and
    /// <see cref="WildlifeConfig.PlagueRatChance"/> of the packs from there down.</summary>
    public static bool LedByPlague(int tier, float roll) =>
        tier >= WildlifeConfig.PlagueRatMinTier && roll < WildlifeConfig.PlagueRatChance;

    /// <summary>How many rats come, the leader counted: <see cref="WildlifeConfig.RatPackMin"/>..
    /// <see cref="WildlifeConfig.RatPackMax"/> by <paramref name="sizeRoll"/>, except that a plague rat comes alone
    /// for the lower half of <paramref name="aloneRoll"/> (both uniform in [0, 1)).</summary>
    public static int SizeOf(bool plagueLed, float sizeRoll, float aloneRoll)
    {
        if (plagueLed && aloneRoll < 0.5f) return 1;
        var span = WildlifeConfig.RatPackMax - WildlifeConfig.RatPackMin + 1;
        return WildlifeConfig.RatPackMin + System.Math.Min(span - 1, (int)(sizeRoll * span));
    }
}
