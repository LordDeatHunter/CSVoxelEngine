using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Particles;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Smithing;

/// <summary>
/// Block-entity registry for bloomeries, keyed by the structure's anchor cell (the volume's minimum corner): a
/// solid-state iron smelter. Crushed ore (the profile's <see cref="BloomeryProfile.OreId"/>) and fuel are loaded by
/// right-click; a firestarter lights it once it holds both. A lit bloomery cools every second
/// (<see cref="BloomeryRules.Decay"/>) and only its bellows keeps it hot: a body landing on a bellows block set
/// against one of its tuyeres (<see cref="PressBellows"/>) adds heat, more the farther it fell. Ore smelts while the
/// heat is at or over <see cref="BloomeryConfig.BandMin"/> (however hot) and every finished unit is a bloom; under the
/// band the unit's progress runs back, faster the colder the fire (<see cref="BloomeryRules.ProgressRate"/>). Blooms
/// wait in the shaft until an empty hand collects them, glowing hot, and no new ore goes in before then. Its fire also
/// heats cold metal pieces (<see cref="BloomeryState.Heating"/>), whatever its own heat. Iron never melts here, so none of
/// this touches the crucible pipeline.
///
/// <para>
/// Like <see cref="KilnManager"/>, <see cref="Update"/> doubles as the structure's integrity sweep (a blast that takes
/// a cell reverts the rest), and the whole state is saved (<see cref="Capture"/>, <see cref="Restore"/>) and mirrored
/// to clients (<see cref="WriteNet"/>, <see cref="ReadNet"/>). Main thread only.
/// </para>
/// </summary>
public sealed class BloomeryManager
{
    /// <summary>Live state of one bloomery structure.</summary>
    public sealed class BloomeryState
    {
        /// <summary>Block id of the anchor this bloomery was registered with; remembered so the sweep can revert
        /// the structure even when the anchor cell itself is gone.</summary>
        public ushort AnchorId;

        /// <summary>How this bloomery behaves, derived from <see cref="AnchorId"/> (<see cref="ProfileOf"/>); never
        /// saved or sent.</summary>
        public BloomeryProfile Profile = BloomeryProfile.Default;

        /// <summary>Which way the opening points (engine face index 0..3).</summary>
        public int Facing;

        /// <summary>Units of ore waiting to smelt (including the one smelting now).</summary>
        public int Ore;

        /// <summary>Unburnt fuel units waiting in the shaft.</summary>
        public int Fuel;

        /// <summary>Item id of the stored fuel; 0 when there is none.</summary>
        public ushort FuelItemId;

        /// <summary>Seconds one stored unit burns for.</summary>
        public float FuelSeconds;

        /// <summary>Whether the fire is burning.</summary>
        public bool Lit;

        /// <summary>Seconds left on the fuel unit burning now.</summary>
        public float BurnLeft;

        /// <summary>The fire's heat, 0..1 (0 while unlit).</summary>
        public float Heat;

        /// <summary>Seconds the unit smelting now has progressed, 0..<see cref="BloomeryConfig.SecondsPerOre"/>; runs
        /// back while the fire is too cold.</summary>
        public float UnitProgress;

        /// <summary>Finished blooms waiting to be collected.</summary>
        public int Blooms;

        /// <summary>The cold metal pieces heating in the fire and the hot ones waiting (<see cref="HotMetals"/>).</summary>
        public KilnBakeChamber Heating = new();

        /// <summary>Seconds until the next bellows landing counts (server and singleplayer only; not saved or
        /// sent).</summary>
        public float PumpCooldown;
    }

    private readonly Dictionary<(int X, int Y, int Z), BloomeryState> _bloomeries = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();
    private readonly List<Vector3> _litCells = new();
    private readonly List<Vector3> _flueCells = new();

    /// <summary>Whether any bloomery is tracked, for render early-out and the empty-snapshot rule.</summary>
    public bool HasAny => _bloomeries.Count > 0;

