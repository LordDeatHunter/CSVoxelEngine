using System;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>A Vulkan call that failed, or a machine that lacks what the backend needs.</summary>
internal sealed class VulkanException(string message) : Exception(message)
{
    /// <summary>Throws unless <paramref name="result"/> is a success code.</summary>
    internal static void Check(Result result, string call)
    {
        if (result < Result.Success) throw new VulkanException($"{call} failed: {result}");
    }
}
