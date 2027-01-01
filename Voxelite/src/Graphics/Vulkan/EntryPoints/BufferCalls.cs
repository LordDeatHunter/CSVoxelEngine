using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics.Vulkan.Objects;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Buffer objects and vertex arrays.</summary>
internal static unsafe class BufferCalls
{
    private const uint SparseStorageBit = 0x0400;

    private static VulkanBackend Vk => EntryPointTable.Backend;
    private static GlBindings Bindings => Vk.Bindings;

    [UnmanagedCallersOnly] private static void GenBuffers(int count, uint* names) => Create(count, names);
    [UnmanagedCallersOnly] private static void CreateBuffers(int count, uint* names) => Create(count, names);

    private static void Create(int count, uint* names)
    {
        for (var i = 0; i < count; i++) names[i] = Vk.Buffers.Create();
    }

    [UnmanagedCallersOnly]
    private static void DeleteBuffers(int count, uint* names)
    {
        for (var i = 0; i < count; i++) Vk.Buffers.Delete(names[i]);
    }

    [UnmanagedCallersOnly]
    private static void BindBuffer(GLEnum target, uint name)
    {
        // The index buffer belongs to the vertex array
        if (target == GLEnum.ElementArrayBuffer) SetIndices(Vk.Recorder.Array, name);
        else Bindings.Buffers[target] = name;
    }

    [UnmanagedCallersOnly]
    private static void BindBufferBase(GLEnum target, uint index, uint name)
    {
        Bindings.Buffers[target] = name;
        if (target != GLEnum.ShaderStorageBuffer) throw new VulkanException($"indexed binding of {target} is not implemented");
        Vk.Recorder.BindStorage((int)index, Vk.Buffers.Find(name));
    }

    private static GlBuffer Bound(GLEnum target) => (target == GLEnum.ElementArrayBuffer
        ? Vk.Recorder.Array?.Indices : Vk.Buffers.Find(Bindings.Buffers.GetValueOrDefault(target)))
        ?? throw new VulkanException($"no buffer is bound to {target}");

    private static GlBuffer Named(uint name) => Vk.Buffers.Find(name) ?? throw new VulkanException($"there is no buffer {name}");

    [UnmanagedCallersOnly]
    private static void BufferData(GLEnum target, nint size, void* data, GLEnum usage) =>
        Vk.Buffers.Allocate(Bound(target), (ulong)size, data, usage is GLEnum.StreamDraw or GLEnum.DynamicDraw);

    [UnmanagedCallersOnly]
    private static void BufferSubData(GLEnum target, nint offset, nint size, void* data) =>
        Vk.Buffers.Update(Bound(target), (ulong)offset, (ulong)size, data);

    [UnmanagedCallersOnly]
    private static void NamedBufferSubData(uint name, nint offset, nint size, void* data) =>
        Vk.Buffers.Update(Named(name), (ulong)offset, (ulong)size, data);

    [UnmanagedCallersOnly]
    private static void BufferStorage(GLEnum target, nint size, void* data, uint flags) => Allocate(Bound(target), size, data, flags);

    [UnmanagedCallersOnly]
    private static void NamedBufferStorage(uint name, nint size, void* data, uint flags) => Allocate(Named(name), size, data, flags);

    private static void Allocate(GlBuffer buffer, nint size, void* data, uint flags)
    {
        var mapped = (flags & (uint)BufferStorageMask.MapPersistentBit) != 0;
        if (!Vk.Buffers.AllocateStorage(buffer, (ulong)size, data, mapped, (flags & SparseStorageBit) != 0))
            Bindings.Error = GLEnum.OutOfMemory;
    }

    [UnmanagedCallersOnly]
    private static void NamedBufferPageCommitmentARB(uint name, nint offset, nint size, byte commit)
    {
        if (!Vk.Buffers.CommitPages(Named(name), (ulong)offset, (ulong)size, commit != 0)) Bindings.Error = GLEnum.OutOfMemory;
    }

    [UnmanagedCallersOnly]
    private static void* MapBufferRange(GLEnum target, nint offset, nint length, uint access)
    {
        var buffer = Bound(target);
        return buffer.Store == BufferStore.Mapped ? buffer.Memory.Mapped + offset : null;
    }

    [UnmanagedCallersOnly] private static byte UnmapBuffer(GLEnum target) => 1;

    [UnmanagedCallersOnly]
    private static void CopyBufferSubData(GLEnum source, GLEnum target, nint sourceOffset, nint targetOffset, nint size) =>
        Vk.Buffers.CopyRange(Bound(source), Bound(target), (ulong)sourceOffset, (ulong)targetOffset, (ulong)size);

    [UnmanagedCallersOnly] private static void GenVertexArrays(int count, uint* names) => CreateArrays(count, names);
    [UnmanagedCallersOnly] private static void CreateVertexArrays(int count, uint* names) => CreateArrays(count, names);

