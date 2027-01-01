namespace VoxelEngine.Content.Blocks;

/// <summary>
/// A tree wood's tap holes (<c>wood.tapHole</c>): on a mature trunk some cells show a cut on one side, drawn with
/// <see cref="Tile"/>, and a sap extractor drains <see cref="MaterialId"/> from it (<c>Simulation.Tapping</c>). Where the
/// holes sit is a pure function of the cell and its wood state (<c>Simulation.Tapping.TapHoles</c>).
/// </summary>
public sealed class TapHoleProfile
{
    /// <summary>The atlas tile name of the tapped bark, resolved into <see cref="Tile"/> once the atlas exists.</summary>
    public required string TileName { get; init; }

    /// <summary>The tapped bark's atlas slice; 0 until the models bake.</summary>
    public ushort Tile { get; internal set; }

    /// <summary>The thinnest trunk cell (a <c>WoodState</c> thickness code) that may carry a hole: younger, thinner wood
    /// has none, and a trunk that thickens past it gains its holes as it grows.</summary>
    public required int MinThickness { get; init; }

    /// <summary>The share of the trunk cells thick enough that carry a hole (a position hash, 0..1).</summary>
    public required float Chance { get; init; }

    /// <summary>Milliliters a full hole holds.</summary>
    public required int CapacityMl { get; init; }

    /// <summary>World seconds an emptied hole takes to fill again.</summary>
    public required float RefillSeconds { get; init; }

    /// <summary>The liquid's molten material name, resolved into <see cref="MaterialId"/> once the materials load.</summary>
    public required string LiquidName { get; init; }

    /// <summary>The liquid the hole gives (a cold molten material); 0 until resolved.</summary>
    public byte MaterialId { get; internal set; }

    /// <summary>Milliliters a hole fills again per world second.</summary>
    public float RefillMlPerSecond => CapacityMl / RefillSeconds;
}
