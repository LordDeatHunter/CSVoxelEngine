namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>
/// Where a column lies against a lake's shore forms (<see cref="ShoreForms.Sample"/>). <see cref="Land"/> and
/// <see cref="Water"/> are the blocks to the nearest land or water form's edge, negative inside it and
/// <see cref="float.MaxValue"/> out of reach. On a land form <see cref="Rise"/> is the ground's height over the bank and
/// <see cref="Slope"/> how steeply it climbs there; beside one <see cref="Apron"/> is the most water that may stand over
/// the bed. <see cref="Meadow"/> is 1 at the root of a low form, easing to 0 round it.
/// </summary>
internal struct ShoreSample
{
    internal float Land;
    internal float Water;
    internal float Rise;
    internal float Slope;
    internal float Apron;
    internal float Meadow;

    /// <summary>The column of a lake without forms.</summary>
    internal static readonly ShoreSample None = new()
        { Land = float.MaxValue, Water = float.MaxValue, Apron = float.MaxValue };
}
