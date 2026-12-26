namespace VoxelEngine.Content.Definitions;

/// <summary>
/// The JSON shape of <c>data/dungeons/&lt;name&gt;.json</c>: a buried room-set dungeon reached down a rope shaft from a
/// surface entrance, or through a tunnel out to a slope (<see cref="Adit"/>); <c>Content.Dungeons.DungeonLoader</c>
/// compiles it to a <c>DungeonSpec</c>.
/// </summary>
public sealed class DungeonDefinition
{
    /// <summary>The room set its rooms come from (<c>"kind": "room"</c> templates naming it).</summary>
    public string? Set { get; set; }

    /// <summary>Optional: a room of the set always laid first, at the bottom floor's center (the relic chamber).</summary>
    public string? Heart { get; set; }

    /// <summary>Shaft access: the <c>"kind": "entrance"</c> template stood on the ground over the shaft.</summary>
    public string? Entrance { get; set; }

    /// <summary>Log2 of the hashed cell edge in blocks; each cell rolls <see cref="Chance"/> for one dungeon.</summary>
    public int? CellShift { get; set; }

    /// <summary>The share of cells holding a dungeon, before the site rules refuse some.</summary>
    public float? Chance { get; set; }

    /// <summary>Optional: the surface biome names its entrance may stand in; omitted means every land biome.</summary>
    public string[]? Biomes { get; set; }

    /// <summary>The fewest and most floors, <c>[min, max]</c>.</summary>
    public int[]? Floors { get; set; }

    /// <summary>The most rooms per floor, bottom floor first; the last entry repeats for higher floors.</summary>
    public int[]? MaxRooms { get; set; }

    /// <summary>How far any room may reach from the layout's center, in columns on each axis.</summary>
    public int? MaxExtent { get; set; }

    /// <summary>The fewest and most rows of ground over the top floor's ceiling at the shaft, <c>[min, max]</c>.</summary>
    public int[]? Cover { get; set; }

    /// <summary>Shaft access: the block lining the shaft.</summary>
    public string? ShaftWall { get; set; }

    /// <summary>Shaft access: the climbable block hanging down the shaft.</summary>
    public string? ShaftRope { get; set; }

    /// <summary>Optional, shaft access: the share (0..1) of the abandoned outposts this kind's shaft also drops into from
    /// the surface (<c>OutpostShafts</c>); omitted means none.</summary>
    public float? LinkOutposts { get; set; }

    /// <summary>Optional: the map icon (<c>assets/textures/ui/map/&lt;mapIcon&gt;.png</c>) a player's map marks it with once
    /// they come near it; only a dungeon to be conquered (one with sleepers or a boss) names one. Omitted: never marked.</summary>
    public string? MapIcon { get; set; }

    /// <summary>The name its map pin shows under the pointer (required with <see cref="MapIcon"/>).</summary>
    public string? MapLabel { get; set; }

    /// <summary>Optional: how the HUD's dungeon strip shows it to a player inside; omitted, it shows none.</summary>
    public DungeonBannerDefinition? Banner { get; set; }

    /// <summary>Adit access instead of a shaft: a tunnel out to a slope (then entrance and the shaft blocks are unused).</summary>
    public AditDefinition? Adit { get; set; }
}
