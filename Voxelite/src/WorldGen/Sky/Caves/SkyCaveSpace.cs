namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// The air of a cave in one column: the row of the floor's highest cell and of the ceiling's lowest, <see cref="None"/>
/// where the column has none (over a hole in the belly, under one in the roof, past the lip of a mouth).
/// </summary>
internal readonly record struct SkyCaveSpace(short Floor, short Ceiling)
{
    internal const short None = short.MinValue;

    internal bool HasFloor => Floor != None;
    internal bool HasCeiling => Ceiling != None;
}
