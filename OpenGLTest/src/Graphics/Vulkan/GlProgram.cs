using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using Silk.NET.Vulkan;
using VkBuffer = Silk.NET.Vulkan.Buffer;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>One GL shader object: its source until the link that compiles it.</summary>
internal sealed class GlShader(ShaderType type)
{
    internal ShaderType Type { get; } = type;
    internal string Source = "";
}

/// <summary>
/// One linked GL program: its shader modules and layouts, and the uniform values GL keeps in the program. A uniform
/// location is an index into <see cref="_slots"/> with the program's id above it, so one meant for another program is told
/// apart and ignored, as GL ignores one the current program does not have; a write lands in <see cref="Block"/>, which a draw copies into the
/// submission's uniform arena when it changed.
/// </summary>
internal sealed unsafe class GlProgram
{
    /// <summary>What a uniform location writes: a place in the block, or the texture unit of an opaque's element.</summary>
    private readonly record struct Slot(int Offset, int Size, int Opaque, int Element);

    private const int IdShift = 12;

    private readonly List<Slot> _slots = [];
    private readonly Dictionary<string, int> _locations = [];

    internal GlProgram(int id, GlslProgram interface_)
    {
        Id = id;
        Interface = interface_;
        Block = new byte[interface_.BlockBytes];
        Units = new int[interface_.Opaques.Length][];
        foreach (var uniform in interface_.Uniforms)
        {
            var bytes = uniform.Type == GlslType.Mat4 ? 64 : (int)uniform.Type % 4 * 4 + 4;
            AddLocations(uniform.Name, uniform.Count, i => new Slot(uniform.Offset + i * uniform.Stride, bytes, -1, 0));
        }
        for (var o = 0; o < interface_.Opaques.Length; o++)
        {
            var opaque = interface_.Opaques[o];
            var index = o;
            Units[o] = new int[opaque.Count];
            for (var i = 0; i < opaque.Count; i++) Units[o][i] = opaque.IsImage ? opaque.Unit + i : opaque.Unit;
            AddLocations(opaque.Name, opaque.Count > 1 ? opaque.Count : 0, i => new Slot(0, 0, index, i));
        }
    }

    /// <summary>Never reused, unlike a GL name, so pipelines may be kept under it.</summary>
    internal int Id { get; }
    internal GlslProgram Interface { get; }
    internal bool IsCompute { get; init; }

    /// <summary>A hash of the sources it was compiled from, the same in every run.</summary>
    internal string Hash { get; init; } = "";
    internal ShaderModule[] Modules { get; init; } = [];
    internal DescriptorSetLayout SetLayout { get; init; }
    internal PipelineLayout Layout { get; init; }
    internal Pipeline ComputePipeline { get; init; }

    internal byte[] Block { get; }

    /// <summary>Per opaque of the interface, the unit each of its elements reads.</summary>
    internal int[][] Units { get; }

    /// <summary>Whether <see cref="Block"/> changed since it was last copied for the GPU.</summary>
    internal bool BlockDirty = true;

    /// <summary>Whether a sampler was pointed at another unit since the descriptors were last written.</summary>
    internal bool UnitsDirty = true;

    /// <summary>Where the block was copied to, good within the submission <see cref="BlockSerial"/>.</summary>
    internal VkBuffer BlockBuffer;
    internal ulong BlockOffset;
    internal ulong BlockSerial;

    private void AddLocations(string name, int count, Func<int, Slot> slot)
    {
        _locations[name] = _slots.Count;
        for (var i = 0; i < Math.Max(1, count); i++)
        {
            if (count > 0) _locations[$"{name}[{i}]"] = _slots.Count;
            _slots.Add(slot(i));
        }
    }

    internal int LocationOf(string name) => _locations.TryGetValue(name, out var slot) ? Id << IdShift | slot : -1;

    /// <summary>Writes a uniform; -1 and another program's location are ignored.</summary>
    internal void Set<T>(int location, T value) where T : unmanaged
    {
        if (location >> IdShift != Id) return;
        var slot = _slots[location & (1 << IdShift) - 1];
        if (slot.Opaque >= 0)
        {
            ref var unit = ref Units[slot.Opaque][slot.Element];
            var next = *(int*)&value;
            if (unit == next) return;
            unit = next;
            UnitsDirty = true;
            return;
        }
        var source = new ReadOnlySpan<byte>(&value, Math.Min(sizeof(T), slot.Size));
        var target = Block.AsSpan(slot.Offset, source.Length);
        if (target.SequenceEqual(source)) return;
        source.CopyTo(target);
        BlockDirty = true;
    }

    /// <summary>A 4x4 matrix, transposed first when asked.</summary>
    internal void SetMatrix(int location, float* values, bool transpose)
    {
        if (!transpose)
        {
            Set(location, *(System.Numerics.Matrix4x4*)values);
            return;
        }
        Set(location, System.Numerics.Matrix4x4.Transpose(*(System.Numerics.Matrix4x4*)values));
    }
}