    /// <summary>Particle and light origins of every lit bloomery, in the form <see cref="KilnManager.LitCells"/> uses.</summary>
    public IReadOnlyList<Vector3> LitCells => _litCells;

    /// <summary>Smoke origins of every lit bloomery: the mouth of its throat (<see cref="BloomeryLayout.ThroatLocal"/>),
    /// in the same form as <see cref="LitCells"/>.</summary>
    public IReadOnlyList<Vector3> FlueCells => _flueCells;

    /// <summary>Registers a bloomery structure (or refreshes the facing and anchor id of one already known).</summary>
    public void Ensure(Vector3 anchor, int facing, ushort anchorId)
    {
        var key = KeyOf(anchor);
        if (!_bloomeries.TryGetValue(key, out var state))
        {
            state = new BloomeryState();
            _bloomeries[key] = state;
        }
        state.Facing = facing;
        state.AnchorId = anchorId;
        state.Profile = ProfileOf(anchorId);
    }

    /// <summary>The bloomery profile of the block <paramref name="anchorId"/>, or <see cref="BloomeryProfile.Default"/>
    /// when that block is not (or no longer) a bloomery.</summary>
    public static BloomeryProfile ProfileOf(ushort anchorId) =>
        BlockType.ById[anchorId]?.Bloomery ?? BloomeryProfile.Default;

    /// <summary>Live state of the bloomery anchored at this cell, or null when none is tracked.</summary>
    public BloomeryState? StateAt(int x, int y, int z) => _bloomeries.GetValueOrDefault((x, y, z));

    /// <summary>Every tracked bloomery, for the render pass and the look-at readout.</summary>
    public IEnumerable<(Vector3 Anchor, int Facing, BloomeryState State)> View()
    {
        foreach (var (key, state) in _bloomeries)
            yield return (new Vector3(key.X, key.Y, key.Z), state.Facing, state);
    }

    /// <summary>
    /// Loads one unit of <paramref name="item"/> as ore. Refuses anything but the profile's ore, a full shaft, and
    /// any load while the last run's output is still inside (collect it first).
    /// </summary>
    public bool TryAddOre(Vector3 anchor, ushort item)
    {
        if (!_bloomeries.TryGetValue(KeyOf(anchor), out var state)) return false;
        if (item == 0 || item != state.Profile.OreId) return false;
        if (state.Ore >= state.Profile.OreCap || state.Blooms > 0) return false;
        state.Ore++;
        return true;
    }

    /// <summary>Puts one unit of <paramref name="fuel"/> into the shaft. Refuses anything that is not a fuel, a full
    /// shaft, and a second kind of fuel while another is stored.</summary>
    public bool TryAddFuel(Vector3 anchor, Item fuel)
    {
        if (!_bloomeries.TryGetValue(KeyOf(anchor), out var state)) return false;
        if (!StationFuel.Accepts(state.Profile.FuelTag, fuel)) return false;
        if (state.Fuel >= state.Profile.FuelCap) return false;
        if (state.FuelItemId != 0 && state.FuelItemId != fuel.Id) return false;

        state.FuelItemId = fuel.Id;
        state.FuelSeconds = fuel.FuelSeconds;
        state.Fuel++;
        return true;
    }

    /// <summary>Lays one cold metal piece in the fire to heat, up to the profile's
    /// <see cref="BloomeryProfile.ReheatCap"/>. Needs no fire yet.</summary>
    public bool TryAddMetal(Vector3 anchor, ushort item) =>
        HotMetals.CanHeat(item) && _bloomeries.TryGetValue(KeyOf(anchor), out var state)
        && state.Heating.TryLoad(item, state.Profile.ReheatCap);

    /// <summary>Hands over the hot metal waiting in the fire; false when there is none.</summary>
    public bool TryCollectHeated(Vector3 anchor, List<ushort> output) =>
        _bloomeries.TryGetValue(KeyOf(anchor), out var state) && state.Heating.TryCollect(output);

