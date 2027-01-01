namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// One piece of a shrine's way: a square room (its middle column at (X, Z), its lowest open cell at Y, reaching
/// <see cref="Size"/> columns to each side) or a passage (its first column at (X, Z), <see cref="Size"/> columns long in
/// the direction (DX, DZ), climbing <see cref="Rise"/> blocks of stairs after <see cref="Lead"/> level columns). For a room
/// (DX, DZ) points to the side the way up leaves by, and (InX, InZ) to the side the way down does.
/// </summary>
internal readonly record struct ShrinePiece(
    ShrinePart Part, int X, int Y, int Z, int DX, int DZ, int Size, int Rise = 0, int Lead = 0, int InX = 0, int InZ = 0)
{
    /// <summary>Half the width of a passage inside its walls, and the open cells over its floor.</summary>
    internal const int HalfWidth = 1;
    internal const int Headroom = 4;

    internal bool IsPassage => Part == ShrinePart.Passage;

    /// <summary>The open cells over a room's floor.</summary>
    internal int Height => Part == ShrinePart.Landing ? Headroom + 1 : 6;

    /// <summary>Whether column <paramref name="i"/> of a passage is a step of its stairs.</summary>
    internal bool IsStep(int i) => i >= Lead && i < Lead + Rise;

    /// <summary>The cell a body stands in at the lower end of column <paramref name="i"/> of a passage: over its floor, or in
    /// the cell of its step.</summary>
    internal int LevelAt(int i) => Y + System.Math.Clamp(i - Lead, 0, Rise);

    /// <summary>The highest open cell of column <paramref name="i"/> of a passage.</summary>
    internal int TopAt(int i) => LevelAt(i) + (IsStep(i) ? Headroom : Headroom - 1);

    /// <summary>A passage's last column.</summary>
    internal (int X, int Z) End => (X + DX * (Size - 1), Z + DZ * (Size - 1));

    /// <summary>The frame of the piece: a passage's from its first column, a room's from its middle.</summary>
    internal ShrineFrame Frame => new(X, Y, Z, DX, DZ);

    /// <summary>The cells it fills, walls and all.</summary>
    internal ShrineBox Box => IsPassage
        ? Frame.Box(-HalfWidth - 1, -1, 0, HalfWidth + 1, Rise + Headroom, Size - 1)
        : new ShrineBox(X - Size - 1, Y - 1, Z - Size - 1, X + Size + 1, Y + Height, Z + Size + 1);
}
