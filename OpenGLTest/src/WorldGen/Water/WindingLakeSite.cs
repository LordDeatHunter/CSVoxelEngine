namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The verdict of one winding-lake cell (<see cref="WindingLakes.SiteAt"/>): <c>default</c> (<see cref="Exists"/> false)
/// when the cell has no lake. An accepted lake is its <see cref="Main"/> reach and up to two side arms
/// (<see cref="Arm0"/>, <see cref="Arm1"/>, absent when <c>default</c>), its bowl <see cref="Depth"/> under the sea level
/// in the middle, the islet noise's <see cref="IsletThreshold"/> (lower: more islets), and <see cref="Reach"/>, the
/// farthest any column it changes lies from the main reach's center (water, flank and guard included).
/// </summary>
internal readonly record struct WindingLakeSite(
    bool Exists,
    float Depth,
    float IsletThreshold,
    float Reach,
    WindingLakeReach Main,
    WindingLakeReach Arm0,
    WindingLakeReach Arm1)
{
    /// <summary>Reach <paramref name="k"/> (0 = <see cref="Main"/>, 1 and 2 the arms); absent ones have
    /// <see cref="WindingLakeReach.Exists"/> false.</summary>
    internal WindingLakeReach ReachAt(int k) => k switch
    {
        0 => Main,
        1 => Arm0,
        _ => Arm1,
    };
}