    /// <summary>Whether the fire has anything to do: ore to smelt or metal to heat.</summary>
    public static bool HasWork(BloomeryState state) => state.Ore > 0 || state.Heating.InputCount > 0;

    /// <summary>Whether a strike would light this bloomery: tracked, unlit, with work (<see cref="HasWork"/>) and fuel
    /// inside.</summary>
    public bool CanIgnite(Vector3 anchor) =>
        _bloomeries.TryGetValue(KeyOf(anchor), out var state) && !state.Lit && state.Fuel > 0 && HasWork(state);

    /// <summary>Lights the bloomery, spending the first unit of its fuel right away, at
    /// <see cref="BloomeryConfig.IgnitionHeat"/>.</summary>
    public bool Ignite(Vector3 anchor)
    {
        if (!CanIgnite(anchor)) return false;

        var state = _bloomeries[KeyOf(anchor)];
        state.Fuel--;
        state.Lit = true;
        state.BurnLeft = state.FuelSeconds;
        state.Heat = BloomeryConfig.IgnitionHeat;
        RefreshCells();
        return true;
    }

    /// <summary>
    /// Hands over what a finished run left (its blooms, hot) and empties the shaft of it. The caller puts them in the player's inventory or on the ground. False when nothing is waiting.
    /// </summary>
    public bool TryCollect(Vector3 anchor, List<ushort> output)
    {
        if (!_bloomeries.TryGetValue(KeyOf(anchor), out var state) || state.Blooms == 0) return false;
        for (var i = 0; i < state.Blooms; i++)
            output.Add(HotMetals.HotOf(state.Profile.BloomId));
        state.Blooms = 0;
        return true;
    }

    /// <summary>Takes the ore, the unburnt fuel and the metal still to heat back out into <paramref name="output"/>, one id
    /// per unit; what the unit smelting now had progressed is lost. Its blooms and hot metal stay.</summary>
    public void TakeInputs(Vector3 anchor, List<ushort> output)
    {
        if (!_bloomeries.TryGetValue(KeyOf(anchor), out var state)) return;
        for (var i = 0; i < state.Ore; i++) output.Add(state.Profile.OreId);
        for (var i = 0; i < state.Fuel; i++) output.Add(state.FuelItemId);
        (state.Ore, state.Fuel, state.UnitProgress) = (0, 0, 0f);
        state.Heating.TakeInputs(output);
    }

    /// <summary>
    /// A body landed on the bellows block at <paramref name="bellows"/> after a fall of <paramref name="fallBlocks"/>:
    /// every lit bloomery with a tuyere against that cell (<see cref="BloomeryProfile.IsTuyere"/>, turned with the
    /// structure) whose landing cooldown has run out gains <see cref="BloomeryRules.LandingHeat"/>. The caller has
    /// checked the cell holds a bellows. Authoritative simulation only (singleplayer, and the server for its players
    /// and mobs). Returns whether any bloomery took it.
    /// </summary>
    public bool PressBellows((int X, int Y, int Z) bellows, float fallBlocks)
    {
        var heat = BloomeryRules.LandingHeat(fallBlocks);
        if (heat <= 0f) return false;
        var pumped = false;
        foreach (var (key, state) in _bloomeries)
        {
            if (!state.Lit || state.PumpCooldown > 0f) continue;
            var size = BlockType.ById[state.AnchorId]?.Multiblock?.Size.X ?? 2;
            if (!state.Profile.IsTuyere((bellows.X - key.X, bellows.Y - key.Y, bellows.Z - key.Z), state.Facing, size))
                continue;
            state.Heat = BloomeryRules.Pump(state.Heat, heat);
            state.PumpCooldown = BloomeryConfig.PumpCooldownSeconds;
            pumped = true;
        }
        return pumped;
    }

    /// <summary>Drops a broken bloomery's ore, fuel and output at <paramref name="dropCell"/> (the mined cell) and
    /// forgets the structure.</summary>
    public void NotifyBlockRemoved(Vector3 anchor, Vector3 dropCell, DropManager? drops)
    {
        var key = KeyOf(anchor);
        if (!_bloomeries.TryGetValue(key, out var state)) return;
        _bloomeries.Remove(key);
        SpawnContents(state, dropCell, drops);
        RefreshCells();
    }

