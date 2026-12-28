namespace VoxelEngine.Content.Stations;

/// <summary>One thing a drying rack dries: an input hung up becomes its result after the seconds, one for one.</summary>
/// <param name="InputId">The item or block hung up fresh.</param>
/// <param name="ResultId">What it is once dry.</param>
/// <param name="Seconds">How long it hangs in the open until then.</param>
/// <param name="Fits">How many of it the rack holds.</param>
/// <param name="CatalystId">What has to be rubbed into each piece before it starts, 0 for nothing.</param>
/// <param name="CatalystCount">How many of <paramref name="CatalystId"/> one piece takes, 0 for none.</param>
public sealed record DryingRecipe(ushort InputId, ushort ResultId, float Seconds, int Fits, ushort CatalystId, byte CatalystCount);
