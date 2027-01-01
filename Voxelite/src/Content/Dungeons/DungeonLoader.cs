using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Structures;
using VoxelEngine.Data;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Content.Dungeons;

/// <summary>
/// Loads <c>data/dungeons/&lt;name&gt;.json</c> into <see cref="DungeonRegistry"/>, after the structures (a dungeon names
/// its room set, heart room and entrance template). A missing folder is no dungeons; every error names the file.
/// </summary>
internal static class DungeonLoader
{
    internal static void LoadDungeons(string folder)
    {
        var specs = new List<DungeonSpec>();
        if (Directory.Exists(folder))
            foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
                specs.Add(Compile(name, specs.Count, ContentFiles.ReadJson<DungeonDefinition>(path), path));
        DungeonRegistry.Publish(specs);
    }

    /// <summary>Compiles one dungeon kind, throwing an error that names <paramref name="path"/> on any bad field.</summary>
    internal static DungeonSpec Compile(string name, int index, DungeonDefinition d, string path)
    {
        string Fail(string why) => $"Dungeon '{path}' {why}";

        if (d.Set is not { Length: > 0 } set || StructureRegistry.RoomsOf(set).Count == 0)
            throw new InvalidOperationException(Fail($"names room set '{d.Set}', which has no rooms."));
        var rooms = StructureRegistry.RoomsOf(set);
        StructureTemplate? heart = null;
        if (d.Heart != null && (heart = rooms.FirstOrDefault(t => t.Name == d.Heart)) == null)
            throw new InvalidOperationException(Fail($"names heart '{d.Heart}', which is no room of set '{set}'."));

        var shift = d.CellShift ?? 0;
        if (shift is < 6 or > 12) throw new InvalidOperationException(Fail("needs a cellShift of 6..12."));
        var chance = d.Chance ?? 0f;
        if (!(chance > 0f && chance <= 1f)) throw new InvalidOperationException(Fail("needs a chance in (0, 1]."));

        Biome[]? biomes = null;
        if (d.Biomes is { Length: > 0 } names)
        {
            biomes = new Biome[names.Length];
            for (var i = 0; i < names.Length; i++)
                if (!Enum.TryParse(names[i], true, out biomes[i]) || biomes[i] == Biome.Ocean)
                    throw new InvalidOperationException(Fail($"names biome '{names[i]}', which is no land biome."));
        }

        if (d.Floors is not [var minFloors, var maxFloors] || minFloors < 1 || maxFloors < minFloors)
            throw new InvalidOperationException(Fail("needs floors [min, max] with 1 <= min <= max."));
        if (d.MaxRooms is not { Length: > 0 } maxRooms || maxRooms.Any(n => n < 1))
            throw new InvalidOperationException(Fail("needs maxRooms, one count of at least 1 per floor."));
        if (d.Cover is not [var minCover, var maxCover] || minCover < 1 || maxCover < minCover)
            throw new InvalidOperationException(Fail("needs cover [min, max] with 1 <= min <= max."));
        var extent = d.MaxExtent ?? 0;
        if (d.MapIcon != null)
        {
            if (string.IsNullOrWhiteSpace(d.MapLabel))
                throw new InvalidOperationException(Fail("names a mapIcon but no mapLabel for its pin."));
            var icon = Path.Combine(Path.GetDirectoryName(path) ?? "", "..", "..", "textures", "ui", "map", d.MapIcon + ".png");
            if (!File.Exists(icon)) throw new InvalidOperationException(Fail($"names mapIcon '{d.MapIcon}', which has no {icon}."));
        }
        var spec = new DungeonSpec(name, index, set, heart, shift, chance, StableHash(name), biomes, minFloors, maxFloors,
            maxRooms, extent, minCover, maxCover, d.Adit is { } adit ? Adit(adit, Fail) : Shaft(d, Fail), d.MapIcon, d.MapLabel,
            d.Banner is { } banner ? Banner(banner, path, Fail) : null);
        if (extent < rooms.Max(t => t.Size) || 2 * spec.Reach >= 1 << shift)
            throw new InvalidOperationException(Fail(
                $"has maxExtent {extent}: it must hold its largest room and, with its access, fit twice inside a {1 << shift}-block cell."));
        return spec;
    }

