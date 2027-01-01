namespace VoxelEngine.Settings;

/// <summary>
/// What the recommended preset is picked from (<see cref="PresetRecommender"/>): the GPU's GL renderer and vendor
/// strings, its dedicated memory where a vendor extension reports it, the logical CPU count and the system RAM.
/// Read once at startup by <c>VoxelEngine.Graphics.HardwareProbe</c>; plain data, so the classification is testable.
/// </summary>
/// <param name="Renderer">GL_RENDERER, e.g. "NVIDIA GeForce RTX 3060/PCIe/SSE2".</param>
/// <param name="Vendor">GL_VENDOR, e.g. "NVIDIA Corporation".</param>
/// <param name="VramMb">Dedicated video memory in MB, or null when the driver does not say.</param>
/// <param name="CpuCores">Logical processors, 0 when unknown.</param>
/// <param name="RamMb">System memory in MB, 0 when unknown.</param>
public readonly record struct HardwareInfo(string Renderer, string Vendor, int? VramMb, int CpuCores, long RamMb)
{
    /// <summary>Nothing known: what a run without a GL context (a test, a headless tool) classifies.</summary>
    public static HardwareInfo Unknown => new("", "", null, 0, 0);

    /// <summary>One log line: the GPU, its memory and kind, the cores and the RAM.</summary>
    public override string ToString() =>
        $"{Renderer} ({Vendor}, {PresetRecommender.KindOf(this)}, {(VramMb is { } vram ? $"{vram} MB" : "memory unknown")}) | "
        + $"{CpuCores} cores | {RamMb / 1024.0:0.#} GB RAM";
}
