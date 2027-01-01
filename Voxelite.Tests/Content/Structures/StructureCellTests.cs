using VoxelEngine.Content.Structures;
using Xunit;

namespace VoxelEngine.Tests.Content.Structures;

/// <summary>
/// Templates, the tower and its ruin hand cells around as one packed int: the block and the state must come back out
/// exactly as they went in, and no written cell may read as "writes nothing".
/// </summary>
public sealed class StructureCellTests
{
    public static TheoryData<int, int> Extremes()
    {
        var data = new TheoryData<int, int>();
        foreach (var block in new[] { 0, 1, (int)ushort.MaxValue })
        foreach (var state in new[] { 0, 1, (int)byte.MaxValue })
            data.Add(block, state);
        return data;
    }

    [Theory]
    [MemberData(nameof(Extremes))]
    public void BlockAndStateRoundTripAtTheirExtremes(int block, int state)
    {
        var cell = StructureCell.Pack((ushort)block, (byte)state);

        Assert.Equal((ushort)block, StructureCell.BlockOf(cell));
        Assert.Equal((byte)state, StructureCell.StateOf(cell));
    }
}
