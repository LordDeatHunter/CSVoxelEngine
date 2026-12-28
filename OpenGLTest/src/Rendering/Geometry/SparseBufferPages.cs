using Silk.NET.OpenGL;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// <c>GL_ARB_sparse_buffer</c>, which core GL 4.6 lacks: a buffer whose address range is reserved up front and backed
/// by memory only where pages are committed. <see cref="ChunkGeometryPool"/> grows through it by committing the next
/// pages in place, where plain storage must allocate a bigger buffer beside the old one and copy every byte across
/// (PERF.md F30: on a 4 GB card the 1 to 2 GB opaque doubling took one 6.5 s frame). Silk.NET's core <see cref="GL"/>
/// has no binding for it, so the one entry point is loaded by name. Render thread only.
/// </summary>
internal sealed unsafe class SparseBufferPages
{
    // GL_SPARSE_STORAGE_BIT_ARB and GL_SPARSE_BUFFER_PAGE_SIZE_ARB
    private const BufferStorageMask SparseStorageBit = (BufferStorageMask)0x0400;
    private const GLEnum PageSizeParameter = (GLEnum)0x82F8;

    private readonly GL _gl;
    private readonly delegate* unmanaged<uint, nint, nint, byte, void> _namedBufferPageCommitment;

    private SparseBufferPages(GL gl, nint commitment, long pageBytes)
    {
        _gl = gl;
        _namedBufferPageCommitment = (delegate* unmanaged<uint, nint, nint, byte, void>)commitment;
        PageBytes = pageBytes;
    }

    /// <summary>The commitment granularity: every committed range starts and ends on a multiple of it.</summary>
    internal long PageBytes { get; }

    /// <summary>The driver's sparse buffer support, or null when it has none (then a pool grows by copying).</summary>
    internal static SparseBufferPages? TryCreate(GL gl)
    {
        if (!gl.IsExtensionPresent("GL_ARB_sparse_buffer")) return null;
        if (!gl.Context.TryGetProcAddress("glNamedBufferPageCommitmentARB", out var commitment) || commitment == 0)
            return null;
        var pageBytes = gl.GetInteger(PageSizeParameter);
        return pageBytes > 0 ? new SparseBufferPages(gl, commitment, pageBytes) : null;
    }

    /// <summary><paramref name="bytes"/> rounded up to a whole page.</summary>
    internal long RoundUp(long bytes) => (bytes + PageBytes - 1) / PageBytes * PageBytes;

    /// <summary>
    /// Reserves a sparse buffer of <paramref name="bytes"/> (a page multiple) with nothing committed, writable by
    /// <c>glNamedBufferSubData</c> where committed. Returns 0 when the driver refuses the reservation.
    /// </summary>
    internal uint Reserve(long bytes)
    {
        DropErrors();
        var buffer = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, buffer);
        _gl.BufferStorage(BufferStorageTarget.CopyWriteBuffer, (nuint)bytes, null,
            SparseStorageBit | BufferStorageMask.DynamicStorageBit);
        _gl.BindBuffer(BufferTargetARB.CopyWriteBuffer, 0);
        if (_gl.GetError() == GLEnum.NoError) return buffer;

        _gl.DeleteBuffer(buffer);
        return 0;
    }

    /// <summary>Backs <c>[from, to)</c> of <paramref name="buffer"/> with memory; both ends are page multiples or
    /// <paramref name="to"/> is the buffer's end. False when there is no memory for it.</summary>
    internal bool Commit(uint buffer, long from, long to)
    {
        if (to <= from) return true;
        DropErrors();
        _namedBufferPageCommitment(buffer, (nint)from, (nint)(to - from), 1);
        return _gl.GetError() == GLEnum.NoError;
    }

    /// <summary>Takes the memory behind <c>[from, to)</c> back; nothing drawn from now on may read it.</summary>
    internal void Release(uint buffer, long from, long to) => _namedBufferPageCommitment(buffer, (nint)from, (nint)(to - from), 0);

    // Errors an earlier call left, so that a check reads the next call's own
    private void DropErrors()
    {
        for (var i = 0; i < 16 && _gl.GetError() != GLEnum.NoError; i++)
        {
        }
    }
}
