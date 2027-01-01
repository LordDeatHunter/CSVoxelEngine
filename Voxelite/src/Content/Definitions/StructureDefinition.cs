using System.Collections.Generic;
using System.Text.Json;

namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/structures/&lt;name&gt;.json</c>: a hand-authored template the ruin (or waystone) placements stamp.
/// Layers run bottom to top, each an array of rows (north to south), each row a string of palette keys (west to east):
/// a space writes nothing, <c>.</c> writes air.</summary>
public sealed class StructureDefinition
{
    /// <summary><c>surface</c>, <c>underground</c>, <c>hell</c> or <c>sky</c>: which placement stamps it.</summary>
    public string? Kind { get; set; }

    /// <summary>Relative pick weight among the templates of its kind (default 1).</summary>
    public float? Weight { get; set; }

    /// <summary>True for a waystone satellite (stamped a short walk from a ruin of its kind, never picked as a ruin); it must
    /// hold exactly one waystone block, and a ruin template none.</summary>
    public bool? Satellite { get; set; }

    /// <summary>Surface only: the biome names it may stand in; omitted means every land biome.</summary>
    public string[]? Biomes { get; set; }

    /// <summary>Surface only: the largest ground step its footprint may span, when rougher ground than
    /// <c>WorldFeatureConfig.RuinSurfaceMaxStep</c> suits it (a half-buried fossil); it then sits on the footprint's
    /// lowest column, so higher ground buries part of it and none of it hangs in the air.</summary>
    public int? MaxStep { get; set; }

    /// <summary>Index of the layer whose cells sit on the anchor's floor level (default 0): the layers under it are dug in.</summary>
    public int? GroundLayer { get; set; }

    /// <summary>Palette key to a block name, or to an object <c>{"block": name, "facing": north|south|west|east}</c> or
    /// <c>{"block": name, "stage": n}</c>; one cell of a multiblock is
    /// <c>{"block": anchor, "facing": side its opening looks to, "cell": [x, y, z]}</c>, the cell counted from its lowest corner.</summary>
    public Dictionary<string, JsonElement>? Palette { get; set; }

    /// <summary>The layers, bottom first.</summary>
    public string[][]? Layers { get; set; }

    /// <summary>Sky home only: <c>[x, z]</c>, the column its path begins at, right outside its way in on the south side;
    /// omitted for a building without a path.</summary>
    public int[]? Entrance { get; set; }

    /// <summary>Sky home only: the block built down to the land under every solid cell of <see cref="FootLayer"/>.</summary>
    public string? Foot { get; set; }

    /// <summary>Sky home only: the layer its foot is built under (default 0, the lowest).</summary>
    public int? FootLayer { get; set; }

    /// <summary>Room only: the room set it belongs to (a layout joins rooms of one set).</summary>
    public string? Set { get; set; }

    /// <summary>Room only: its doors, each a cell on the wall line (never a corner) given as a side and an offset along
    /// it from the west (north and south walls) or north (west and east walls) end.</summary>
    public RoomDoorDefinition[]? Doors { get; set; }

    /// <summary>Room only: how many wall cells a door opens, centered on its offset (odd); omitted means 1. Every room of a
    /// set shares it.</summary>
    public int? DoorWidth { get; set; }

    /// <summary>Room only: how many cells over the floor a door opens; omitted means 2. Every room of a set shares it.</summary>
    public int? DoorHeight { get; set; }

    /// <summary>Room only: <c>[[x, z], ...]</c>, the inner cells whose ceiling opens to a room above (its stairs climb
    /// through them; a higher floor starts over the first), or omitted.</summary>
    public int[][]? StairsUp { get; set; }
}
