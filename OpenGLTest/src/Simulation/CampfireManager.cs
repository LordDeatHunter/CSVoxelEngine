using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Simulation;

/// <summary>
/// Block-entity registry for campfires: lit branch piles with a per-branch burn timer.
/// A max-count branch pile is the unlit firepit; igniting it adds an entry here (the
/// "fire" toggle) without touching block ids or the state byte, so meshing is unaffected.
/// Every <see cref="BurnSeconds"/> the fire consumes its top branch, which has charred black by then, staying lit
/// until the last branch burns out (which clears the block). The burnt branch crumbles for
/// <see cref="CampfireConfig.CrumbleSeconds"/> and then leaves its ash. A burning pile can be fed
/// back up with branches while it still has at least one left (<see cref="BurningPile"/>).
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

    // More sticks than any pile holds, for what a frame or a save may name
    private const int MaxSticks = 16;

    private readonly record struct Crumble(int Stick, float Left);

    private readonly Dictionary<(int X, int Y, int Z), BurningPile> _lit = new();
    // The burnt-through sticks falling apart, already out of their piles' cells
    private readonly Dictionary<(int X, int Y, int Z), Crumble> _crumbling = new();
    private readonly Dictionary<(int X, int Y, int Z), List<CookSlot>> _cooking = new();
    private readonly List<(int X, int Y, int Z)> _scratch = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<Vector3> _cells = new();
    private readonly List<ushort> _collected = new();

    public int LitCount => _lit.Count;

    public IReadOnlyList<Vector3> LitCells => _cells;

    public bool IsLit(int x, int y, int z) => _lit.ContainsKey((x, y, z));

    /// <summary>Seconds the pile of <paramref name="branches"/> branches at a cell still burns, or null when it is not lit.</summary>
    public float? FuelSecondsAt(int x, int y, int z, int branches) =>
        _lit.TryGetValue((x, y, z), out var pile) ? pile.SecondsLeft(branches) : null;

    /// <summary>Whether <see cref="CharredView"/> or <see cref="CrumblingView"/> has anything to show.</summary>
    public bool HasBurntSticks => _lit.Count > 0 || _crumbling.Count > 0;

    /// <summary>Every stick that has burned and still lies in a lit pile: its index from the floor and how far it is
    /// charred, 0 fresh .. 1 black.</summary>
    public IEnumerable<(Vector3 Cell, int Stick, float Charred)> CharredView()
    {
        foreach (var (key, pile) in _lit)
        {
            if (pile.Sticks == 0) continue;
            var cell = new Vector3(key.X, key.Y, key.Z);
            yield return (cell, pile.Sticks - 1, BurningPile.Charred(pile.Left, pile.Full));
            foreach (var (stick, left, full) in pile.Covered)
                yield return (cell, stick, BurningPile.Charred(left, full));
        }
    }

    /// <summary>Every burnt-through stick falling apart, with its progress 0..1.</summary>
    public IEnumerable<(Vector3 Cell, int Stick, float Progress)> CrumblingView()
    {
        foreach (var (key, crumble) in _crumbling)
            yield return (new Vector3(key.X, key.Y, key.Z), crumble.Stick,
                1f - MathUtils.Clamp01(crumble.Left / CampfireConfig.CrumbleSeconds));
    }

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
        _lit[key] = new BurningPile(firstBranchSeconds, firstBranchSeconds);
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
        if (deltaTime <= 0f) return;
        UpdateCrumbling(deltaTime, chunks, drops);
        if (_lit.Count == 0) return;
        _scratch.Clear();
        _stale.Clear();
        foreach (var (key, pile) in _lit)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out var state)
                || BlockType.ById[id] is not { Renderer: BlockRenderer.BranchPile } type)
            {
                _stale.Add(key);
                continue;
            }
            pile.Fit(BranchPileGenerator.CountWithState(state, type.StackMax));
            pile.Left -= deltaTime;
            if (pile.Left <= 0f)
                _scratch.Add(key);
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

    /// <summary>A client's crumbling sticks fall on between the server's snapshots, which alone end them.</summary>
    public void Animate(float deltaTime)
    {
        if (_crumbling.Count == 0) return;
        foreach (var (key, crumble) in _crumbling)
            _crumbling[key] = crumble with { Left = Math.Max(0f, crumble.Left - deltaTime) };
    }

    private void UpdateCrumbling(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (_crumbling.Count == 0) return;
        foreach (var (key, crumble) in _crumbling)
        {
            // Out in unloaded land the ash waits, like the fire
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            var left = crumble.Left - deltaTime;
            if (left > 0f)
            {
                _crumbling[key] = crumble with { Left = left };
                continue;
            }
            _crumbling.Remove(key);
            DropAsh(key, drops);
        }
    }

    private static void DropAsh((int X, int Y, int Z) key, DropManager drops)
    {
        try
        {
            drops.Spawn(ContentRegistry.RequireItem("ash").Id, new Vector3(key.X, key.Y, key.Z), AshPerExtinguish);
        }
        catch (InvalidOperationException)
        {
        }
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
    /// Burns the top branch off a lit pile, which starts to crumble into <see cref="AshPerExtinguish"/> ash. A pile
    /// with branches left stays lit on the next one; the last branch clears the block and
    /// the fire goes out.
    /// </summary>
    private void ConsumeBranch(int x, int y, int z, ChunkManager chunks, DropManager drops)
    {
        _lit.Remove((x, y, z), out var fire);
        if (fire == null || !chunks.TryGetCell(x, y, z, out var id, out var state)) return;
        var pile = BlockType.ById[id];
        if (pile == null || pile.Renderer != BlockRenderer.BranchPile) return;
        var count = BranchPileGenerator.CountWithState(state, pile.StackMax);
        var chunk = chunks.ChunkAt(x, y, z);
        if (chunk == null) return;
        var cell = new Vector3(x, y, z);
        if (count > 1)
        {
            chunk.SetStateAt(cell, (byte)(count - 1), chunks);
            fire.Fit(count - 1);
            _lit[(x, y, z)] = fire;
        }
        else
        {
            chunk.RemoveBlockAt(cell, chunks);
            DropCooking((x, y, z), drops);
        }
        // One long step can burn through a stick while the last one still falls: that one's ash comes now
        if (_crumbling.ContainsKey((x, y, z))) DropAsh((x, y, z), drops);
        _crumbling[(x, y, z)] = new Crumble(count - 1, CampfireConfig.CrumbleSeconds);
    }

    private void RefreshCells()
    {
        _cells.Clear();
        foreach (var (x, y, z) in _lit.Keys)
            _cells.Add(new Vector3(x, y, z));
    }

    /// <summary>Every lit, crumbling and cooking pile by content name, for <c>stations.json</c>
    /// (at most <see cref="StationNetCodec.MaxEntries"/>). A slot whose item has no save name is skipped.</summary>
    internal List<StationSaveData.CampfireData> Capture()
    {
        var result = new List<StationSaveData.CampfireData>();
        var keys = new HashSet<(int X, int Y, int Z)>(_lit.Keys);
        keys.UnionWith(_cooking.Keys);
        keys.UnionWith(_crumbling.Keys);
        foreach (var key in keys)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            var data = new StationSaveData.CampfireData
            {
                Cell = [key.X, key.Y, key.Z],
                Lit = _lit.TryGetValue(key, out var pile),
                BurnLeft = pile?.Left ?? 0f,
                Sticks = pile?.Sticks ?? 0,
            };
            if (pile is { Covered.Count: > 0 })
                data.Covered = pile.Covered.Select(s => new StationSaveData.ScorchedStickData { Stick = s.Stick, BurnLeft = s.Left })
                    .ToList();
            if (_crumbling.TryGetValue(key, out var crumble))
                data.Crumbling = new StationSaveData.ScorchedStickData { Stick = crumble.Stick, BurnLeft = crumble.Left };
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
                _lit[key] = RestorePile(data);
            if (IsStick(data.Crumbling))
                _crumbling[key] = new Crumble(data.Crumbling!.Stick, Math.Min(data.Crumbling.BurnLeft, CampfireConfig.CrumbleSeconds));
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

    private static BurningPile RestorePile(StationSaveData.CampfireData data)
    {
        // A save from before the sticks burned one by one names none: the first tick reads the count off the cell
        var pile = new BurningPile(Math.Min(data.BurnLeft, BurnSeconds), BurnSeconds)
        {
            Sticks = Math.Clamp(data.Sticks, 0, MaxSticks),
        };
        foreach (var stick in data.Covered ?? [])
            if (IsStick(stick) && stick!.Stick < pile.Sticks - 1 && (pile.Covered.Count == 0 || pile.Covered[^1].Stick < stick.Stick))
                pile.Covered.Add(new BurningPile.Scorched(stick.Stick, Math.Min(stick.BurnLeft, BurnSeconds), BurnSeconds));
        return pile;
    }

    private static bool IsStick(StationSaveData.ScorchedStickData? stick) =>
        stick is { Stick: >= 0 and < MaxSticks } && float.IsFinite(stick.BurnLeft);

    /// <summary>Writes every lit pile (with its sticks' burn timers), every crumbling stick and every cooking slot, for the
    /// station broadcast (<see cref="StationNetCodec"/>).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        // At most what a client accepts (StationNetCodec.MaxEntries)
        var leftLit = Math.Min(_lit.Count, StationNetCodec.MaxEntries);
        writer.Write(leftLit);
        foreach (var ((x, y, z), pile) in _lit)
        {
            if (leftLit-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)pile.Sticks);
            writer.Write(pile.Left);
            writer.Write(pile.Full);
            writer.Write((byte)pile.Covered.Count);
            foreach (var (stick, left, full) in pile.Covered)
            {
                writer.Write((byte)stick);
                writer.Write(left);
                writer.Write(full);
            }
        }

        var leftCrumbling = Math.Min(_crumbling.Count, StationNetCodec.MaxEntries);
        writer.Write(leftCrumbling);
        foreach (var ((x, y, z), crumble) in _crumbling)
        {
            if (leftCrumbling-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.Write((byte)crumble.Stick);
            writer.Write(crumble.Left);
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
            var sticks = ReadStick(reader);
            var pile = new BurningPile(StationNetCodec.ReadFinite(reader), StationNetCodec.ReadFinite(reader)) { Sticks = sticks };
            var covered = ReadStick(reader);
            for (var s = 0; s < covered; s++)
                pile.Covered.Add(new BurningPile.Scorched(ReadStick(reader), StationNetCodec.ReadFinite(reader),
                    StationNetCodec.ReadFinite(reader)));
            _lit[key] = pile;
        }

        var before = new Dictionary<(int X, int Y, int Z), Crumble>(_crumbling);
        _crumbling.Clear();
        var crumbling = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < crumbling; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var crumble = new Crumble(ReadStick(reader), StationNetCodec.ReadFinite(reader));
            // A snapshot a little behind this client's own clock does not throw the pieces back up
            if (before.TryGetValue(key, out var shown) && shown.Stick == crumble.Stick)
                crumble = crumble with { Left = Math.Min(crumble.Left, shown.Left) };
            _crumbling[key] = crumble;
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

    private static int ReadStick(PacketReader reader)
    {
        var value = reader.ReadByte();
        if (value > MaxSticks) throw new System.IO.InvalidDataException($"campfire stick {value}");
        return value;
    }
}
