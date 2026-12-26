using System;
using System.Collections.Generic;
using Silk.NET.Vulkan;

namespace VoxelEngine.Graphics.Vulkan;

/// <summary>
/// The GL query objects: elapsed GPU time from a pair of timestamps, and whether any sample passed. Every begin takes
/// fresh pool slots, so asking again never waits for the last answer. Main thread only.
/// </summary>
internal sealed unsafe class VulkanQueries : IDisposable
{
    private const uint PoolSlots = 256;

    private sealed class Query
    {
        internal bool Timer;
        internal (QueryPool Pool, uint Index) Start, End;
        internal ulong Serial;
    }

    private readonly VulkanDevice _device;
    private readonly CommandStream _stream;
    private readonly DrawRecorder _recorder;
    private readonly Dictionary<uint, Query> _queries = [];
    private readonly Dictionary<QueryType, Stack<(QueryPool, uint)>> _free = [];
    private readonly List<QueryPool> _pools = [];
    private Query? _timing, _counting;
    private uint _nextName = 1;

    internal VulkanQueries(VulkanDevice device, CommandStream stream, DrawRecorder recorder) =>
        (_device, _stream, _recorder) = (device, stream, recorder);

    internal uint Create()
    {
        _queries[_nextName] = new Query();
        return _nextName++;
    }

    internal void Delete(uint name)
    {
        if (_queries.Remove(name, out var query)) Recycle(query);
    }

    internal void Begin(uint name, bool timer)
    {
        if (!_queries.TryGetValue(name, out var query)) return;
        Recycle(query);
        query.Timer = timer;
        query.Serial = ulong.MaxValue;
        if (timer)
        {
            query.Start = Take(QueryType.Timestamp);
            query.End = Take(QueryType.Timestamp);
            _device.Vk.CmdWriteTimestamp2(_stream.Main, PipelineStageFlags2.AllCommandsBit, query.Start.Pool, query.Start.Index);
            _timing = query;
            return;
        }
        // Begun outside a pass, so it may cover several
        _recorder.Interrupt();
        query.Start = Take(QueryType.Occlusion);
        _device.Vk.CmdBeginQuery(_stream.Main, query.Start.Pool, query.Start.Index, 0);
        _counting = query;
    }

    internal void End(bool timer)
    {
        if (timer)
        {
            if (_timing is not { } timing) return;
            _device.Vk.CmdWriteTimestamp2(_stream.Main, PipelineStageFlags2.AllCommandsBit, timing.End.Pool, timing.End.Index);
            timing.Serial = _stream.Serial;
            _timing = null;
            return;
        }
        if (_counting is not { } counting) return;
        _recorder.Interrupt();
        _device.Vk.CmdEndQuery(_stream.Main, counting.Start.Pool, counting.Start.Index);
        counting.Serial = _stream.Serial;
        _counting = null;
    }

    internal bool IsAvailable(uint name) => _queries.TryGetValue(name, out var query) && query.Serial != 0 && _stream.IsDone(query.Serial);

    /// <summary>The result: nanoseconds, or 1 when any sample passed. Waits for the GPU when it is not there yet.</summary>
    internal ulong Result(uint name)
    {
        if (!_queries.TryGetValue(name, out var query) || query.Serial is 0 or ulong.MaxValue) return 0;
        _stream.Wait(query.Serial);
        var start = Read(query.Start);
        if (!query.Timer) return start != 0 ? 1ul : 0ul;
        // Metal drivers can report a pair out of order, or a time that was never written
        var end = Read(query.End);
        return start == 0 || end <= start ? 0 : (ulong)((end - start) * (double)_device.Properties.Limits.TimestampPeriod);
    }

    private ulong Read((QueryPool Pool, uint Index) slot)
    {
        ulong value = 0;
        _device.Vk.GetQueryPoolResults(_device.Device, slot.Pool, slot.Index, 1, sizeof(ulong), &value, sizeof(ulong),
            QueryResultFlags.Result64Bit | QueryResultFlags.ResultWaitBit);
        return value;
    }

    private (QueryPool, uint) Take(QueryType type)
    {
        if (!_free.TryGetValue(type, out var free)) _free[type] = free = new();
        if (free.Count == 0)
        {
            var info = new QueryPoolCreateInfo { SType = StructureType.QueryPoolCreateInfo, QueryType = type, QueryCount = PoolSlots };
            VulkanException.Check(_device.Vk.CreateQueryPool(_device.Device, &info, null, out var pool), "vkCreateQueryPool");
            _pools.Add(pool);
            for (var i = 0u; i < PoolSlots; i++) free.Push((pool, i));
        }
        var slot = free.Pop();
        _device.Vk.ResetQueryPool(_device.Device, slot.Item1, slot.Item2, 1);
        return slot;
    }

    // Gives a query's slots back once the GPU no longer writes them
    private void Recycle(Query query)
    {
        if (query.Start.Pool.Handle == 0) return;
        var (start, end, timer) = (query.Start, query.End, query.Timer);
        query.Start = query.End = default;
        _stream.Retire(() =>
        {
            _free[timer ? QueryType.Timestamp : QueryType.Occlusion].Push(start);
            if (timer) _free[QueryType.Timestamp].Push(end);
        });
    }

    public void Dispose()
    {
        foreach (var pool in _pools) _device.Vk.DestroyQueryPool(_device.Device, pool, null);
    }
}
