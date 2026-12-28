using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for campfires: lit branch piles with a per-branch burn timer.
/// A max-count branch pile is the unlit firepit; igniting it adds an entry here (the
/// "fire" toggle) without touching block ids or the state byte, so meshing is unaffected.
/// Every <see cref="BurnSeconds"/> the fire consumes one branch and pops ash, staying lit
/// until the last branch burns out (which clears the block). A burning pile can be fed
/// back up with branches while it still has at least one left.
/// Main thread only, like the other managers.
/// </summary>
public sealed class CampfireManager : IBurningCells
{
    public const float BurnSeconds = 30f;
    public const int AshPerExtinguish = 4;

    public const int MaxCookSlots = 4;

    public static readonly Vector3[] SlotOffsets =
    [
        new(-0.25f, 0.55f, -0.25f),
        new(0.25f, 0.55f, -0.25f),
        new(-0.25f, 0.55f, 0.25f),
        new(0.25f, 0.55f, 0.25f),
    ];

    public sealed class CookSlot
    {
        public ushort InputId;
        public ushort OutputId;
        public int OutputCount;
        public float TimeLeft;
        public float TotalTime;
        public bool IsDone;
    }

    private readonly Dictionary<(int X, int Y, int Z), float> _lit = new();
    private readonly Dictionary<(int X, int Y, int Z), List<CookSlot>> _cooking = new();
    private readonly List<(int X, int Y, int Z)> _scratch = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<Vector3> _cells = new();
    private readonly List<ushort> _collected = new();

    public int LitCount => _lit.Count;

    public IReadOnlyList<Vector3> LitCells => _cells;

    public bool IsLit(int x, int y, int z) => _lit.ContainsKey((x, y, z));

    /// <summary>Seconds left on the branch burning in the pile at a cell, or null when it is not lit.</summary>
    public float? BurnLeftAt(int x, int y, int z) => _lit.TryGetValue((x, y, z), out var left) ? left : null;

    // A resting body's feet can sit a float short of the cell edge they stand on; this much still counts as in the cell
    private const float FeetTolerance = 0.05f;

    /// <summary>
    /// Whether a body with its feet at (<paramref name="x"/>, <paramref name="feetY"/>, <paramref name="z"/>) and
    /// half-width <paramref name="radius"/> stands in a lit campfire: the pile in the cell its feet are in, under any
    /// cell of its footprint. A pile is not solid, so a body stands in it rather than on it; a pile beside the body, or
    /// one a block below its feet, does not count. The one rule for the player and every mob.
    /// </summary>
    public bool IsBodyInLit(float x, float feetY, float z, float radius)
    {
        if (_lit.Count == 0) return false;
        var y = (int)MathF.Floor(feetY + FeetTolerance);
        var minX = (int)MathF.Floor(x - radius);
        var maxX = (int)MathF.Floor(x + radius);
        var minZ = (int)MathF.Floor(z - radius);
        var maxZ = (int)MathF.Floor(z + radius);
        for (var cx = minX; cx <= maxX; cx++)
            for (var cz = minZ; cz <= maxZ; cz++)
                if (IsLit(cx, y, cz)) return true;
        return false;
    }

    bool IBurningCells.IsBurning(int x, int y, int z) => IsLit(x, y, z);

    bool IBurningCells.Touches(float x, float feetY, float z, float radius, float height) => IsBodyInLit(x, feetY, z, radius);

    public bool Ignite(int x, int y, int z) => Ignite(x, y, z, BurnSeconds);

    /// <summary>Lights the pile with its first branch burning <paramref name="firstBranchSeconds"/> (a goblin camp's
    /// fire lasts the night); the rest burn <see cref="BurnSeconds"/> each. False when it already burns.</summary>
    public bool Ignite(int x, int y, int z, float firstBranchSeconds)
    {
        var key = (x, y, z);
        if (_lit.ContainsKey(key)) return false;
        _lit[key] = firstBranchSeconds;
        RefreshCells();
        return true;
    }

    public void NotifyBlockRemoved(int x, int y, int z, DropManager? drops = null)
    {
        var key = (x, y, z);
        if (_lit.Remove(key))
            RefreshCells();
        if (drops != null)
            DropCooking(key, drops);
        else
            _cooking.Remove(key);
    }

    public IReadOnlyList<CookSlot>? CookingAt(int x, int y, int z) =>
        _cooking.TryGetValue((x, y, z), out var slots) ? slots : null;

    public bool TryPlaceFood(int x, int y, int z, ushort inputId)
    {
        if (!IsLit(x, y, z)) return false;
        var recipe = ContentRegistry.CookRecipeForInput(inputId);
        if (recipe == null) return false;
        var key = (x, y, z);
        if (!_cooking.TryGetValue(key, out var slots))
        {
            slots = new List<CookSlot>(MaxCookSlots);
            _cooking[key] = slots;
        }
        if (slots.Count >= MaxCookSlots) return false;
        slots.Add(new CookSlot
        {
            InputId = inputId,
            OutputId = recipe.ResultId,
            OutputCount = recipe.ResultCount,
            TimeLeft = recipe.CookSeconds,
            TotalTime = recipe.CookSeconds,
            IsDone = false,
        });
        return true;
    }

