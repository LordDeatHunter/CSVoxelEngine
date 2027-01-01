using System.Numerics;

namespace VoxelEngine.Config;

/// <summary>How a campfire's burning stick chars and falls apart (<c>Simulation/CampfireManager</c>,
/// <c>Rendering/Actors/CharredStickPass</c>).</summary>
public static class CampfireConfig
{
    /// <summary>Seconds a burnt-out stick takes to crumble; its ash drops at the end.</summary>
    public const float CrumbleSeconds = 0.7f;

    /// <summary>The linear color of a stick burnt through, and how far it covers the bark (the rest keeps the grain).</summary>
    public static readonly Vector3 CharLinear = new(0.008f, 0.007f, 0.007f);
    public const float CharCover = 0.98f;

    /// <summary>Shapes the charring so that it looks even to the eye: the blend is linear light, whose first half hardly shows.</summary>
    public const float CharGamma = 2.2f;

    /// <summary>How far the char stands off the stick in the chunk mesh under it, in blocks.</summary>
    public const float CharSkin = 0.004f;

    // --- The crumble: the stick breaks into this many pieces, which let go one after another over the first share of it,
    // drop to the floor, tip and shrink to a crumb ---
    public const int CrumblePieces = 7;
    public const float CrumbleStagger = 0.4f;
    public const float CrumbleEndScale = 0.15f;
    public const float CrumbleTiltRadians = 0.9f;
    public const float CrumbleScatterBlocks = 0.09f;
}
