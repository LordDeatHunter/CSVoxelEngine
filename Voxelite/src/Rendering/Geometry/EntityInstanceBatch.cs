using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// One pass's entity draws gathered by what they draw: every record added with the same mesh, unit-0 texture and
/// self-lit flag becomes one instanced draw (<see cref="Mesh.RenderInstanced"/>) whose records go into
/// <see cref="EntityInstanceRing"/>, so a crowd's rig parts cost one draw per part mesh instead of one per mob part.
/// The caller culls before <see cref="Add"/> and, per group, binds its texture and sets its emissive source before
/// <see cref="DrawGroup"/>. Groups keep the order of their first record; within a group the records keep theirs. The
/// lists are kept between passes, so a steady crowd allocates nothing. Render thread only.
/// </summary>
internal sealed class EntityInstanceBatch
{
    private readonly record struct Key(Mesh Mesh, uint Texture, bool Glows);

    private readonly Dictionary<Key, List<EntityInstance>> _lists = [];
    private readonly List<(Key Key, List<EntityInstance> Records)> _groups = [];

    /// <summary>The groups gathered since the last <see cref="Clear"/>.</summary>
    internal int GroupCount => _groups.Count;

    /// <summary>Adds one draw of <paramref name="mesh"/> on <paramref name="texture"/> (unit 0), self-lit or not.</summary>
    internal void Add(Mesh mesh, uint texture, bool glows, in EntityInstance record)
    {
        var key = new Key(mesh, texture, glows);
        if (!_lists.TryGetValue(key, out var list))
        {
            list = [];
            _lists[key] = list;
        }
        if (list.Count == 0) _groups.Add((key, list));
        list.Add(record);
    }

    /// <summary>The texture group <paramref name="index"/> draws on unit 0 and whether it is self-lit.</summary>
    internal (uint Texture, bool Glows) StateOf(int index)
    {
        var key = _groups[index].Key;
        return (key.Texture, key.Glows);
    }

    /// <summary>Writes group <paramref name="index"/>'s records into <paramref name="ring"/> and draws them in one call
    /// through the bound program, which must read them (<c>uInstanced</c> set).</summary>
    internal void DrawGroup(int index, EntityInstanceRing ring)
    {
        var (key, records) = _groups[index];
        CollectionsMarshal.AsSpan(records).CopyTo(ring.Reserve(records.Count, out var baseInstance));
        key.Mesh.RenderInstanced((uint)records.Count, baseInstance);
    }

    /// <summary>Draws every group into the entity pass on its own skin, none of it self-lit, and empties the batch: models
    /// that are no mob (the track and its carts, the electric wires).</summary>
    internal void DrawOnSkins(RenderManager owner)
    {
        if (GroupCount == 0) return;
        owner.WorldShader.Use();
        owner.BindEntityTextures(mirror: false);
        owner.SetInstanced(true);
        owner.SetDrawEmissive(false);
        for (var i = 0; i < GroupCount; i++)
        {
            owner.Units.BindUnit(0, TextureTarget.Texture2DArray, StateOf(i).Texture);
            DrawGroup(i, owner.EntityInstances);
        }
        owner.SetInstanced(false);
        Clear();
        owner.BindEntityTextures(mirror: false);
    }

    /// <summary>Empties every group for the next pass.</summary>
    internal void Clear()
    {
        foreach (var (_, records) in _groups)
            records.Clear();
        _groups.Clear();
    }
}
