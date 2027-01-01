using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Tapping;

/// <summary>
/// The tap holes' latex and the taps draining them (<see cref="TapHoles"/> says where a hole is). A hole nobody drained
/// is full and costs nothing; one that was drained keeps what it has left here, fills again at its wood's
/// <see cref="TapHoleProfile.RefillMlPerSecond"/> and is forgotten once full again, or once its cell stops being a hole
/// (felled, broken, replaced). A tap is a held right-click with a sap extractor on a hole: while its player keeps the
/// button down, the extractor in the main hand, the same container in the offhand and the aim on that hole, latex runs
/// at <see cref="TappingConfig.DrainMlPerSecond"/> from that very hole into the container
/// (<see cref="LiquidVessels.Fill"/>); letting go, looking away, a full container or a dry hole stops it and keeps what
/// has flowed. Authoritative in singleplayer and on the server, saved with the stations and sent in the station
/// snapshot; a client's copy only mirrors the holes' amounts. An unloaded hole freezes. Main thread only.
/// </summary>
public sealed class TapManager
{
    private sealed class Tap
    {
        public required PlayerContext? Source;
        public required (int X, int Y, int Z) Cell;
        public required int Face;
        public required int Container;
        public float Carry;
        public bool Flowing;
    }

    private readonly Dictionary<(int X, int Y, int Z), float> _left = new();
    private readonly List<(int X, int Y, int Z)> _stale = [];
    private readonly List<Tap> _taps = [];

    /// <summary>Whether any hole is drained, for the station broadcast's early-out.</summary>
    public bool HasAny => _left.Count > 0;

    /// <summary>Latex left in the hole at a cell of wood <paramref name="hole"/>: the stored amount, or a full hole.</summary>
    public float LeftMl(int x, int y, int z, TapHoleProfile hole) =>
        _left.TryGetValue((x, y, z), out var left) ? left : hole.CapacityMl;

    /// <summary>Whether the hole at a cell gives nothing until it fills again.</summary>
    public bool IsDry(int x, int y, int z, TapHoleProfile hole) => LeftMl(x, y, z, hole) < TappingConfig.DryBelowMl;

    /// <summary>
    /// Binds a tap of <paramref name="player"/>'s held extractor to the hole on side <paramref name="face"/> of the cell,
    /// draining into the container now in its offhand (which the caller has judged). One tap a player: a new one
    /// replaces the old. <paramref name="source"/> names a player other than the one <see cref="Update"/> is handed
    /// (a server's connected player), null for that local one.
    /// </summary>
    public void Start(PlayerContext player, (int X, int Y, int Z) cell, int face, PlayerContext? source)
    {
        _taps.RemoveAll(t => t.Source == source);
        _taps.Add(new Tap
        {
            Source = source,
            Cell = cell,
            Face = face,
            Container = player.Inventory.OffhandToolInstance,
        });
    }

    /// <summary>The hole <paramref name="source"/> drains right now (bound and running) and its side, or null: what the
    /// others are shown that player tapping. Null names the local player of a singleplayer world.</summary>
    public (int X, int Y, int Z, int Face)? FlowingHoleOf(PlayerContext? source)
    {
        foreach (var tap in _taps)
            if (tap.Flowing && tap.Source == source)
                return (tap.Cell.X, tap.Cell.Y, tap.Cell.Z, tap.Face);
        return null;
    }

    /// <summary>
    /// One frame: runs every tap against its player (<paramref name="local"/> for a tap with no other source), then fills
    /// the drained holes back up and forgets those that are full or no hole any more.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, PlayerContext local, float reach)
    {
        if (deltaTime <= 0f) return;
        for (var i = _taps.Count - 1; i >= 0; i--)
            if (!Run(_taps[i], deltaTime, chunks, _taps[i].Source ?? local, reach))
                _taps.RemoveAt(i);
        Refill(deltaTime, chunks);
    }

