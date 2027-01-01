using VoxelEngine.Data;

namespace VoxelEngine.UI.Hud;

/// <summary>
/// One liquid bar's look (<see cref="LiquidBar"/>): the fill's dark body and lit color, and the breath its
/// brightness dips by (<paramref name="PulseDepth"/> of it, once a <paramref name="PulsePeriodSeconds"/>; a depth
/// of 0 holds it steady).
/// </summary>
public readonly record struct LiquidBarStyle(Rgba Deep, Rgba Bright, float PulseDepth, float PulsePeriodSeconds);
