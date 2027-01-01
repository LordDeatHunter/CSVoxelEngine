using System;
using Silk.NET.OpenGL;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The per-frame instance records of the instanced entity draws (<see cref="EntityInstanceBatch"/>): one immutable
/// <c>glBufferStorage</c> SSBO of <see cref="ChunkDrawBatch.Slots"/> frames' worth of <see cref="EntityInstance"/>,
/// persistently and coherently mapped and bound once to <see cref="SsboBinding"/>, so a draw writes its records straight
/// into GPU-visible memory and names them by its base instance.
///
/// The frames rotate in step with <see cref="ChunkDrawBatch"/>: <see cref="BeginFrame"/> runs right after
/// <see cref="ChunkDrawBatch.BeginFrame"/>, whose fence wait already guarantees the GPU is done with every command of
/// the frame that last used the slot handed out, these draws included, so this ring needs no fences of its own.
/// Render thread only.
/// </summary>
internal sealed unsafe class EntityInstanceRing : IDisposable
{
    /// <summary>Binding point of the EntityInstances SSBO (test-vertex.glsl, shadow-vertex.glsl). 0 is the chunk
    /// draws', 1 the tile materials', 2 the Hi-Z cull's commands.</summary>
    internal const uint SsboBinding = 3;

    /// <summary>Records one frame holds before the ring grows: a crowd of a few hundred rigged mobs, every pass.</summary>
    private const int InitialPerSlot = 4096;

    private static readonly int Slots = ChunkDrawBatch.Slots;

    private readonly GL _gl;
    private uint _ssbo;
    private EntityInstance* _records;
    private int _capacityPerSlot;
    private int _slot;
    private int _cursor;

    static EntityInstanceRing()
    {
        // The shaders read the buffer as raw std430 memory: a layout surprise would be garbage geometry, not an error
        if (sizeof(EntityInstance) != EntityInstance.Bytes)
            throw new InvalidOperationException(
                $"EntityInstance must be {EntityInstance.Bytes} bytes, got {sizeof(EntityInstance)}.");
    }

    internal EntityInstanceRing(GL gl)
    {
        _gl = gl;
        Allocate(InitialPerSlot);
    }

    /// <summary>Rotates to the next slot; call once a frame, right after <see cref="ChunkDrawBatch.BeginFrame"/>.</summary>
    internal void BeginFrame()
    {
        _slot = (_slot + 1) % Slots;
        _cursor = 0;
    }

    /// <summary>
    /// Room for <paramref name="count"/> records in this frame's slot, and the instance index of the first, the draw's
    /// base instance. The records must be written before the draw that reads them is issued. Outgrowing the slot
    /// stalls once (<c>glFinish</c>) and reallocates it larger: nothing in flight reads the old buffer after that.
    /// </summary>
    internal Span<EntityInstance> Reserve(int count, out uint baseInstance)
    {
        if (_cursor + count > _capacityPerSlot)
        {
            _gl.Finish();
            var perSlot = Math.Max(_capacityPerSlot * 2, count);
            Release();
            Allocate(perSlot);
            _cursor = 0;
            Log.WriteLine($"Entity instance ring grew to {perSlot} records per slot ({Slots} slots)");
        }
        var first = _slot * _capacityPerSlot + _cursor;
        _cursor += count;
        baseInstance = (uint)first;
        return new Span<EntityInstance>(_records + first, count);
    }

    public void Dispose() => Release();

    private void Allocate(int perSlot)
    {
        const BufferStorageMask storageFlags = BufferStorageMask.MapWriteBit | BufferStorageMask.MapPersistentBit |
                                               BufferStorageMask.MapCoherentBit;
        const MapBufferAccessMask mapFlags = MapBufferAccessMask.WriteBit | MapBufferAccessMask.PersistentBit |
                                             MapBufferAccessMask.CoherentBit;
        var bytes = (nuint)((long)perSlot * Slots * EntityInstance.Bytes);
        _ssbo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _ssbo);
        _gl.BufferStorage(BufferStorageTarget.ShaderStorageBuffer, bytes, null, storageFlags);
        _records = (EntityInstance*)_gl.MapBufferRange(BufferTargetARB.ShaderStorageBuffer, 0, bytes, mapFlags);
        if (_records == null)
            throw new InvalidOperationException("Failed to persistently map the entity instance SSBO.");
        _gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, SsboBinding, _ssbo);
        _capacityPerSlot = perSlot;
    }

    private void Release()
    {
        if (_ssbo == 0) return;
        _gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, _ssbo);
        _gl.UnmapBuffer(BufferTargetARB.ShaderStorageBuffer);
        _gl.DeleteBuffer(_ssbo);
        _records = null;
        _ssbo = 0;
    }
}
