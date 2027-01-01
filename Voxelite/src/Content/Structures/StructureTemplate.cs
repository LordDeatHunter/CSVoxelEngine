using VoxelEngine.WorldGen;

namespace VoxelEngine.Content.Structures;

/// <summary>
/// One compiled structure template: a square footprint, a height and the four quarter turns of its cells, built once at load.
/// A cell is <see cref="StructureCell.None"/> (write nothing) or a <see cref="StructureCell"/> packing a block and its state;
/// the index is <c>(y * size + z) * size + x</c>.
/// </summary>
public sealed class StructureTemplate
{
    private readonly int[][] _turns;

    internal StructureTemplate(string name, StructureKind kind, bool satellite, float weight, int size, int height,
        int groundLayer, Biome[]? biomes, int[] cells, bool[] facingCells, RoomSpec? room = null, HomeSpec? home = null,
        int? maxStep = null)
    {
        Name = name;
        MaxStep = maxStep;
        Room = room;
        Home = home;
        Kind = kind;
        Satellite = satellite;
        Weight = weight;
        Size = size;
        Height = height;
        GroundLayer = groundLayer;
        Biomes = biomes;
        _turns = new int[4][];
        _turns[0] = cells;
        var current = cells;
        var facing = facingCells;
        for (var t = 1; t < 4; t++)
        {
            current = Turn(current, facing, size, height);
            facing = TurnFlags(facing, size, height);
            _turns[t] = current;
        }
    }

    /// <summary>The template's file name.</summary>
    public string Name { get; }

    /// <summary>Which placement stamps it.</summary>
    public StructureKind Kind { get; }

    /// <summary>Whether it is a waystone satellite, stamped beside a ruin of its kind and never picked as a ruin.</summary>
    public bool Satellite { get; }

    /// <summary>Half the footprint edge: the farthest a cell lies from the center column.</summary>
    public int Half => Size / 2;

    /// <summary>Relative pick weight among the templates of its kind and role (ruin or satellite).</summary>
    public float Weight { get; }

    /// <summary>Edge length of the square footprint in cells.</summary>
    public int Size { get; }

    /// <summary>Layers high.</summary>
    public int Height { get; }

    /// <summary>The layer standing on the anchor's floor level.</summary>
    public int GroundLayer { get; }

    /// <summary>The surface biomes it may stand in, or null for every one.</summary>
    public Biome[]? Biomes { get; }

    /// <summary>Surface only: the rougher ground step it allows, sitting on its footprint's lowest column, or null for
    /// the shared level rule (<see cref="WorldFeatureConfig.RuinSurfaceMaxStep"/>, anchored at the center).</summary>
    public int? MaxStep { get; }

    /// <summary>Its set, doors and stairs when it is a <see cref="StructureKind.Room"/>, else null.</summary>
    public RoomSpec? Room { get; }

    /// <summary>Its foot and way in when it is a <see cref="StructureKind.SkyHome"/>, else null.</summary>
    public HomeSpec? Home { get; }

    /// <summary>The cell at (x, y, z) after <paramref name="turns"/> clockwise quarter turns: <see cref="StructureCell.None"/>
    /// or a packed <see cref="StructureCell"/>.</summary>
    public int CellAt(int turns, int x, int y, int z) => _turns[turns & 3][(y * Size + z) * Size + x];

    // A clockwise quarter turn seen from above: (x, z) goes to (size - 1 - z, x), and a cell's state turns with it
    private static int[] Turn(int[] cells, bool[] facing, int size, int height)
    {
        var result = new int[cells.Length];
        for (var y = 0; y < height; y++)
        for (var z = 0; z < size; z++)
        for (var x = 0; x < size; x++)
        {
            var from = (y * size + z) * size + x;
            result[(y * size + x) * size + (size - 1 - z)] = StructureTurn.Turned(cells[from], facing[from]);
        }
        return result;
    }

    private static bool[] TurnFlags(bool[] flags, int size, int height)
    {
        var result = new bool[flags.Length];
        for (var y = 0; y < height; y++)
        for (var z = 0; z < size; z++)
        for (var x = 0; x < size; x++)
            result[(y * size + x) * size + (size - 1 - z)] = flags[(y * size + z) * size + x];
        return result;
    }
}
