using System;
using System.Runtime.InteropServices;
using Silk.NET.Core.Loader;
using Silk.NET.GLFW;

namespace VoxelEngine.Platform;

/// <summary>
/// Finds the Vulkan loader on a Mac. macOS ships none, and an installed one lies where neither Silk
/// nor GLFW looks. Both must use the same library: a surface GLFW makes belongs to the instance Silk made.
/// </summary>
internal static unsafe class MacVulkanLoader
{
    private const string Library = "libvulkan.1.dylib";

    // The bare name first: it follows DYLD_LIBRARY_PATH, so a chosen loader wins over an installed one
    private static readonly string[] Places = [Library, $"/opt/homebrew/lib/{Library}", $"/usr/local/lib/{Library}"];

    /// <summary>Points Silk and GLFW at the first loader found; false when there is none. Call before anything uses either.</summary>
    internal static bool Use()
    {
        foreach (var place in Places)
        {
            if (!NativeLibrary.TryLoad(place, out var library)
                || !NativeLibrary.TryGetExport(library, "vkGetInstanceProcAddr", out var getProcAddress)) continue;
            if (PathResolver.Default is DefaultPathResolver paths)
                paths.Resolvers.Insert(0, name => name is "libvulkan.dylib" or "libMoltenVK.dylib" ? [place] : []);
            var glfw = GlfwProvider.UninitializedGLFW.Value;
            if (glfw.Context.TryGetProcAddress("glfwInitVulkanLoader", out var init))
                ((delegate* unmanaged[Cdecl]<nint, void>)init)(getProcAddress);
            return true;
        }
        return false;
    }
}
