namespace VoxelEngine.Config;

/// <summary>Tuning of the dinosaurs' bones in the rock (<see cref="WorldGen.Fossils.FossilSites"/>).</summary>
public static class FossilConfig
{
    /// <summary>One find at most to a square of columns of this side in the underground jungle, and how likely one.</summary>
    public const int JungleCell = 44;
    public const float JungleChance = 0.62f;
    /// <summary>The share of them that look out of a wall, and how many columns a square tries before it stays without.</summary>
    public const float WallShare = 0.45f;
    public const int JungleTries = 14;
    /// <summary>The free cells a find wants over the ground it lies in.</summary>
    public const int Headroom = 6;

    /// <summary>The chance a tar pit of the underground jungle has a small one at its edge.</summary>
    public const float TarChance = 0.3f;

    /// <summary>The chance a rock formation of the desert has a skull in its foot, how many of its sides are tried, and how
    /// high over the ground the steps of its foot are climbed on the way to a wall.</summary>
    public const float DesertChance = 0.6f;
    public const int DesertTries = 4;
    public const int DesertClimb = 8;

    /// <summary>How often a find is each dinosaur's; what is left over is a T-rex's.</summary>
    public const float RaptorShare = 0.36f;
    public const float PterodactylShare = 0.28f;
    public const float TriceratopsShare = 0.24f;
}
