using System;
using Silk.NET.OpenGL;
using VoxelEngine.Settings;

namespace VoxelEngine.Graphics;

/// <summary>
/// Reads the <see cref="HardwareInfo"/> the recommended preset is picked from: the GL renderer and vendor strings,
/// the dedicated memory (<see cref="GpuMemory"/>), the logical CPU count and the physical RAM the runtime sees.
/// The thin GL-side adapter; the classification itself is <see cref="PresetRecommender"/>. Render thread, once.
/// </summary>
internal static class HardwareProbe
{
    internal static HardwareInfo Read(GL gl) => new(
        gl.GetStringS(StringName.Renderer) ?? "",
        gl.GetStringS(StringName.Vendor) ?? "",
        GpuMemory.TotalMb(gl),
        Environment.ProcessorCount,
        GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024));
}
