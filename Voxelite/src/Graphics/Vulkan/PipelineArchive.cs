using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Objects;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The list, on disk, of the pipelines earlier runs drew with, by the hash of their program's source. The driver's own
/// cache makes building one cheap, but only this says which ones to build before a frame needs them. Main thread only.
/// </summary>
internal sealed class PipelineArchive
{
    /// <summary>One pipeline in plain numbers: a <see cref="PipelineKey"/> with its layout written out.</summary>
    private sealed record Entry(string Program, uint Blend, uint Mask0, uint Mask1, int Color0, int Color1, int Depth, long Loops,
        uint[][] Bindings, uint[][] Attributes, long[][] Sources);

    private readonly string _path;
    private readonly ILookup<string, Entry> _saved;
    private readonly HashSet<string> _linked = [];
    private readonly Dictionary<string, Entry> _used = [];

    internal PipelineArchive(string path)
    {
        _path = path;
        Entry[] entries = [];
        try
        {
            if (File.Exists(path)) entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Without it the pipelines are only built when first drawn with
        }
        _saved = entries.ToLookup(e => e.Program);
    }

    /// <summary>What <paramref name="program"/> was drawn with before.</summary>
    internal IEnumerable<(PipelineKey Key, VertexLayout Layout)> For(GlProgram program, VertexLayouts layouts)
    {
        _linked.Add(program.Hash);
        foreach (var entry in _saved[program.Hash])
        {
            var layout = layouts.Intern(
                [.. entry.Bindings.Select((b, i) => new VertexInputBindingDescription((uint)i, b[0], (VertexInputRate)b[1]))],
                [.. entry.Attributes.Select(a => new VertexInputAttributeDescription(a[0], a[1], (Format)a[2], a[3]))],
                [.. entry.Sources.Select(s => ((int)s[0], (ulong)s[1]))]);
            yield return (new PipelineKey(program.Id, layout.Id, entry.Blend, (ColorComponentFlags)entry.Mask0, (ColorComponentFlags)entry.Mask1,
                (Format)entry.Color0, (Format)entry.Color1, (Format)entry.Depth, (PipelineCreateFlags)entry.Loops), layout);
        }
    }

    /// <summary>Remembers a pipeline that was drawn with.</summary>
    internal void Add(GlProgram program, in PipelineKey key, VertexLayout layout)
    {
        var entry = new Entry(program.Hash, key.Blend, (uint)key.Mask0, (uint)key.Mask1, (int)key.Color0, (int)key.Color1, (int)key.Depth,
            (long)key.Loops, [.. layout.Bindings.Select(b => new[] { b.Stride, (uint)b.InputRate })],
            [.. layout.Attributes.Select(a => new[] { a.Location, a.Binding, (uint)a.Format, a.Offset })],
            [.. layout.Sources.Select(s => new[] { s.Attribute, (long)s.Base })]);
        _used.TryAdd(JsonSerializer.Serialize(entry), entry);
    }

    /// <summary>Writes the list back: this run's pipelines and the earlier ones of the programs that still exist.</summary>
    internal void Save()
    {
        foreach (var entry in _saved.Where(g => _linked.Contains(g.Key)).SelectMany(g => g))
            _used.TryAdd(JsonSerializer.Serialize(entry), entry);
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_used.Values));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.WriteLine($"Vulkan pipeline list not written ({e.Message})");
        }
    }
}
