namespace VoxelEngine.Content.Fossils;

/// <summary>One file of <c>data/fossils</c>: a dinosaur whose bones are found in the rock and put together on a museum
/// pedestal. Every field is required.</summary>
public sealed class FossilDefinition
{
    /// <summary>What a save calls this dinosaur, 1..127: never changed and never given to another.</summary>
    public byte SaveId { get; set; }

    /// <summary>What the pedestal's plate says it is.</summary>
    public string? Name { get; set; }

    /// <summary>The one pedestal it fits, <c>"block/small_pedestal"</c>.</summary>
    public string? Pedestal { get; set; }

    /// <summary>Its skeleton in <c>models/entity</c>: one group for each part, named as the part's item without its
    /// <c>item/</c>, facing north with its feet at height 0.</summary>
    public string? Model { get; set; }

    /// <summary>Where the skeleton's origin stands in the pedestal's volume, in cells, and how many degrees it is turned
    /// there.</summary>
    public float[]? At { get; set; }

    /// <inheritdoc cref="At"/>
    public float Yaw { get; set; }

    /// <summary>The items it is made of, at most 14. A save counts them by their place here, so a new one goes last.</summary>
    public string[]? Parts { get; set; }
}