    // Runs one tap for a frame; false once it ended (its button let go, its tool or container gone, the container full,
    // the hole dry or gone), keeping what flowed
    private bool Run(Tap tap, float deltaTime, ChunkManager chunks, PlayerContext player, float reach)
    {
        tap.Flowing = false;
        var inventory = player.Inventory;
        var (x, y, z) = tap.Cell;
        if (!player.Present || !player.UseHeld || inventory.MainHandItem?.UseAction != ItemUseAction.TapSap
            || !inventory.OffhandUsable || inventory.OffhandToolInstance != tap.Container
            || !chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id]?.TapHole is not { } hole
            || TapHoles.FaceAt(chunks, x, y, z) != tap.Face
            || Vector3.Distance(player.Eye, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) > reach)
            return false;

        // Looking away holds the tap where it is: latex runs again as soon as the aim is back on the hole
        if (!AimsAt(player, chunks, tap, reach)) return true;
        var left = LeftMl(x, y, z, hole);
        var stack = inventory.GetToolStack(tap.Container);
        if (left < 1f || stack == null
            || LiquidVessels.Judge(stack.Item, stack, hole.MaterialId, out var room, out _) != VesselVerdict.Takes)
            return false;

        tap.Flowing = true;
        tap.Carry += TappingConfig.DrainMlPerSecond * deltaTime;
        var want = Math.Min((int)tap.Carry, Math.Min((int)left, room));
        if (want <= 0) return true;
        var taken = LiquidVessels.Fill(inventory, tap.Container, hole.MaterialId, want);
        tap.Carry -= taken;
        _left[(x, y, z)] = left - taken;
        return taken > 0;
    }

    private static bool AimsAt(PlayerContext player, ChunkManager chunks, Tap tap, float reach) =>
        player.Raycast(reach, chunks, out var hit, out var normal)
        && VoxelCoords.BlockCellOf(hit) == tap.Cell && TapHoles.FaceOfNormal(normal) == tap.Face;

    private void Refill(float deltaTime, ChunkManager chunks)
    {
        if (_left.Count == 0) return;
        _stale.Clear();
        foreach (var (key, left) in _left)
        {
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)) continue;
            if (BlockType.ById[id]?.TapHole is not { } hole || TapHoles.FaceAt(chunks, key.X, key.Y, key.Z) < 0
                || left + hole.RefillMlPerSecond * deltaTime >= hole.CapacityMl)
            {
                _stale.Add(key);
                continue;
            }
            _left[key] = left + hole.RefillMlPerSecond * deltaTime;
        }
        foreach (var key in _stale)
            _left.Remove(key);
    }

    /// <summary>A client's frame: the mirrored holes fill on between the server's snapshots, never past full.</summary>
    public void Animate(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f || _left.Count == 0) return;
        foreach (var key in _left.Keys.ToArray())
        {
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _) || BlockType.ById[id]?.TapHole is not { } hole)
                continue;
            _left[key] = Math.Min(hole.CapacityMl, _left[key] + hole.RefillMlPerSecond * deltaTime);
        }
    }

    /// <summary>Every drained hole, for <c>stations.json</c> (at most <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.TapHoleData> Capture() =>
        _left.Take(StationNetCodec.MaxEntries).Select(entry => new StationSaveData.TapHoleData
        {
            Cell = [entry.Key.X, entry.Key.Y, entry.Key.Z],
            LeftMl = entry.Value,
        }).ToList();

    /// <summary>Adds the holes saved by <see cref="Capture"/> to an empty registry; an entry with a bad cell or amount is
    /// dropped, and the count of those is returned. A hole whose cell is no hole any more is swept on its first frame.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.TapHoleData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key) || !float.IsFinite(data.LeftMl)
                || data.LeftMl < 0f)
            {
                skipped++;
                continue;
            }
            _left[key] = data.LeftMl;
        }
        return skipped;
    }

    /// <summary>Writes every drained hole: its cell and what it has left.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = Math.Min(_left.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var ((x, y, z), left) in _left)
        {
            if (count-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write(left);
        }
    }

    /// <summary>Replaces the mirrored holes with what <see cref="WriteNet"/> wrote, refusing a negative or non-finite
    /// amount.</summary>
    internal void ReadNet(PacketReader reader)
    {
        _left.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var left = StationNetCodec.ReadFinite(reader);
            if (left < 0f) throw new InvalidDataException("tap hole with a negative amount");
            _left[cell] = left;
        }
    }
}
