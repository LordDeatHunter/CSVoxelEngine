using System;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The sky's storeys: the first band (storey 0, <see cref="WorldGenerationConfig.SkyIslandBottomY"/>..
/// <see cref="SkyIslandConfig.FirstStoreyTopY"/>), which is the whole sky as it was before the storeys and keeps its
/// islands exactly, and <see cref="SkyIslandConfig.UpperStoreys"/> storeys over it, each
/// <see cref="SkyIslandConfig.UpperStoreyHeight"/> tall and starting <see cref="SkyIslandConfig.UpperStoreyStep"/> over
/// the one below, so neighboring upper storeys overlap by half and every height between the first band and the sky's
/// top lies in one or two of them. Each storey rolls its own islands with its own hash salts (<see cref="SkyIslands"/>);
/// the landmasses come in two sets, the first band's and the high ones spread over every upper storey
/// (<see cref="SkyLandmasses"/>). Only a Dynamic world builds the upper storeys, so a Legacy world's sky stays the
/// first band alone. Pure arithmetic, GL-free.
/// </summary>
public static class SkyStoreys
{
    /// <summary>Every storey there can be, the first band included.</summary>
    public const int Count = 1 + SkyIslandConfig.UpperStoreys;

    /// <summary>Every island layer of every storey together: what <see cref="SkyIslands.MaxIslandsPerBox"/> counts.</summary>
    public const int TotalLayers = SkyIslandConfig.IslandLayers + SkyIslandConfig.IslandCrumbLayers
                                   + SkyIslandConfig.LowUpperIslandLayers
                                   + (SkyIslandConfig.UpperStoreys - 1) * SkyIslandConfig.UpperIslandLayers
                                   + SkyIslandConfig.UpperStoreys * SkyIslandConfig.UpperCrumbLayers;

    /// <summary>The landmass set of the first band.</summary>
    public const int FirstLandmasses = 0;

    /// <summary>The landmass set of the high landmasses over the first band.</summary>
    public const int HighLandmasses = 1;

    /// <summary>How many storeys this world builds: all of them in a Dynamic world, the first band alone in a Legacy one.</summary>
    public static int Live => WorldSeed.Profile == WorldGenProfile.Dynamic ? Count : 1;

    /// <summary>The lowest cell an island of <paramref name="storey"/> may occupy.</summary>
    public static int Bottom(int storey) => storey == 0
        ? WorldGenerationConfig.SkyIslandBottomY
        : SkyIslandConfig.UpperStoreyBottomY + (storey - 1) * SkyIslandConfig.UpperStoreyStep;

    /// <summary>The highest cell an island of <paramref name="storey"/> may occupy.</summary>
    public static int Top(int storey) => storey == 0
        ? SkyIslandConfig.FirstStoreyTopY
        : Bottom(storey) + SkyIslandConfig.UpperStoreyHeight - 1;

    /// <summary>The ordinary island layers of <paramref name="storey"/>.</summary>
    public static int OrdinaryLayers(int storey) => storey switch
    {
        0 => SkyIslandConfig.IslandLayers,
        1 => SkyIslandConfig.LowUpperIslandLayers,
        _ => SkyIslandConfig.UpperIslandLayers,
    };

    /// <summary>Every island layer of <paramref name="storey"/>: its ordinary ones, then its crumb layers.</summary>
    public static int Layers(int storey) =>
        OrdinaryLayers(storey) + (storey == 0 ? SkyIslandConfig.IslandCrumbLayers : SkyIslandConfig.UpperCrumbLayers);

    /// <summary>Whether the bands of storeys <paramref name="a"/> and <paramref name="b"/> share a height.</summary>
    public static bool Overlap(int a, int b) => Bottom(a) <= Top(b) && Bottom(b) <= Top(a);

    /// <summary>The landmass set whose land the islands of <paramref name="storey"/> keep clear of and gather round.</summary>
    public static int LandmassSetOf(int storey) => storey == 0 ? FirstLandmasses : HighLandmasses;

    /// <summary>The lowest cell a landmass of <paramref name="set"/> may occupy.</summary>
    public static int LandmassBottom(int set) => set == FirstLandmasses ? Bottom(0) : SkyIslandConfig.UpperStoreyBottomY;

    /// <summary>The highest cell a landmass of <paramref name="set"/> may occupy.</summary>
    public static int LandmassTop(int set) => set == FirstLandmasses ? Top(0) : WorldGenerationConfig.SkyIslandTopY;

    /// <summary>
    /// The storey a height belongs to: the first band up to its top, above it the upper storey whose band's middle lies
    /// nearest. What a body at that height sees as its storey (the landmass round it for the sky mobs' zones).
    /// </summary>
    public static int OfHeight(float y)
    {
        if (y <= SkyIslandConfig.FirstStoreyTopY) return 0;
        var fromFirstMiddle = y - SkyIslandConfig.UpperStoreyBottomY - SkyIslandConfig.UpperStoreyHeight * 0.5f;
        var storey = 1 + (int)MathF.Round(fromFirstMiddle / SkyIslandConfig.UpperStoreyStep);
        return Math.Clamp(storey, 1, SkyIslandConfig.UpperStoreys);
    }
}
