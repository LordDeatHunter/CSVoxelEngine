using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The one place that names the pod of the hanging groves: the lantern pod, or the amber bellflower while the content holds
/// no such block. Either hangs from the solid cell over it and needs no state.
/// </summary>
internal static class GrovePods
{
    private const string Pod = "hanging_lantern_pod";

    /// <summary>The block a grove hangs from its boughs and ledges.</summary>
    internal static readonly ushort Block =
        ContentRegistry.TryResolveBlock(Pod, out var id) ? id : ContentRegistry.RequireBlock("amber_bellflower").Id;
}
