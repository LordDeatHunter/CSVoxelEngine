using System.Collections.Generic;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;

namespace VoxelEngine.Graphics.Vulkan.EntryPoints;

/// <summary>Draws, dispatches, barriers, fences and queries.</summary>
internal static unsafe class DrawCalls
{
    private static VulkanBackend Vk => EntryPointTable.Backend;

    [UnmanagedCallersOnly] private static void DrawArrays(GLEnum mode, int first, int count) => Vk.Recorder.Draw(mode, (uint)first, (uint)count, 1);

    [UnmanagedCallersOnly]
    private static void DrawArraysInstanced(GLEnum mode, int first, int count, int instances) =>
        Vk.Recorder.Draw(mode, (uint)first, (uint)count, (uint)instances);

    [UnmanagedCallersOnly]
    private static void DrawElements(GLEnum mode, int count, GLEnum type, nint offset) =>
        Vk.Recorder.DrawIndexed(mode, (uint)count, type, (ulong)offset, 1, 0, 0);

    [UnmanagedCallersOnly]
    private static void DrawElementsInstancedBaseInstance(GLEnum mode, int count, GLEnum type, nint offset, int instances, uint baseInstance) =>
        Vk.Recorder.DrawIndexed(mode, (uint)count, type, (ulong)offset, (uint)instances, 0, baseInstance);

    [UnmanagedCallersOnly]
    private static void MultiDrawElementsIndirect(GLEnum mode, GLEnum type, nint offset, int count, int stride) =>
        Vk.Recorder.DrawIndirect(mode, type, Vk.Buffers.Find(Vk.Bindings.Buffers.GetValueOrDefault(GLEnum.DrawIndirectBuffer)),
            (ulong)offset, (uint)count, (uint)stride);

    [UnmanagedCallersOnly] private static void DispatchCompute(uint x, uint y, uint z) => Vk.Recorder.Dispatch(x, y, z);
    [UnmanagedCallersOnly] private static void MemoryBarrier(uint barriers) => Vk.Recorder.MemoryBarrier();
    [UnmanagedCallersOnly] private static void TextureBarrier() => Vk.Recorder.TextureBarrier();
    [UnmanagedCallersOnly] private static void Finish() => Vk.Stream.Finish();

    // A fence is the number of the submission that signals it. With no draw recorded since the last one, that is the last
    // one: uploads waiting for the next submission are the backend's own business
    [UnmanagedCallersOnly]
    private static nint FenceSync(GLEnum condition, uint flags) => (nint)(Vk.Stream.MainRecorded ? Vk.Stream.Serial : Vk.Stream.Submitted);

    [UnmanagedCallersOnly]
    private static GLEnum ClientWaitSync(nint sync, uint flags, ulong timeoutNs)
    {
        if (Vk.Stream.IsDone((ulong)sync)) return GLEnum.AlreadySignaled;
        return Vk.Stream.Wait((ulong)sync, timeoutNs) ? GLEnum.ConditionSatisfied : GLEnum.TimeoutExpired;
    }

    [UnmanagedCallersOnly] private static void DeleteSync(nint sync) { }

    [UnmanagedCallersOnly] private static void GenQueries(int count, uint* names) => Create(count, names);
    [UnmanagedCallersOnly] private static void CreateQueries(GLEnum target, int count, uint* names) => Create(count, names);

    private static void Create(int count, uint* names)
    {
        for (var i = 0; i < count; i++) names[i] = Vk.Queries.Create();
    }

    [UnmanagedCallersOnly]
    private static void DeleteQueries(int count, uint* names)
    {
        for (var i = 0; i < count; i++) Vk.Queries.Delete(names[i]);
    }

    [UnmanagedCallersOnly] private static void BeginQuery(GLEnum target, uint query) => Vk.Queries.Begin(query, target == GLEnum.TimeElapsed);
    [UnmanagedCallersOnly] private static void EndQuery(GLEnum target) => Vk.Queries.End(target == GLEnum.TimeElapsed);
    [UnmanagedCallersOnly] private static void GetQueryObjectiv(uint query, GLEnum name, int* value) => *value = (int)Ask(query, name);
    [UnmanagedCallersOnly] private static void GetQueryObjecti64v(uint query, GLEnum name, long* value) => *value = (long)Ask(query, name);

    private static ulong Ask(uint query, GLEnum name) =>
        name == GLEnum.QueryResultAvailable ? Vk.Queries.IsAvailable(query) ? 1ul : 0ul : Vk.Queries.Result(query);

    // The engine asks with GL_QUERY_NO_WAIT, which lets the draws through while the answer is not there
    [UnmanagedCallersOnly]
    private static void BeginConditionalRender(uint query, GLEnum mode) =>
        Vk.Recorder.Skipping = Vk.Queries.IsAvailable(query) && Vk.Queries.Result(query) == 0;

    [UnmanagedCallersOnly] private static void EndConditionalRender() => Vk.Recorder.Skipping = false;
}