    private static void CreateArrays(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            names[i] = Bindings.NextArray++;
            Bindings.Arrays[names[i]] = new GlVertexArray();
        }
    }

    [UnmanagedCallersOnly]
    private static void DeleteVertexArrays(int count, uint* names)
    {
        for (var i = 0; i < count; i++)
        {
            if (names[i] == Bindings.Array) BindArray(0);
            Bindings.Arrays.Remove(names[i]);
        }
    }

    [UnmanagedCallersOnly] private static void BindVertexArray(uint name) => BindArray(name);

    private static void BindArray(uint name)
    {
        Bindings.Array = name;
        Vk.Recorder.Array = Bindings.Arrays.GetValueOrDefault(name);
    }

    [UnmanagedCallersOnly]
    private static void VertexArrayElementBuffer(uint array, uint name) => SetIndices(Bindings.Arrays.GetValueOrDefault(array), name);

    private static void SetIndices(GlVertexArray? array, uint name)
    {
        if (array == null) return;
        var buffer = Vk.Buffers.Find(name);
        if (array.Indices == buffer) return;
        array.Indices = buffer;
        Vk.Recorder.IndicesChanged(array);
    }

    [UnmanagedCallersOnly]
    private static void EnableVertexArrayAttrib(uint array, uint index) => Change(array, index, (ref a) => a.Enabled = true);

    [UnmanagedCallersOnly]
    private static void VertexArrayAttribBinding(uint array, uint index, uint binding) => Change(array, index, (ref a) => a.Binding = binding);

    [UnmanagedCallersOnly]
    private static void VertexArrayAttribFormat(uint array, uint index, int size, GLEnum type, byte normalized, uint relative) =>
        Change(array, index, (ref a) => a = a with { Size = size, Type = type, Normalized = normalized != 0, Integer = false, Relative = relative });

    [UnmanagedCallersOnly]
    private static void VertexArrayAttribIFormat(uint array, uint index, int size, GLEnum type, uint relative) =>
        Change(array, index, (ref a) => a = a with { Size = size, Type = type, Normalized = false, Integer = true, Relative = relative });

    // Called for every mesh drawn, so an array read from this one binding keeps its layouts when only the buffer changes
    [UnmanagedCallersOnly]
    private static void VertexArrayVertexBuffer(uint array, uint binding, uint name, nint offset, int stride)
    {
        var target = Bindings.Arrays[array];
        var buffer = Vk.Buffers.Find(name);
        var (moved, reshaped) = (false, false);
        foreach (ref var attribute in target.Attributes.AsSpan())
        {
            if (!attribute.Enabled) continue;
            if (attribute.Binding != binding)
            {
                reshaped = true;
                continue;
            }
            var start = (ulong)offset + attribute.Relative;
            moved |= attribute.Buffer != buffer;
            reshaped |= attribute.Buffer == null || buffer == null || attribute.Stride != (uint)stride || attribute.Offset != start;
            (attribute.Buffer, attribute.Stride, attribute.Offset) = (buffer, (uint)stride, start);
        }
        if (reshaped) Vk.Recorder.ArrayChanged(target);
        else if (moved) Vk.Recorder.VerticesChanged(target);
    }

    [UnmanagedCallersOnly]
    private static void EnableVertexAttribArray(uint index) => Change((int)index, (ref a) => a.Enabled = true);

    [UnmanagedCallersOnly]
    private static void VertexAttribDivisor(uint index, uint divisor) => Change((int)index, (ref a) => a.Divisor = divisor);

    [UnmanagedCallersOnly]
    private static void VertexAttribPointer(uint index, int size, GLEnum type, byte normalized, int stride, nint offset) =>
        Point((int)index, size, type, normalized != 0, false, stride, offset);

    [UnmanagedCallersOnly]
    private static void VertexAttribIPointer(uint index, int size, GLEnum type, int stride, nint offset) =>
        Point((int)index, size, type, false, true, stride, offset);

    private static void Point(int index, int size, GLEnum type, bool normalized, bool integer, int stride, nint offset)
    {
        var buffer = Bound(GLEnum.ArrayBuffer);
        if (stride == 0) throw new VulkanException("a tightly packed attribute (stride 0) is not implemented");
        Change(index, (ref a) => a = a with
        {
            Buffer = buffer, Size = size, Type = type, Normalized = normalized, Integer = integer, Stride = (uint)stride, Offset = (ulong)offset,
            Binding = (uint)index, Relative = 0,
        });
    }

    private delegate void AttributeChange(ref GlAttribute attribute);

    private static void Change(int index, AttributeChange change)
    {
        if (Vk.Recorder.Array is not { } array) throw new VulkanException("a vertex attribute was set with no vertex array bound");
        Change(array, index, change);
    }

    private static void Change(uint array, uint index, AttributeChange change) => Change(Bindings.Arrays[array], (int)index, change);

    private static void Change(GlVertexArray array, int index, AttributeChange change)
    {
        change(ref array.Attributes[index]);
        Vk.Recorder.ArrayChanged(array);
    }
}