    /// <summary>
    /// Runs the fires and sweeps broken structures. A structure whose anchor cell no longer holds its anchor block,
    /// or that lost any cell of its volume, is reverted to the block it was built from, drops what it held and is
    /// forgotten (the only cleanup a blast gets); one with a cell in an unloaded chunk freezes instead.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops)
    {
        if (deltaTime <= 0f || _bloomeries.Count == 0) return;
        _stale.Clear();
        var changed = false;

        foreach (var (key, state) in _bloomeries)
        {
            var anchor = new Vector3(key.X, key.Y, key.Z);
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;

            var anchorType = BlockType.ById[state.AnchorId];
            var anchorHeld = anchorType != null
                && chunks.TryGetCell(key.X, key.Y, key.Z, out var anchorCellId, out _)
                && anchorCellId == state.AnchorId;
            if (!anchorHeld)
            {
                _stale.Add(key);
                continue;
            }

            if (!Multiblock.IsIntact(chunks, anchor, state.Facing, anchorType!, out var anyUnloaded) && !anyUnloaded)
            {
                _stale.Add(key);
                continue;
            }

            changed |= Tick(state, deltaTime);
        }

        foreach (var key in _stale)
        {
            if (!_bloomeries.TryGetValue(key, out var state)) continue;
            _bloomeries.Remove(key);
            changed = true;

            var anchor = new Vector3(key.X, key.Y, key.Z);
            RevertStructure(chunks, state, anchor);
            drops.SpawnFitting(state.AnchorId, anchor);
            SpawnContents(state, anchor, drops);
        }

        if (changed)
            RefreshCells();
    }

    /// <summary>
    /// One bloomery's fire and smelt for <paramref name="dt"/> seconds. Heat falls, the fuel burns, and the unit in the
    /// shaft progresses at <see cref="BloomeryRules.ProgressRate"/>: on while the heat is at or over the band, back
    /// (never under 0) while it is under; a finished unit becomes a bloom. Returns whether the lit flag changed.
    /// </summary>
    internal static bool Tick(BloomeryState state, float dt)
    {
        state.PumpCooldown = MathF.Max(0f, state.PumpCooldown - dt);
        if (!state.Lit) return false;

        state.Heat = BloomeryRules.Decay(state.Heat, dt);
        state.Heating.Tick(dt);

        if (state.Ore > 0)
        {
            state.UnitProgress = MathF.Max(0f, state.UnitProgress + dt * BloomeryRules.ProgressRate(state.Heat));
            while (state.UnitProgress >= BloomeryConfig.SecondsPerOre && state.Ore > 0)
            {
                state.Ore--;
                state.Blooms++;
                state.UnitProgress -= BloomeryConfig.SecondsPerOre;
            }
            if (state.Ore == 0)
                state.UnitProgress = 0f;
        }

        state.BurnLeft -= dt;
        while (state.BurnLeft <= 0f)
        {
            if (state.Fuel > 0)
            {
                state.Fuel--;
                state.BurnLeft += state.FuelSeconds;
                continue;
            }
            state.Lit = false;
            state.BurnLeft = 0f;
            state.Heat = 0f;
            return true;
        }
        return false;
    }

    private static void RevertStructure(ChunkManager chunks, BloomeryState state, Vector3 anchor)
    {
        if (BlockType.ById[state.AnchorId] is not { Multiblock: not null } anchorType) return;

        var touchedChunks = new HashSet<Vector3>();
        Multiblock.Revert(chunks, anchor, state.Facing, anchorType, null, touchedChunks);
        foreach (var chunkPos in touchedChunks)
            if (chunks.Chunks.TryGetValue(chunkPos, out var touched))
                touched.RemeshAfterBatchEdit(chunks);
    }

