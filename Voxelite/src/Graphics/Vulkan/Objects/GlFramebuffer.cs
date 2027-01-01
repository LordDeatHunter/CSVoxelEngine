using Silk.NET.Vulkan;
using Sampler = Silk.NET.Vulkan.Sampler;

namespace VoxelEngine.Graphics.Vulkan.Objects;

/// <summary>One GL framebuffer object: its attachments and which color ones are drawn into.</summary>
internal sealed class GlFramebuffer
{
    internal const int MaxColors = 2;

    internal readonly GlTexture?[] Colors = new GlTexture?[MaxColors];
    internal readonly int[] ColorLevels = new int[MaxColors];
    internal readonly bool[] Drawn = [true, false];
    internal GlTexture? Depth;

    /// <summary>Clears asked for while no pass was open, done by the next pass's load.</summary>
    internal readonly ClearColorValue?[] PendingColor = new ClearColorValue?[MaxColors];
    internal float? PendingDepth;

    internal bool HasPending => PendingDepth != null || PendingColor[0] != null || PendingColor[1] != null;

    internal (uint Width, uint Height) Size
    {
        get
        {
            for (var i = 0; i < MaxColors; i++)
                if (Colors[i]?.Image is { } color) return color.SizeOf(ColorLevels[i]);
            return Depth?.Image is { } depth ? (depth.Width, depth.Height) : (0, 0);
        }
    }

    internal bool Holds(GlTexture texture) => Holds(texture.Image);

    /// <summary>Whether <paramref name="image"/> is one of its attachments.</summary>
    internal bool Holds(VulkanImage? image) =>
        image != null && (Colors[0]?.Image == image || Colors[1]?.Image == image || Depth?.Image == image);
}
