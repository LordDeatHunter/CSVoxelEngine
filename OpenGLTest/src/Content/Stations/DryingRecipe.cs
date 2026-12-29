namespace VoxelEngine.Content.Stations;

/// <summary>One thing drying racks dry (<c>recipes/dry/&lt;name&gt;.json</c>): an input hung up becomes its result after the
/// seconds, one for one. Every rack that can bear its weight takes it.</summary>
/// <param name="InputId">The item or block hung up fresh.</param>
/// <param name="ResultId">What it is once dry.</param>
/// <param name="Seconds">How long it hangs in the open until then.</param>
/// <param name="Weight">How much of a rack's <see cref="DryingProfile.Capacity"/> one piece takes up.</param>
/// <param name="CatalystId">What has to be rubbed into each piece before it starts, 0 for nothing.</param>
/// <param name="CatalystCount">How many of <paramref name="CatalystId"/> one piece takes, 0 for none.</param>
public sealed record DryingRecipe(ushort InputId, ushort ResultId, float Seconds, int Weight, ushort CatalystId, byte CatalystCount);
