using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Lanterns;

/// <summary>Authoritative placed lantern ownership, access, ticking and persistence. Unloaded lanterns pause. A lantern
/// cell with no entry was generated (a structure's lantern, never touched): it is stocked with one fragile everfuel
/// (<see cref="FragileFuel"/>) the first time it is opened or a periodic sweep of the loaded chunks finds it
/// (<see cref="StockUnclaimed"/>), and that fuel vanishes whenever it would leave the lantern.</summary>
public sealed class LanternManager
{
    private readonly Dictionary<(int X, int Y, int Z), ItemStack> _placed = new();
    private readonly List<(int X, int Y, int Z)> _stale = [];
    // The live chunks the stocking sweep has already looked through; a chunk loaded again is a new object, swept anew
    private HashSet<Chunk> _swept = [];
    private HashSet<Chunk> _sweepScratch = [];
    private float _sweepIn;
    public ItemStack? Peek((int X, int Y, int Z) cell) => _placed.GetValueOrDefault(cell);

    public ItemStack? Open(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) || !LanternState.IsLantern(id)) return null;
        return _placed.TryGetValue(cell, out var stack) ? stack : Stock(cell, id);
    }

    // A generated lantern's first entry: lit by one fragile everfuel
    private ItemStack Stock((int X, int Y, int Z) cell, ushort id)
    {
        var stack = new ItemStack(0, id);
        stack.Set(new LanternComponent(FragileFuel.Stocked()));
        _placed.Add(cell, stack);
        return stack;
    }

    /// <summary>
    /// Stocks every lantern of the loaded chunks that has no entry yet (a generated one, see the class summary), once per
    /// chunk load; a chunk whose palette holds no lantern is skipped without reading its cells. Authoritative only.
    /// </summary>
    internal void StockUnclaimed(ChunkManager chunks)
    {
        using var _ = TraceRecorder.Zone("lanterns.sweep");
        _sweepScratch.Clear();
        // The live table, not Values: that one locks every bucket and copies the whole ring into a fresh list each sweep
        foreach (var (_, chunk) in chunks.Chunks.Packed)
        {
            if (!chunk.IsBlockDataReady) continue;
            _sweepScratch.Add(chunk);
            if (_swept.Contains(chunk) || !HoldsLantern(chunk)) continue;
            int x0 = (int)chunk.Position.X * Chunk.Size, y0 = chunk.LowerBoundY, z0 = (int)chunk.Position.Z * Chunk.Size;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = chunk.Storage.Get(Chunk.Idx(x, y, z));
                var cell = (x0 + x, y0 + y, z0 + z);
                if (LanternState.IsLantern(id) && !_placed.ContainsKey(cell)) Stock(cell, id);
            }
        }
        (_swept, _sweepScratch) = (_sweepScratch, _swept);
    }

    private static bool HoldsLantern(Chunk chunk)
    {
        foreach (var id in chunk.Storage.IdSpan)
            if (LanternState.IsLantern(id)) return true;
        return false;
    }

    public LanternState? Resolve(PlayerContext player, ChunkManager chunks, int instance, (int X, int Y, int Z) cell)
    {
        if (!player.Present || player.Health?.IsDead == true) return null;
        if (instance > 0)
        {
            if (player.Inventory.SelectedToolInstance == instance) return LanternState.Held(player.Inventory);
            return player.Inventory.OffhandToolInstance == instance ? LanternState.OffhandHeld(player.Inventory) : null;
        }
        return ChestAccess.InReach(player.Eye, cell.X, cell.Y, cell.Z, World.InteractionReach)
            ? LanternState.Of(Open(chunks, cell)) : null;
    }

    /// <summary>Transfers ownership on placement, including creative: a fueled lantern is never cloned for free.</summary>
    public void Place(Inventory inventory, Vector3 cell)
    {
        var stack = inventory.GetToolStack(inventory.SelectedToolInstance);
        if (LanternState.Of(stack) == null) return;
        _placed[cell.BlockCell()] = stack!.CloneAs(0);
        inventory.RemoveTool(stack.InstanceId);
    }

    /// <summary>Removes the lantern at <paramref name="cell"/> from the world's care (lifted, broken or gone) and returns it,
    /// its fragile fuel deleted (<see cref="FragileFuel.Strip"/>): that fuel never leaves its lantern's cell.</summary>
    public ItemStack? Take((int X, int Y, int Z) cell)
    {
        if (!_placed.Remove(cell, out var stack)) return null;
        if (LanternState.Of(stack) is { } state) FragileFuel.Strip(state.Storage);
        return stack;
    }

    internal void UpdateHeld(float seconds, World world, bool serverMode)
    {
        if (!serverMode && !world.LocalPlayer.LocalContext().Health!.IsDead) AdvanceHeld(world.Inventory, seconds);
        foreach (var holder in world.ServerPlayers)
            if (!holder.IsDead && AdvanceHeld(holder.Inventory, seconds))
                holder.InventoryChanged = true;
    }

    // Burns the fuel of the lantern in each hand; one lantern shown in both hands burns once
    private static bool AdvanceHeld(Inventory inventory, float seconds)
    {
        var main = LanternState.Held(inventory);
        var off = LanternState.OffhandHeld(inventory);
        main?.Advance(seconds);
        if (off != null && off != main) off.Advance(seconds);
        return main != null || off != null;
    }

    /// <summary>Claims a broken lantern's one complete drop so a later stale sweep cannot duplicate it.</summary>
    internal bool DropRemoved(ushort id, Vector3 cell, DropManager drops)
    {
        if (!LanternState.IsLantern(id)) return false;
        drops.SpawnInstance(Take(cell.BlockCell()) ?? new ItemStack(0, id), cell + new Vector3(.5f));
        return true;
    }

    public void Update(float seconds, ChunkManager chunks, DropManager drops)
    {
        if ((_sweepIn -= seconds) <= 0f)
        {
            _sweepIn = LanternConfig.StockSweepSeconds;
            StockUnclaimed(chunks);
        }

        _stale.Clear();
        foreach (var (cell, stack) in _placed)
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) continue;
            if (!LanternState.IsLantern(id)) { _stale.Add(cell); continue; }
            LanternState.Of(stack)!.Advance(seconds);
        }
        foreach (var cell in _stale)
            if (Take(cell) is { } stack) drops.SpawnInstance(stack, new Vector3(cell.X + .5f, cell.Y + .5f, cell.Z + .5f));
    }

    public void AppendLights(ChunkManager chunks, List<Effects.Lighting.FireLight> lights)
    {
        foreach (var (cell, stack) in _placed)
            if (IsLit(chunks, cell, stack))
                lights.Add(Effects.Lighting.FireLight.Warm(new Vector3(cell.X, cell.Y - .5f, cell.Z)));
    }

    /// <summary>Adds the cell of every placed lantern that burns (fueled and still standing) to <paramref name="cells"/>.</summary>
    public void AppendLitCells(ChunkManager chunks, List<(int X, int Y, int Z)> cells)
    {
        foreach (var (cell, stack) in _placed)
            if (IsLit(chunks, cell, stack))
                cells.Add(cell);
    }

    private static bool IsLit(ChunkManager chunks, (int X, int Y, int Z) cell, ItemStack stack) =>
        LanternState.Of(stack)!.HasFuel && chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)
        && LanternState.IsLantern(id);

    /// <summary>Whether the item in either hand emits, derived solely from owned state.</summary>
    public static bool Emits(Inventory inventory) => EmitsFrom(inventory, offhand: false) || EmitsFrom(inventory, offhand: true);

    /// <summary>Whether the item in one hand emits (see <see cref="Emits"/>).</summary>
    public static bool EmitsFrom(Inventory inventory, bool offhand)
    {
        // A two-handed item in the main hand leaves the offhand's lantern or torch dark
        if (offhand && !inventory.OffhandUsable) return false;
        using var hand = inventory.UseHand(offhand);
        return inventory.SelectedCount > 0
            && (LanternState.Held(inventory) is { } lantern ? lantern.HasFuel
                : BlockType.ById[inventory.SelectedBlockId]?.LightEmission > 0);
    }

    public List<LanternData> Capture()
    {
        var data = new List<LanternData>();
        foreach (var (cell, stack) in _placed)
        {
            var entry = LanternCodec.Export(LanternState.Of(stack)!);
            entry.Cell = [cell.X, cell.Y, cell.Z];
            entry.Block = SaveNames.NameOf(stack.DefinitionId);
            data.Add(entry);
        }
        return data;
    }

    /// <summary>Restores placed lanterns; skips and counts null rows while keeping non-null rows strict.</summary>
    public int Restore(IReadOnlyList<LanternData>? data)
    {
        if (data == null) return 0;
        var skipped = 0;
        foreach (var entry in data)
        {
            if (entry == null)
            {
                skipped++;
                continue;
            }
            if (!StationSaveCodec.TryCell(entry.Cell, out var cell) || !SaveNames.TryResolve(entry.Block, out var id)
                || !LanternState.IsLantern(id)) throw new System.IO.InvalidDataException("Invalid saved lantern");
            var stack = new ItemStack(0, id);
            stack.Set(new LanternComponent(LanternCodec.Import(entry)));
            if (!_placed.TryAdd(cell, stack)) throw new System.IO.InvalidDataException("Duplicate saved lantern");
        }
        return skipped;
    }

    public void WriteNet(PacketWriter writer) => writer.WriteBytes(JsonSerializer.SerializeToUtf8Bytes(Capture()));
    public void ReadNet(PacketReader reader)
    {
        var next = new LanternManager();
        next.Restore(JsonSerializer.Deserialize<List<LanternData>>(reader.ReadBytes()));
        _placed.Clear();
        foreach (var pair in next._placed) _placed.Add(pair.Key, pair.Value);
    }
}
