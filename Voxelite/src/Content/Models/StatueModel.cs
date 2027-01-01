using System;
using System.IO;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Models;

/// <summary>
/// The stone figure of the Lost Garden's statues (<c>models/entity/garden_statue.bbmodel</c>, the one a woken statue walks in),
/// on the player's bones: a figure of 1.8 blocks with its soles at the origin, facing -z, whose head turns about the neck
/// (<see cref="WorldGen.Garden.Statues.StatueBody"/>). Loaded with the content; GL-free.
/// </summary>
public static class StatueModel
{
    // The crack lines drawn over the skin: how many, how long, and how dark they leave a pixel
    private const int Cracks = 46;
    private const int CrackPixels = 11;
    private const float CrackShade = 0.42f;

    private static PlayerRig? _figure;

    /// <summary>Whether the figure is loaded (a headless test may load content without it).</summary>
    public static bool IsLoaded => _figure != null;

    /// <summary>The figure's rig, with its skin.</summary>
    public static PlayerRig Figure => _figure ?? throw new InvalidOperationException("The statue's model is not loaded.");

    internal static void Load(string assetsRoot) =>
        _figure = PlayerRig.FromBbmodel(BbmodelLoader.Load(Path.Combine(assetsRoot, "models", "entity", "garden_statue.bbmodel"), []));

    internal static void Reset() => _figure = null;

    /// <summary>The figure's skin with cracks run through it, as it looks just before it breaks: the same every time.</summary>
    internal static byte[] CrackedSkin(PlayerRig figure)
    {
        var pixels = (byte[])figure.TexturePixels.Clone();
        var rng = new WorldGen.SplitMix64((ulong)Cracks);
        for (var crack = 0; crack < Cracks; crack++)
        {
            var x = rng.NextInt(figure.TextureWidth);
            var y = rng.NextInt(figure.TextureHeight);
            // Mostly down, wandering a pixel aside now and then
            var aside = rng.NextInt(2) * 2 - 1;
            for (var i = 0; i < CrackPixels && x >= 0 && x < figure.TextureWidth && y < figure.TextureHeight; i++)
            {
                Darken(pixels, (y * figure.TextureWidth + x) * 4);
                if (rng.NextInt(5) < 2) x += aside;
                else y++;
            }
        }
        return pixels;
    }

    private static void Darken(byte[] pixels, int at)
    {
        for (var channel = 0; channel < 3; channel++)
            pixels[at + channel] = (byte)(pixels[at + channel] * CrackShade);
    }
}
