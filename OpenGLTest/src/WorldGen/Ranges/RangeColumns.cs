namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// What the craggy and the trailed ranges leave in one chunk column, collected column by column as
/// <see cref="TerrainGenerator.Compute(int, int)"/> settles it: which columns stand on a range, which are hollowed under
/// their top, and where a trail's floor runs. Every array stays null until a column needs it.
/// </summary>
internal sealed class RangeColumns(int count)
{
    /// <summary>The columns on a range's body (<see cref="ColumnData.Craggy"/>).</summary>
    internal bool[]? OnRange { get; private set; }

    /// <summary>The columns whose rock is opened under their top (<see cref="CraggyHollows.Apply"/>).</summary>
    internal CraggyColumn[]? Hollowed { get; private set; }

    /// <summary>The trails' floors, or null.</summary>
    internal TrailRows? Trails { get; private set; }

    internal void Add(int index, in CraggyColumn range, bool waterfall)
    {
        if (range.Fade >= 1f) (OnRange ??= new bool[count])[index] = true;
        if (waterfall) return;
        if (range.Hollow) (Hollowed ??= new CraggyColumn[count])[index] = range;
        if (range.TrailFloor != TrailFloor.None)
            (Trails ??= new TrailRows(count)).Set(index, range.TrailRow, range.TrailFloor);
    }
}
