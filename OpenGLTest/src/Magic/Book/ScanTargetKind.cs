namespace VoxelEngine.Magic.Book;

/// <summary>What kind of thing a scan names (the wire sends it as a byte).</summary>
public enum ScanTargetKind : byte
{
    /// <summary>The block, plant or fluid in a cell the holder looks at.</summary>
    Block = 0,
    /// <summary>The mob the holder looks at.</summary>
    Mob = 1,
    /// <summary>A moment the holder stands in or looks at (<see cref="Moments"/>).</summary>
    Moment = 2,
    /// <summary>An item of the holder's inventory, studied through the book's menu; it is kept.</summary>
    Item = 3,
}