    private static DungeonBanner Banner(DungeonBannerDefinition b, string path, Func<string, string> fail)
    {
        if (string.IsNullOrWhiteSpace(b.Title)) throw new InvalidOperationException(fail("has a banner without a title."));
        var icon = Path.Combine(Path.GetDirectoryName(path) ?? "", "..", "..", "textures", "ui", "dungeons", b.Icon + ".png");
        if (string.IsNullOrWhiteSpace(b.Icon) || !File.Exists(icon))
            throw new InvalidOperationException(fail($"names banner icon '{b.Icon}', which has no {icon}."));
        if (b.Color is not [>= 0 and <= 255, >= 0 and <= 255, >= 0 and <= 255])
            throw new InvalidOperationException(fail("needs a banner color [r, g, b] of 0..255."));
        return new DungeonBanner(b.Title, b.Icon, new Rgba((byte)b.Color[0], (byte)b.Color[1], (byte)b.Color[2]));
    }

    private static ShaftAccess Shaft(DungeonDefinition d, Func<string, string> fail)
    {
        var entrance = StructureRegistry.Of(StructureKind.Entrance).FirstOrDefault(t => t.Name == d.Entrance)
                       ?? throw new InvalidOperationException(fail($"names entrance '{d.Entrance}', which is no entrance template."));
        if (entrance.Size % 2 == 0)
            throw new InvalidOperationException(fail($"has entrance '{entrance.Name}' {entrance.Size} wide; it needs a center column, an odd width."));
        var anchor = EntranceAnchor(entrance)
                     ?? throw new InvalidOperationException(fail(
                         $"has entrance '{entrance.Name}' with no solid cell over its center column's open rows for the rope to hang from."));
        var link = d.LinkOutposts ?? 0f;
        if (!(link is >= 0f and <= 1f)) throw new InvalidOperationException(fail("needs a linkOutposts share in [0, 1]."));
        return new ShaftAccess(entrance, anchor, Block(d.ShaftWall, "shaftWall", fail), Block(d.ShaftRope, "shaftRope", fail),
            link);
    }

    private static AditAccess Adit(AditDefinition a, Func<string, string> fail)
    {
        var length = a.MaxLength ?? 0;
        if (length is < 2 or > 64) throw new InvalidOperationException(fail("needs an adit maxLength of 2..64."));
        var door = Block(a.Door, "adit door", fail);
        var upper = BlockType.ById[door]!.UpperHalfId;
        if (upper == BlockType.Air) throw new InvalidOperationException(fail($"names adit door '{a.Door}', which is no two-cell block."));
        var width = a.Width ?? 1;
        if (width is < 1 or > 7 || width % 2 == 0) throw new InvalidOperationException(fail("needs an odd adit width of 1..7."));
        var height = a.Height ?? 3;
        if (height is < 3 or > 8) throw new InvalidOperationException(fail("needs an adit height of 3..8."));
        return new AditAccess(length, Block(a.Lining, "adit lining", fail), Block(a.Beam, "adit beam", fail),
            a.Step == null ? BlockType.Air : Block(a.Step, "adit step", fail), door, upper, width / 2, height);
    }

    // The layer of the entrance's first solid cell over its center column above the ground layer, every layer between
    // open (the rope hangs through them into the hole), or null
    private static int? EntranceAnchor(StructureTemplate entrance)
    {
        var c = entrance.Half;
        for (var y = entrance.GroundLayer; y < entrance.Height; y++)
        {
            var cell = entrance.CellAt(0, c, y, c);
            if (cell == StructureCell.None || StructureCell.BlockOf(cell) == BlockType.Air) continue;
            return BlockType.ById[StructureCell.BlockOf(cell)]?.Solid == true && y > entrance.GroundLayer ? y : null;
        }
        return null;
    }

    private static ushort Block(string? name, string field, Func<string, string> fail) =>
        name != null && ContentRegistry.TryResolveBlock(name, out var id)
            ? id
            : throw new InvalidOperationException(fail($"names {field} '{name}', which is no block."));

    // FNV-1a over the name: a salt that stays put however the files are ordered
    private static int StableHash(string name)
    {
        var h = 2166136261u;
        foreach (var ch in name) h = (h ^ ch) * 16777619u;
        return (int)h;
    }
}
