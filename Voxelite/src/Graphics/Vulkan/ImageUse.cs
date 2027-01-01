
namespace VoxelEngine.Graphics.Vulkan;

/// <summary>What an image level is used for; each use has one layout and one set of stages (<see cref="ImageBarriers"/>).</summary>
internal enum ImageUse : byte
{
    Undefined,
    /// <summary>Sampled by any shader stage.</summary>
    Sampled,
    /// <summary>Read or written by a compute shader.</summary>
    Storage,
    Color,
    Depth,
    /// <summary>Drawn into and sampled by the same draws.</summary>
    ColorFeedback,
    DepthFeedback,
    CopySource,
    CopyTarget,
}
