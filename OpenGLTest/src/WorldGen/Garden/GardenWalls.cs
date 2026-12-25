using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>What a garden's walls are made of: earth with patches of stony earth and cobble, overgrown with stretches of
/// dense leaves, picked by the island noises so neighboring cells agree.</summary>
internal static class GardenWalls
{
    private const float StonyOver = 0.3f;
    private const float CobbleOver = 0.36f;
    private const float LeavesOver = 0.2f;

    /// <summary>The locked wall block at local (<paramref name="u"/>, <paramref name="v"/>), world row
    /// <paramref name="y"/>. Leaves only where <paramref name="leafy"/> allows them: the layer a room shows, never one a
    /// torch hangs on or one that lies in the hill.</summary>
    internal static ushort At(GardenSite site, int u, int y, int v, bool leafy)
    {
        if (leafy && Patch(site, u, y, v, 211f) > LeavesOver) return GardenPalette.Leaves;
        if (Patch(site, u, y, v, 947f) > CobbleOver) return GardenPalette.Cobble;
        return Patch(site, u, y, v, 1609f) > StonyOver ? GardenPalette.StonyEarth : GardenPalette.Earth;
    }

    /// <summary>A -1..1 noise over the garden's cells about ten blocks to a wave: a 2D one read along a skew, so it
    /// changes with the height too. Each <paramref name="offset"/> reads its own.</summary>
    internal static float Patch(GardenSite site, int u, int y, int v, float offset) => Noise(site, u, y, v, offset, 1f);

    /// <summary><see cref="Patch"/> at any point, its waves <paramref name="scale"/> times as close.</summary>
    internal static float Noise(GardenSite site, float u, float y, float v, float offset, float scale) =>
        SkyIslands.TopNoise.GetNoise(site.CenterX + offset + (u + y * 0.83f) * scale, site.CenterZ - offset + (v - y * 0.61f) * scale);
}
