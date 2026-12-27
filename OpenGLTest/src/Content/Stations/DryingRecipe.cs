namespace VoxelEngine.Content.Stations;

/// <summary>One thing a drying rack dries: an input hung on a peg becomes its result after the seconds, one for one.</summary>
/// <param name="InputId">The item hung up fresh.</param>
/// <param name="ResultId">What it is once dry.</param>
/// <param name="Seconds">How long it hangs in the open until then.</param>
public sealed record DryingRecipe(ushort InputId, ushort ResultId, float Seconds);