    private static (int X, int Y, int Z) KeyOf(Vector3 anchor) => VoxelCoords.BlockCellOf(anchor);

    private static void SpawnContents(BloomeryState state, Vector3 cell, DropManager? drops)
    {
        if (drops == null) return;
        drops.Spawn(state.Profile.OreId, cell, state.Ore);
        if (state.FuelItemId != 0) drops.Spawn(state.FuelItemId, cell, state.Fuel);
        drops.Spawn(HotMetals.HotOf(state.Profile.BloomId), cell, state.Blooms);
        var heated = new List<ushort>();
        state.Heating.Spill(heated);
        drops.SpawnAll(heated, cell);
        state.Ore = 0;
        state.Fuel = 0;
        state.Blooms = 0;
    }

    private void RefreshCells()
    {
        _litCells.Clear();
        _flueCells.Clear();
        foreach (var (key, state) in _bloomeries)
        {
            if (!state.Lit) continue;
            var anchor = new Vector3(key.X, key.Y, key.Z);
            _litCells.Add(BloomeryLayout.ToWorld(anchor, state.Facing, BloomeryLayout.FireLocal)
                - FireParticleSystem.SpawnOffset);
            _flueCells.Add(BloomeryLayout.ToWorld(anchor, state.Facing, BloomeryLayout.ThroatLocal)
                - FireParticleSystem.SpawnOffset);
        }
    }

