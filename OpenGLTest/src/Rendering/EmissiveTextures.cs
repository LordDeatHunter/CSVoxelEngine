using System.Collections.Generic;

namespace VoxelEngine.Rendering;

/// <summary>
/// Which textures glow: an item sprite or an entity skin (a texture a plain world-program draw binds on
/// unit 0) mapped to its emissive mask texture and strength. <see cref="RenderManager"/>'s
/// <c>SetDrawEmissive</c> looks the bound texture up here, so a draw site never says whether what it
/// draws glows. Whoever creates such a texture registers it next to the upload and forgets it before
/// deleting it. Render thread only, like every GL handle.
/// </summary>
internal static class EmissiveTextures
{
    private static readonly Dictionary<uint, (uint Mask, float Strength)> ByTexture = [];
    private static readonly HashSet<uint> HotTextures = [];

    /// <summary>Records that <paramref name="texture"/> glows through <paramref name="mask"/> (red
    /// channel, layer 0) at <paramref name="strength"/>.</summary>
    internal static void Register(uint texture, uint mask, float strength) => ByTexture[texture] = (mask, strength);

    /// <summary>Records that <paramref name="texture"/> is a hot metal piece's (<see cref="Content.HotMetals"/>), drawn with
    /// the shader's heat look.</summary>
    internal static void RegisterHot(uint texture) => HotTextures.Add(texture);

    /// <summary>Whether <paramref name="texture"/> is a hot metal piece's.</summary>
    internal static bool IsHot(uint texture) => HotTextures.Contains(texture);

    /// <summary>Forgets <paramref name="texture"/>, before it (and its mask) are deleted.</summary>
    internal static void Forget(uint texture)
    {
        ByTexture.Remove(texture);
        HotTextures.Remove(texture);
    }

    /// <summary>The mask and strength of <paramref name="texture"/>, false for a texture that does not glow.</summary>
    internal static bool TryGet(uint texture, out uint mask, out float strength)
    {
        if (ByTexture.TryGetValue(texture, out var entry))
        {
            (mask, strength) = entry;
            return true;
        }
        mask = 0;
        strength = 0f;
        return false;
    }
}
