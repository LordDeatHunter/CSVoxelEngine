using System;
using Silk.NET.OpenGL;

namespace VoxelEngine.Graphics;

/// <summary>
/// The GPU's dedicated memory, read once at startup through the vendor extensions core GL lacks:
/// <c>GL_NVX_gpu_memory_info</c> (NVIDIA, the total) or <c>GL_ATI_meminfo</c> (AMD, the free texture memory, the
/// nearest it offers). Null when neither is exposed (Intel, Mesa), which callers treat as "small".
/// </summary>
internal static class GpuMemory
{
    // GL_GPU_MEMORY_INFO_TOTAL_AVAILABLE_MEMORY_NVX and GL_TEXTURE_FREE_MEMORY_ATI, both in KB
    private const GLEnum NvxTotalAvailableKb = (GLEnum)0x9048;
    private const GLEnum AtiTextureFreeKb = (GLEnum)0x87FC;

    /// <summary>Dedicated memory in MB, or null when the driver does not say. Render thread only.</summary>
    internal static int? TotalMb(GL gl)
    {
        if (gl.IsExtensionPresent("GL_NVX_gpu_memory_info"))
            return gl.GetInteger(NvxTotalAvailableKb) / 1024;
        if (!gl.IsExtensionPresent("GL_ATI_meminfo")) return null;
        Span<int> free = stackalloc int[4];
        gl.GetInteger(AtiTextureFreeKb, free);
        return free[0] / 1024;
    }
}