    public IReadOnlyList<ushort> CollectFinished(int x, int y, int z)
    {
        _collected.Clear();
        if (!_cooking.TryGetValue((x, y, z), out var slots)) return _collected;
        for (var i = slots.Count - 1; i >= 0; i--)
        {
            if (!slots[i].IsDone) continue;
            for (var n = 0; n < slots[i].OutputCount; n++)
                _collected.Add(slots[i].OutputId);
            slots.RemoveAt(i);
        }
        if (slots.Count == 0)
            _cooking.Remove((x, y, z));
        return _collected;
    }

    /// <summary>Takes the food not cooked yet off the fire, raw, into <paramref name="output"/>; what is done stays.</summary>
    public void TakeInputs(int x, int y, int z, List<ushort> output)
    {
        if (!_cooking.TryGetValue((x, y, z), out var slots)) return;
        output.AddRange(slots.Where(slot => !slot.IsDone).Select(slot => slot.InputId));
        slots.RemoveAll(slot => !slot.IsDone);
        if (slots.Count == 0) _cooking.Remove((x, y, z));
    }

    public IEnumerable<(Vector3 Cell, int Slot, ushort ItemId, bool Done, float Progress)> CookingView()
    {
        foreach (var (key, slots) in _cooking)
        {
            var cell = new Vector3(key.X, key.Y, key.Z);
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var shown = slot.IsDone ? slot.OutputId : slot.InputId;
                var progress = slot.TotalTime > 0f
                    ? 1f - MathUtils.Clamp01(slot.TimeLeft / slot.TotalTime)
                    : 1f;
                yield return (cell, i, shown, slot.IsDone, progress);
            }
        }
    }

    public void Update(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (deltaTime <= 0f || _lit.Count == 0) return;
        _scratch.Clear();
        _stale.Clear();
        foreach (var (key, remaining) in _lit)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _)
                || BlockType.ById[id]?.Renderer != BlockRenderer.BranchPile)
            {
                _stale.Add(key);
                continue;
            }
            var left = remaining - deltaTime;
            if (left <= 0f)
                _scratch.Add(key);
            else
                _lit[key] = left;
        }
        foreach (var key in _stale)
        {
            _lit.Remove(key);
            DropCooking(key, drops);
        }
        foreach (var key in _scratch)
            ConsumeBranch(key.X, key.Y, key.Z, chunks, drops);
        if (_lit.Count > 0)
            ProgressCooking(deltaTime);
        if (_scratch.Count > 0 || _stale.Count > 0)
            RefreshCells();
    }

    private void ProgressCooking(float deltaTime)
    {
        foreach (var (key, slots) in _cooking)
        {
            if (!_lit.ContainsKey(key)) continue;
            foreach (var slot in slots)
            {
                if (slot.IsDone) continue;
                slot.TimeLeft -= deltaTime;
                if (slot.TimeLeft <= 0f)
                {
                    slot.TimeLeft = 0f;
                    slot.IsDone = true;
                }
            }
        }
    }

    private void DropCooking((int X, int Y, int Z) key, DropManager drops)
    {
        if (!_cooking.TryGetValue(key, out var slots)) return;
        _cooking.Remove(key);
        var cell = new Vector3(key.X, key.Y, key.Z);
        foreach (var slot in slots)
        {
            if (slot.IsDone)
            {
                drops.Spawn(slot.OutputId, cell, slot.OutputCount);
            }
            else
            {
                drops.Spawn(slot.InputId, cell);
            }
        }
    }

    /// <summary>
    /// Burns one branch off a lit pile and pops <see cref="AshPerExtinguish"/> ash. A pile
    /// with branches left stays lit on a fresh timer; the last branch clears the block and
    /// the fire goes out.
    /// </summary>
    private void ConsumeBranch(int x, int y, int z, ChunkManager chunks, DropManager drops)
    {
        _lit.Remove((x, y, z));
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return;
        var pile = BlockType.ById[id];
        if (pile == null || pile.Renderer != BlockRenderer.BranchPile) return;
        var count = BranchPileGenerator.CountWithState(state, pile.StackMax);
        var chunk = chunks.ChunkAt(x, y, z);
        if (chunk == null) return;
        var cell = new Vector3(x, y, z);
        if (count > 1)
        {
            chunk.SetStateAt(cell, (byte)(count - 1), chunks);
            _lit[(x, y, z)] = BurnSeconds;
        }
        else
        {
            chunk.RemoveBlockAt(cell, chunks);
            DropCooking((x, y, z), drops);
        }
        try
        {
            var ash = ContentRegistry.RequireItem("ash").Id;
            drops.Spawn(ash, cell, AshPerExtinguish);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void RefreshCells()
    {
        _cells.Clear();
        foreach (var (x, y, z) in _lit.Keys)
            _cells.Add(new Vector3(x, y, z));
    }

    /// <summary>Every lit pile and every cooking pile by content name, for <c>stations.json</c>
    /// (at most <see cref="StationNetCodec.MaxEntries"/>). A slot whose item has no save name is skipped.</summary>
    internal List<StationSaveData.CampfireData> Capture()
    {
        var result = new List<StationSaveData.CampfireData>();
        var keys = new HashSet<(int X, int Y, int Z)>(_lit.Keys);
        keys.UnionWith(_cooking.Keys);
        foreach (var key in keys)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            var data = new StationSaveData.CampfireData
            {
                Cell = [key.X, key.Y, key.Z],
                Lit = _lit.TryGetValue(key, out var burn),
                BurnLeft = burn,
            };
            if (_cooking.TryGetValue(key, out var slots))
            {
                data.Slots = [];
                foreach (var slot in slots)
                {
                    if (SaveNames.NameOf(slot.InputId) is not { } input
                        || SaveNames.NameOf(slot.OutputId) is not { } output)
                        continue;
                    data.Slots.Add(new StationSaveData.CookSlotData
                    {
                        Input = input,
                        Output = output,
                        Count = slot.OutputCount,
                        TimeLeft = slot.TimeLeft,
                        TotalTime = slot.TotalTime,
                        Done = slot.IsDone,
                    });
                }
            }
            result.Add(data);
        }
        return result;
    }

    /// <summary>Adds the piles saved by <see cref="Capture"/> to an empty registry. Entries with
    /// a bad cell or a name that no longer resolves are dropped; returns how many were.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.CampfireData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key))
            {
                skipped++;
                continue;
            }
            if (data.Lit && float.IsFinite(data.BurnLeft))
                _lit[key] = Math.Min(data.BurnLeft, BurnSeconds);
            var slots = new List<CookSlot>(MaxCookSlots);
            foreach (var s in data.Slots ?? [])
            {
                if (slots.Count >= MaxCookSlots) break;
                if (s == null || !SaveNames.TryResolve(s.Input, out var input) || !SaveNames.TryResolve(s.Output, out var output)
                    || !float.IsFinite(s.TimeLeft) || !float.IsFinite(s.TotalTime))
                {
                    skipped++;
                    continue;
                }
                slots.Add(new CookSlot
                {
                    InputId = input,
                    OutputId = output,
                    OutputCount = Math.Clamp(s.Count, 0, byte.MaxValue),
                    TimeLeft = Math.Max(0f, s.TimeLeft),
                    TotalTime = Math.Max(0f, s.TotalTime),
                    IsDone = s.Done,
                });
            }
            if (slots.Count > 0)
                _cooking[key] = slots;
        }
        RefreshCells();
        return skipped;
    }

    /// <summary>Writes every lit pile (with its burn timer) and every cooking slot, for the
    /// station broadcast (<see cref="StationNetCodec"/>).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftLit = Math.Min(_lit.Count, StationNetCodec.MaxEntries);
        writer.Write(leftLit);
        foreach (var ((x, y, z), left) in _lit)
        {
            if (leftLit-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write(left);
        }

        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftCooking = Math.Min(_cooking.Count, StationNetCodec.MaxEntries);
        writer.Write(leftCooking);
        foreach (var ((x, y, z), slots) in _cooking)
        {
            if (leftCooking-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)slots.Count);
            foreach (var slot in slots)
            {
                writer.WriteId(slot.InputId);
                writer.WriteId(slot.OutputId);
                writer.Write((byte)Math.Clamp(slot.OutputCount, 0, byte.MaxValue));
                writer.Write(slot.TimeLeft);
                writer.Write(slot.TotalTime);
                writer.Write(slot.IsDone);
            }
        }
    }

    /// <summary>Replaces every lit pile and cooking slot with a snapshot written by
    /// <see cref="WriteNet"/>: a multiplayer client's display-only mirror of the server's fires.</summary>
    internal void ReadNet(PacketReader reader)
    {
        _lit.Clear();
        _cooking.Clear();
        var lit = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < lit; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            _lit[key] = StationNetCodec.ReadFinite(reader);
        }

        var cooking = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < cooking; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var count = reader.ReadByte();
            if (count > MaxCookSlots)
                throw new System.IO.InvalidDataException($"campfire with {count} cooking slots");
            var slots = new List<CookSlot>(MaxCookSlots);
            for (var s = 0; s < count; s++)
            {
                slots.Add(new CookSlot
                {
                    InputId = BlockTables.RequireAssigned(reader.ReadId()),
                    OutputId = BlockTables.RequireAssigned(reader.ReadId()),
                    OutputCount = reader.ReadByte(),
                    TimeLeft = StationNetCodec.ReadFinite(reader),
                    TotalTime = StationNetCodec.ReadFinite(reader),
                    IsDone = reader.ReadBool(),
                });
            }
            if (slots.Count > 0)
                _cooking[key] = slots;
        }
        RefreshCells();
    }
}
