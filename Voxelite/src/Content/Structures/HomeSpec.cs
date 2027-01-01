namespace VoxelEngine.Content.Structures;

/// <summary>
/// What a <see cref="StructureKind.SkyHome"/> template tells the ground it stands on: the column a path to it begins at, right
/// outside its way in (<see cref="Entrance"/>, null for a building without one), and the block the world builds down to
/// the land under every solid cell of <see cref="FootLayer"/>.
/// </summary>
public sealed class HomeSpec
{
    private readonly (int X, int Z)[]? _entrance;

    internal HomeSpec(int size, (int X, int Z)? entrance, ushort foot, int footLayer)
    {
        Foot = foot;
        FootLayer = footLayer;
        if (entrance is not { } at) return;
        _entrance = new (int X, int Z)[4];
        for (var t = 0; t < 4; t++)
        {
            _entrance[t] = at;
            at = (size - 1 - at.Z, at.X);
        }
    }

    /// <summary>The block of the building's foot.</summary>
    public ushort Foot { get; }

    /// <summary>The layer the foot is built under.</summary>
    public int FootLayer { get; }

    /// <summary>The column a path to the building begins at after <paramref name="turns"/> clockwise quarter turns, in the
    /// template's own columns and at most one outside them; its walking surface is the layer under the ground layer.</summary>
    public (int X, int Z)? Entrance(int turns) => _entrance?[turns & 3];
}
