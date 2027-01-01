using System.Collections.Generic;
using Silk.NET.Vulkan;
using VoxelEngine.Graphics.Vulkan.Shaders;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>One <c>vkAllocateMemory</c>, cut into ranges; <see cref="Free"/> holds the unused ones in offset order.</summary>
internal sealed unsafe class MemoryBlock(DeviceMemory memory, ulong size, byte* mapped, bool dedicated)
{
    internal readonly DeviceMemory Memory = memory;
    internal readonly ulong Size = size;
    internal readonly byte* Mapped = mapped;
    internal readonly bool Dedicated = dedicated;
    internal readonly List<(ulong Offset, ulong Size)> Free = [(0, size)];

    internal bool TryTake(ulong size, ulong alignment, out ulong offset)
    {
        for (var i = 0; i < Free.Count; i++)
        {
            var (start, length) = Free[i];
            offset = (start + alignment - 1) / alignment * alignment;
            if (offset + size > start + length) continue;
            Free.RemoveAt(i);
            if (offset + size < start + length) Free.Insert(i, (offset + size, start + length - offset - size));
            if (offset > start) Free.Insert(i, (start, offset - start));
            return true;
        }
        offset = 0;
        return false;
    }

    internal void Return(ulong offset, ulong size)
    {
        var at = 0;
        while (at < Free.Count && Free[at].Offset < offset) at++;
        if (at < Free.Count && offset + size == Free[at].Offset)
        {
            size += Free[at].Size;
            Free.RemoveAt(at);
        }
        if (at > 0 && Free[at - 1].Offset + Free[at - 1].Size == offset)
        {
            Free[at - 1] = (Free[at - 1].Offset, Free[at - 1].Size + size);
            return;
        }
        Free.Insert(at, (offset, size));
    }
}
