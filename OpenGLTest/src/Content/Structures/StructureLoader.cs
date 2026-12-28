using System;
using VoxelEngine.WorldGen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Structures;

/// <summary>
/// Loads <c>data/structures/&lt;name&gt;.json</c> into <see cref="StructureRegistry"/>, after the blocks. A missing folder is
/// no templates; every error names the file.
/// </summary>
internal static class StructureLoader
{
    internal static void LoadStructures(string folder)
    {
        var templates = new List<StructureTemplate>();
        if (Directory.Exists(folder))
            foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
                templates.Add(Compile(name, ContentFiles.ReadJson<StructureDefinition>(path), path));
        ValidateRoomSets(templates);
        StructureRegistry.Publish(templates);
    }

    /// <summary>Compiles one template, throwing an error that names <paramref name="path"/> on any bad field.</summary>
    internal static StructureTemplate Compile(string name, StructureDefinition d, string path)
    {
        string Fail(string why) => $"Structure '{path}' {why}";

        if (!Enum.TryParse<StructureKind>(d.Kind, true, out var kind))
            throw new InvalidOperationException(Fail($"has kind '{d.Kind}'; expected surface, underground, hell, sky, towerFloor, towerAltar, room, outpost, entrance, citadel, skyHome or nest."));
        var tower = kind is StructureKind.TowerFloor or StructureKind.TowerAltar;
        var weight = d.Weight ?? 1f;
        if (!float.IsFinite(weight) || weight <= 0f) throw new InvalidOperationException(Fail("needs a weight above 0."));
        if (d.Layers is not { Length: > 0 } layers) throw new InvalidOperationException(Fail("has no layers."));
        if (layers.Length > StructureRegistry.MaxHeight)
            throw new InvalidOperationException(Fail($"has {layers.Length} layers; the most is {StructureRegistry.MaxHeight}."));
        if (d.Palette == null) throw new InvalidOperationException(Fail("has no palette."));
        var groundLayer = d.GroundLayer ?? 0;
        if ((uint)groundLayer >= layers.Length) throw new InvalidOperationException(Fail("has a groundLayer outside its layers."));

        var palette = new Dictionary<char, (ushort Block, byte State, bool Facing)>();
        foreach (var (key, value) in d.Palette)
        {
            if (key.Length != 1 || key[0] == ' ' || key[0] == '.')
                throw new InvalidOperationException(Fail($"has palette key '{key}'; expected one character other than space and a dot."));
            palette[key[0]] = ParseEntry(key, value, Fail);
        }

        if (layers[0] is not { Length: > 0 } firstRows)
            throw new InvalidOperationException(Fail("has an empty first layer."));
        var size = firstRows.Length;
        var maxSize = kind switch
        {
            StructureKind.Room => StructureRegistry.MaxRoomSize,
            StructureKind.SkyHome => StructureRegistry.MaxHomeSize,
            _ => StructureRegistry.MaxSize,
        };
        if (size > maxSize)
            throw new InvalidOperationException(Fail($"is {size} rows deep; expected 1..{maxSize}."));
        if (tower) ValidateTowerShape(kind, d, layers.Length, groundLayer, size, Fail);
        var cells = new int[layers.Length * size * size];
        var facing = new bool[cells.Length];
        var waystones = 0;
        for (var y = 0; y < layers.Length; y++)
        {
            if (layers[y] is not { } rows || rows.Length != size)
                throw new InvalidOperationException(Fail($"layer {y} does not have {size} rows (footprints are square)."));
            for (var z = 0; z < size; z++)
            {
                if (rows[z].Length != size)
                    throw new InvalidOperationException(Fail($"layer {y} row {z} is {rows[z].Length} wide; expected {size}."));
                for (var x = 0; x < size; x++)
                {
                    var index = (y * size + z) * size + x;
                    var ch = rows[z][x];
                    if (ch == ' ') cells[index] = StructureCell.None;
                    else if (ch == '.') cells[index] = StructureCell.Pack(BlockType.Air, 0);
                    else if (palette.TryGetValue(ch, out var entry))
                    {
                        cells[index] = StructureCell.Pack(entry.Block, entry.State);
                        facing[index] = entry.Facing;
                        if (BlockType.ById[entry.Block]!.Waystone) waystones++;
                    }
                    else throw new InvalidOperationException(Fail($"uses '{ch}' in layer {y} row {z}, which is not in the palette."));
                }
            }
        }

        // A two-cell block (a waystone) stands whole: every lower half has its upper half right above it, every upper
        // half its lower half right below
        for (var index = 0; index < cells.Length; index++)
        {
            if (BlockAt(cells, index) <= 0 || BlockType.ById[StructureCell.BlockOf(cells[index])] is not { } type) continue;
            var y = index / (size * size);
            if (type.UpperHalfId != 0 && (y + 1 >= layers.Length || BlockAt(cells, index + size * size) != type.UpperHalfId))
                throw new InvalidOperationException(Fail($"has '{type.Name}' in layer {y} without its upper half right above it."));
            if (type.LowerHalfId != 0 && (y == 0 || BlockAt(cells, index - size * size) != type.LowerHalfId))
                throw new InvalidOperationException(Fail($"has the upper half '{type.Name}' in layer {y} without its lower half right below it."));
        }

        // A tower dressing holds no waystone, and the altar dressing leaves its center floor cell (BT-6's altar) free
        if (tower && waystones != 0)
            throw new InvalidOperationException(Fail("is a tower template holding a waystone block; tower templates hold none."));
        if (kind == StructureKind.TowerAltar)
        {
            var center = size / 2 * size + size / 2;
            if (BlockAt(cells, center) > 0)
                throw new InvalidOperationException(Fail("fills its center column's bottom layer, which is the altar cell; leave it ' ' or '.'."));
        }

        // A satellite is a waystone site: exactly one waystone (its lower half), the one the registry names; a ruin
        // holds none
        var satellite = d.Satellite ?? false;
        if (satellite && waystones != 1)
            throw new InvalidOperationException(Fail($"is a satellite holding {waystones} waystone blocks; expected exactly one."));
        if (!satellite && waystones != 0)
            throw new InvalidOperationException(Fail("holds a waystone block but is not a satellite (\"satellite\": true)."));

        Biome[]? biomes = null;
        if (d.Biomes is { Length: > 0 } names)
        {
            if (kind != StructureKind.Surface) throw new InvalidOperationException(Fail("lists biomes but is not a surface template."));
            biomes = new Biome[names.Length];
            for (var i = 0; i < names.Length; i++)
                if (!Enum.TryParse(names[i], true, out biomes[i]))
                    throw new InvalidOperationException(Fail($"names unknown biome '{names[i]}'."));
        }

        if (d.MaxStep is { } maxStep)
        {
            if (kind != StructureKind.Surface || satellite)
                throw new InvalidOperationException(Fail("sets maxStep but is not a surface ruin."));
            if (maxStep < 0) throw new InvalidOperationException(Fail("sets a negative maxStep."));
        }

        RoomSpec? room = null;
        if (kind == StructureKind.Room)
        {
            if (satellite || waystones != 0)
                throw new InvalidOperationException(Fail("is a room holding a waystone or marked as a satellite; rooms are neither."));
            room = CompileRoom(d, layers.Length, groundLayer, size, Fail);
        }
        else if (d.Set != null || d.Doors != null || d.StairsUp != null)
            throw new InvalidOperationException(Fail("has a set, doors or stairsUp but is not a room (\"kind\": \"room\")."));

        HomeSpec? home = null;
        if (kind == StructureKind.SkyHome) home = CompileHome(d, layers.Length, size, Fail);
        else if (d.Entrance != null || d.Foot != null || d.FootLayer != null)
            throw new InvalidOperationException(Fail("has an entrance or a foot but is not a sky home (\"kind\": \"skyHome\")."));

        return new StructureTemplate(name, kind, satellite, weight, size, layers.Length, groundLayer, biomes, cells, facing, room,
            home, d.MaxStep);
    }

