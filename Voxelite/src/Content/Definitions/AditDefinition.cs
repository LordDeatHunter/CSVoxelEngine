namespace VoxelEngine.Content.Definitions;

/// <summary>
/// The JSON shape of a dungeon's <c>"adit"</c> (<see cref="DungeonDefinition.Adit"/>): a framed tunnel from the entry
/// room out to where a slope opens, instead of a rope shaft from a surface entrance.
/// </summary>
public sealed class AditDefinition
{
    /// <summary>The longest the tunnel may run past the entry room's wall before it must reach open air.</summary>
    public int? MaxLength { get; set; }

    /// <summary>The block lining the tunnel's floor, walls and roof.</summary>
    public string? Lining { get; set; }

    /// <summary>The beam block framing it every few cells: posts at the sides, a beam across the roof.</summary>
    public string? Beam { get; set; }

    /// <summary>Optional: a half block laid as a step every other cell, so the tunnel climbs one row each two cells toward
    /// the surface; omitted means a level tunnel.</summary>
    public string? Step { get; set; }

    /// <summary>The two-cell door at its mouth.</summary>
    public string? Door { get; set; }

    /// <summary>Optional: how many cells wide the passage is between its side walls (odd); omitted means 1.</summary>
    public int? Width { get; set; }

    /// <summary>Optional: how many cells high the passage is between its floor and roof; omitted means 3.</summary>
    public int? Height { get; set; }
}
