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

    /// <summary>What the columns in alpine dress wear (<see cref="ColumnData.Alpine"/>), or null.</summary>
    internal CraggySurface[]? Alpine { get; private set; }

    /// <summary>The columns whose rock is opened under their top (<see cref="CraggyHollows.Apply"/>).</summary>
    internal CraggyColumn[]? Hollowed { get; private set; }

    /// <summary>The columns on a ledge path or a trail, which a cliff prow leaves its headroom.</summary>
    internal bool[]? Paths { get; private set; }

    /// <summary>The trails' floors, or null.</summary>
    internal TrailRows? Trails { get; private set; }

    /// <summary>Marks a column whose rock belongs to a range: on its body, or in a prow grown out of it.</summary>
    internal void MarkOnRange(int index) => (OnRange ??= new bool[count])[index] = true;

    internal void Add(int index, in CraggyColumn range, bool waterfall)
    {
        if (range.Fade >= 1f) MarkOnRange(index);
        // A hollow keeps its opening, so nothing seals its rock
        if (range.Alpine && !range.Hollow) (Alpine ??= new CraggySurface[count])[index] = range.Surface;
        if (range.OnLedge || range.TrailFloor != TrailFloor.None) (Paths ??= new bool[count])[index] = true;
        if (waterfall) return;
        if (range.Hollow) (Hollowed ??= new CraggyColumn[count])[index] = range;
        if (range.TrailFloor != TrailFloor.None)
            (Trails ??= new TrailRows(count)).Set(index, range.TrailRow, range.TrailFloor);
    }
}