    // A sky home names the block of its foot and the layer it stands on; its path begins in one of its own columns or the
    // first south of them
    private static HomeSpec CompileHome(StructureDefinition d, int height, int size, Func<string, string> fail)
    {
        if (d.Foot is not { } foot || !ContentRegistry.TryResolveBlock(foot, out var block))
            throw new InvalidOperationException(fail($"has foot '{d.Foot}', which is not a block; a sky home needs one."));
        var footLayer = d.FootLayer ?? 0;
        if ((uint)footLayer >= height) throw new InvalidOperationException(fail("has a footLayer outside its layers."));
        (int X, int Z)? entrance = null;
        if (d.Entrance is { } at)
        {
            if (at.Length != 2 || (uint)at[0] >= size || at[1] < 0 || at[1] > size)
                throw new InvalidOperationException(fail($"has an entrance that is not [x, z] with x in 0..{size - 1} and z in 0..{size}."));
            entrance = (at[0], at[1]);
        }
        return new HomeSpec(size, entrance, block, footLayer);
    }

    // A room stands on its own floor (layer 0) under its own ceiling (its top layer), names its set, and opens at least one
    // door on its wall line: an odd width of cells under the ceiling, never a corner, never two doors sharing a cell; its
    // stair cell is an inner cell
    private static RoomSpec CompileRoom(StructureDefinition d, int height, int groundLayer, int size, Func<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(d.Set)) throw new InvalidOperationException(fail("is a room without a set."));
        if (groundLayer != 0)
            throw new InvalidOperationException(fail($"is a room with groundLayer {groundLayer}; expected 0 (layer 0 is its floor)."));
        if (height < 4)
            throw new InvalidOperationException(fail($"is a room {height} layers tall; expected at least 4 (floor, a two-high door, ceiling)."));
        if (size < 3) throw new InvalidOperationException(fail($"is a room {size} wide; expected at least 3."));
        if (d.Doors is not { Length: > 0 } doors) throw new InvalidOperationException(fail("is a room without doors."));
        var doorWidth = d.DoorWidth ?? 1;
        if (doorWidth < 1 || doorWidth % 2 == 0)
            throw new InvalidOperationException(fail($"has doorWidth {doorWidth}; expected an odd width of at least 1."));
        var doorHeight = d.DoorHeight ?? 2;
        if (doorHeight < 2 || doorHeight > height - 2)
            throw new InvalidOperationException(fail($"has doorHeight {doorHeight}; expected 2..{height - 2} (under its ceiling)."));
        var reach = doorWidth / 2;

