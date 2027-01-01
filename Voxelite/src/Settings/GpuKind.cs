namespace VoxelEngine.Settings;

/// <summary>What kind of GPU a <see cref="HardwareInfo"/> names (<see cref="PresetRecommender.KindOf"/>).</summary>
public enum GpuKind
{
    /// <summary>Neither a known vendor's product line nor a software renderer.</summary>
    Unknown,
    /// <summary>A software or virtual-machine renderer (llvmpipe, Microsoft Basic Render, VMware SVGA).</summary>
    Software,
    /// <summary>A GPU sharing system memory: Intel UHD/Iris/Arc Graphics, an AMD APU's Radeon Graphics.</summary>
    Integrated,
    /// <summary>A discrete card: NVIDIA, AMD Radeon RX/Pro, Intel Arc A/B.</summary>
    Dedicated,
}