    /// <summary>Every tracked bloomery by content name, for <c>stations.json</c> (at most
    /// <see cref="StationNetCodec.MaxEntries"/>). One whose anchor block has no save name is skipped.</summary>
    internal List<StationSaveData.BloomeryData> Capture()
    {
        var result = new List<StationSaveData.BloomeryData>();
        foreach (var ((x, y, z), state) in _bloomeries)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (SaveNames.NameOf(state.AnchorId) is not { } anchor) continue;
            result.Add(new StationSaveData.BloomeryData
            {
                Cell = [x, y, z],
                Anchor = anchor,
                Facing = state.Facing,
                Ore = state.Ore,
                Fuel = state.Fuel,
                FuelItem = SaveNames.NameOf(state.FuelItemId),
                FuelSeconds = state.FuelSeconds,
                Lit = state.Lit,
                BurnLeft = state.BurnLeft,
                Heat = state.Heat,
                UnitProgress = state.UnitProgress,
                Blooms = state.Blooms,
                Heating = state.Heating.InputCount > 0 ? SaveNames.NameOf(state.Heating.InputId) : null,
                HeatingCount = state.Heating.InputCount,
                HeatingLeft = state.Heating.BakeLeft,
                Heated = state.Heating.ResultCount > 0 ? SaveNames.NameOf(state.Heating.ResultId) : null,
                HeatedCount = state.Heating.ResultCount,
            });
        }
        return result;
    }

    /// <summary>Adds the bloomeries saved by <see cref="Capture"/> to an empty registry. One whose anchor no longer
    /// resolves, or whose numbers are out of range, is dropped, and so is a fuel that no longer resolves. Returns how
    /// many things were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.BloomeryData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var key)
                || !SaveNames.TryResolve(data.Anchor, out var anchor)
                || data.Facing is < 0 or > 3
                || data.Ore < 0 || data.Ore > ProfileOf(anchor).OreCap
                || data.Fuel < 0 || data.Fuel > ProfileOf(anchor).FuelCap
                || data.Blooms < 0 || data.Blooms > BloomeryConfig.MaxStoredOutput
                || !float.IsFinite(data.FuelSeconds) || !float.IsFinite(data.BurnLeft) || !float.IsFinite(data.Heat)
                || !float.IsFinite(data.UnitProgress))
            {
                skipped++;
                continue;
            }
            var state = new BloomeryState
            {
                AnchorId = anchor,
                Profile = ProfileOf(anchor),
                Facing = data.Facing,
                Ore = data.Ore,
                Fuel = data.Fuel,
                FuelSeconds = data.FuelSeconds,
                Lit = data.Lit,
                BurnLeft = data.BurnLeft,
                Heat = Math.Clamp(data.Heat, 0f, 1f),
                UnitProgress = Math.Clamp(data.UnitProgress, 0f, BloomeryConfig.SecondsPerOre),
                Blooms = data.Blooms,
            };
            if (data.HeatingCount > 0 && SaveNames.TryResolve(data.Heating, out var heating) && HotMetals.CanHeat(heating))
                (state.Heating.InputId, state.Heating.InputCount, state.Heating.BakeLeft) = (heating, data.HeatingCount, data.HeatingLeft);
            if (data.HeatedCount > 0 && SaveNames.TryResolve(data.Heated, out var heated))
                (state.Heating.ResultId, state.Heating.ResultCount) = (heated, data.HeatedCount);
            state.Heating.Clamp(state.Profile.ReheatCap);
            if (data.Fuel > 0 || data.FuelItem != null)
            {
                if (SaveNames.TryResolve(data.FuelItem, out var fuel))
                    state.FuelItemId = fuel;
                else
                {
                    state.Fuel = 0;
                    skipped++;
                }
            }
            _bloomeries[key] = state;
        }
        RefreshCells();
        return skipped;
    }

    /// <summary>Writes every tracked bloomery, for the station broadcast (<see cref="StationNetCodec"/>).</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_bloomeries.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), state) in _bloomeries)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(state.AnchorId);
            writer.Write((byte)state.Facing);
            writer.Write((byte)state.Ore);
            writer.Write((byte)state.Fuel);
            writer.WriteId(state.FuelItemId);
            writer.Write(state.FuelSeconds);
            writer.Write(state.Lit);
            writer.Write(state.BurnLeft);
            writer.Write(state.Heat);
            writer.Write(state.UnitProgress);
            writer.Write((byte)state.Blooms);
            writer.WriteId(state.Heating.InputId);
            writer.Write((byte)state.Heating.InputCount);
            writer.Write(state.Heating.BakeLeft);
            writer.WriteId(state.Heating.ResultId);
            writer.Write((ushort)Math.Min(state.Heating.ResultCount, ushort.MaxValue));
        }
    }

    /// <summary>Replaces the tracked bloomeries with a snapshot written by <see cref="WriteNet"/>: a client's
    /// display-only mirror, which never runs <see cref="Update"/>.</summary>
    internal void ReadNet(PacketReader reader)
    {
        _bloomeries.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var state = new BloomeryState
            {
                AnchorId = BlockTables.RequireAssigned(reader.ReadId()),
                Facing = reader.ReadByte(),
                Ore = reader.ReadByte(),
                Fuel = reader.ReadByte(),
                FuelItemId = BlockTables.RequireAssigned(reader.ReadId()),
                FuelSeconds = StationNetCodec.ReadFinite(reader),
                Lit = reader.ReadBool(),
                BurnLeft = StationNetCodec.ReadFinite(reader),
                Heat = StationNetCodec.ReadFinite(reader),
                UnitProgress = StationNetCodec.ReadFinite(reader),
                Blooms = reader.ReadByte(),
                Heating = new KilnBakeChamber
                {
                    InputId = BlockTables.RequireAssigned(reader.ReadId()),
                    InputCount = reader.ReadByte(),
                    BakeLeft = StationNetCodec.ReadFinite(reader),
                    ResultId = BlockTables.RequireAssigned(reader.ReadId()),
                    ResultCount = reader.ReadUInt16(),
                },
            };
            state.Profile = ProfileOf(state.AnchorId);
            if (state.Facing > 3 || state.Ore > state.Profile.OreCap || state.Fuel > state.Profile.FuelCap)
                throw new System.IO.InvalidDataException("bloomery snapshot out of range");
            state.Heat = Math.Clamp(state.Heat, 0f, 1f);
            state.Heating.Clamp(state.Profile.ReheatCap);
            _bloomeries[key] = state;
        }
        RefreshCells();
    }
}
