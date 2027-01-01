using System.Collections.Generic;
using System.IO;
using VoxelEngine.Saves;

namespace VoxelEngine.Lod.Cells;

/// <summary>The blocks a far-LOD file names: ids are not stable across runs, so a file holds indexes into its own list of
/// block names, air as the empty one. A block that is gone reads back as air.</summary>
internal sealed class LodPalette
{
    private readonly Dictionary<ushort, ushort> _indexes = [];
    private readonly List<string> _names = [];

    /// <summary>The index <paramref name="id"/> is written as.</summary>
    internal ushort IndexOf(ushort id)
    {
        if (_indexes.TryGetValue(id, out var index)) return index;
        index = (ushort)_names.Count;
        _names.Add(id == 0 ? "" : BlockType.ById[id]?.Name ?? "");
        _indexes[id] = index;
        return index;
    }

    internal void Write(BinaryWriter writer)
    {
        writer.Write(_names.Count);
        foreach (var name in _names) writer.Write(name);
    }

    /// <summary>The ids of a written palette, by index.</summary>
    internal static ushort[] Read(BinaryReader reader)
    {
        var ids = new ushort[reader.ReadInt32()];
        for (var i = 0; i < ids.Length; i++)
        {
            var name = reader.ReadString();
            ids[i] = name.Length > 0 && SaveNames.TryResolveBlock(name, out var id) ? id : (ushort)0;
        }

        return ids;
    }
}