        var cells = new List<(int X, int Z)>();
        var opened = new List<(int X, int Z)>();
        foreach (var door in doors)
        {
            if (door.Offset - reach <= 0 || door.Offset + reach >= size - 1)
                throw new InvalidOperationException(fail(
                    $"has a door at offset {door.Offset}; a door {doorWidth} wide needs {1 + reach}..{size - 2 - reach} (never a corner)."));
            (int X, int Z) cell = door.Side?.ToLowerInvariant() switch
            {
                "north" => (door.Offset, 0),
                "south" => (door.Offset, size - 1),
                "west" => (0, door.Offset),
                "east" => (size - 1, door.Offset),
                _ => throw new InvalidOperationException(fail($"has a door on side '{door.Side}'; expected north, south, west, east or up."))
            };
            var alongX = cell.Z == 0 || cell.Z == size - 1;
            for (var o = -reach; o <= reach; o++)
            {
                var open = alongX ? (cell.X + o, cell.Z) : (cell.X, cell.Z + o);
                if (opened.Contains(open)) throw new InvalidOperationException(fail($"has two doors sharing cell {open}."));
                opened.Add(open);
            }
            cells.Add(cell);
        }

        var stairs = new List<(int X, int Z)>();
        foreach (var stair in d.StairsUp ?? [])
        {
            if (stair is not [var sx, var sz] || sx <= 0 || sx >= size - 1 || sz <= 0 || sz >= size - 1)
                throw new InvalidOperationException(fail($"has a stairsUp cell outside its inner cells; expected [x, z] with each 1..{size - 2}."));
            stairs.Add((sx, sz));
        }
        return new RoomSpec(d.Set, size, cells, doorWidth, doorHeight, stairs);
    }

    // Every room of one set shares a height, so a layout's floors stack on one rhythm, and a door size, so two doors
    // meeting on a wall open the same cells
    private static void ValidateRoomSets(List<StructureTemplate> templates)
    {
        var heights = new Dictionary<string, StructureTemplate>();
        foreach (var t in templates)
        {
            if (t.Room is not { } room) continue;
            if (!heights.TryGetValue(room.Set, out var first)) heights[room.Set] = t;
            else if (first.Height != t.Height)
                throw new InvalidOperationException(
                    $"Structure '{t.Name}' is a room {t.Height} layers tall in set '{room.Set}', whose room '{first.Name}' is {first.Height}; a set shares one height.");
            else if (first.Room!.DoorWidth != room.DoorWidth || first.Room.DoorHeight != room.DoorHeight)
                throw new InvalidOperationException(
                    $"Structure '{t.Name}' opens {room.DoorWidth}x{room.DoorHeight} doors in set '{room.Set}', whose room '{first.Name}' opens {first.Room.DoorWidth}x{first.Room.DoorHeight}; a set shares one door size.");
        }
    }

    // A tower dressing (towerFloor, towerAltar) is centered on the tower's axis and stands on a slab: no satellite flag,
    // no ground layer, an odd size, and no taller than the room under the next slab (a floor) or the altar cap (the roof)
    private static void ValidateTowerShape(StructureKind kind, StructureDefinition d, int height, int groundLayer, int size,
        Func<string, string> fail)
    {
        if (d.Satellite == true)
            throw new InvalidOperationException(fail("is a tower template marked as a satellite; tower templates never are."));
        if (groundLayer != 0)
            throw new InvalidOperationException(fail($"is a tower template with groundLayer {groundLayer}; expected 0 (it stands on the slab)."));
        if (size % 2 == 0)
            throw new InvalidOperationException(fail($"is a tower template {size} wide; expected an odd size (it centers on the tower's axis)."));
        var maxHeight = kind == StructureKind.TowerFloor ? WorldGenerationConfig.TowerFloorHeight - 1 : WorldGenerationConfig.TowerAltarHeight;
        if (height > maxHeight)
            throw new InvalidOperationException(fail($"is a {kind} template {height} layers tall; the most is {maxHeight}."));
    }

    // The block a template cell writes, or -1 for a cell that writes nothing
    private static int BlockAt(int[] cells, int index) => cells[index] < 0 ? -1 : StructureCell.BlockOf(cells[index]);

    private static (ushort Block, byte State, bool Facing) ParseEntry(string key, JsonElement value, Func<string, string> fail)
    {
        string blockName;
        string? facingName = null;
        int? stage = null;
        int[]? volumeCell = null;
        if (value.ValueKind == JsonValueKind.String) blockName = value.GetString() ?? "";
        else if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("block", out var b) && b.ValueKind == JsonValueKind.String)
        {
            blockName = b.GetString() ?? "";
            if (value.TryGetProperty("facing", out var f)) facingName = f.GetString();
            if (value.TryGetProperty("stage", out var s)) stage = s.GetInt32();
            if (value.TryGetProperty("cell", out var c))
                volumeCell = c.EnumerateArray().Select(offset => offset.GetInt32()).ToArray();
        }
        else throw new InvalidOperationException(fail($"has palette entry '{key}' that is neither a block name nor a block object."));

        if (blockName.StartsWith("block/", StringComparison.Ordinal)) blockName = blockName[6..];
        if (!ContentRegistry.TryResolveBlock(blockName, out var id))
            throw new InvalidOperationException(fail($"names block '{blockName}' (palette '{key}'), which does not exist."));
        // The world stocks a structure's lantern with everfuel (LanternManager), so it is written burning
        id = BlockType.LitId(id);
        // A staged block (a crop at some growth, wet farmland) writes its stage as its state byte
        if (stage is { } staged)
        {
            if (facingName != null || staged < 0 || staged >= BlockType.ById[id]!.StageCount)
                throw new InvalidOperationException(fail($"gives '{blockName}' stage {staged}, which it does not have (or a facing beside it)."));
            return (id, (byte)staged, false);
        }
        if (facingName == null) return (id, 0, false);
        var type = BlockType.ById[id]!;
        if (!type.HasHorizontalFacing && !(type.Renderer == BlockRenderer.Multiblock && volumeCell != null))
            throw new InvalidOperationException(fail($"gives a facing to '{blockName}', which does not face."));
        var state = facingName.ToLowerInvariant() switch
        {
            "north" => 0,
            "south" => 1,
            "west" => 2,
            "east" => 3,
            "up" => Placement.UprightHollow,
            _ => throw new InvalidOperationException(fail($"has facing '{facingName}'; expected north, south, west, east or up."))
        };
        if (volumeCell == null) return (id, (byte)state, true);
        if (type.Multiblock is not { } pattern || state > 3 || volumeCell.Length != 3
            || pattern.PartAt(state, volumeCell[0], volumeCell[1], volumeCell[2]) == null)
            throw new InvalidOperationException(fail($"gives '{blockName}' a cell that is none of its structure, or it is no multiblock (palette '{key}')."));
        var cell = StructureTurn.VolumeCell(type, state, volumeCell[0], volumeCell[1], volumeCell[2]);
        return (StructureCell.BlockOf(cell), StructureCell.StateOf(cell), true);
    }
}
