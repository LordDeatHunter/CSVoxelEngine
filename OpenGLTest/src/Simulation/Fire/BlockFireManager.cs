using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Weathering;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// The blocks on fire: one set of burning cells beside the block data (a block's state byte stays its own), owned by
/// the <see cref="World"/>. Where the world is authoritative (singleplayer, the server) it lights cells
/// (<see cref="Strike"/> for a fire starter, <see cref="Ignite"/> for a spell or a burning body), ticks them
/// (<see cref="Update"/>) and journals every change for the clients (<see cref="DrainJournal"/>); a client holds a
/// mirror the server fills (<see cref="ApplyNet"/>) and only ages it for the look. The set saves with the world
/// (<see cref="FireSaves"/>). With nothing burning every call returns at its first line.
///
/// <para><b>The fire tick.</b> The random tick visits a cell about every 85 s, far too slow for a fire, so burning
/// cells have their own draw: every <see cref="FireConfig.TickSeconds"/> each one whose chunk is loaded is put out by
/// water beside it or, under open sky, by the rain (<see cref="FireRules.DouseChance"/>), else burns on, and then
/// either burns through (its block is taken out by <see cref="IFireHost.BurnAway"/>, the break path) or, with
/// <see cref="FireRules.SpreadChance"/>, tries one cell in reach (<see cref="FireRules.PickReach"/>), which catches
/// by its own <see cref="BurnProfile.Catch"/>.</para>
///
/// <para><b>It dies out.</b> A struck fire carries <see cref="FireConfig.StartVigor"/> and every cell it lights one
/// less, so a fire reaches a bounded way from its strike however dense the forest; a column holds at most
/// <see cref="FireConfig.MaxCellsPerColumn"/> burning cells and the world <see cref="FireConfig.MaxCells"/>.</para>
///
/// Main thread only.
/// </summary>
public sealed class BlockFireManager : IBurningCells
{
    // The most ended fires kept for the effects of a side that never draws them (a headless server)
    private const int MaxKeptEnds = 512;

    private readonly Dictionary<long, BurningCell> _cells = new();
    private readonly Dictionary<long, int> _perColumn = new();
    private readonly List<FireChange> _journal = [];
    private readonly List<(Vector3 Cell, FireEnd End, bool Spark)> _ends = [];
    private readonly List<long> _scratch = [];
    private readonly Dictionary<long, (float Rain, float Storm)> _rain = new();
    private readonly List<Vector3> _heatCells = [];
    private int _heatVersion = -1;
    private float _clock;

    /// <summary>Whether fire hands itself on to other blocks (<c>/firespread</c>); a lit block burns either way.</summary>
    public bool SpreadEnabled { get; set; } = true;

    /// <summary>Told of every fire that ends where the world is authoritative (the cell and why), for what the end
    /// sounds like; a client's mirror leaves it unset.</summary>
    public Action<int, int, int, FireEnd>? Ended { get; set; }

    /// <summary>Whether changes are kept for <see cref="DrainJournal"/>: a server's, which has clients to tell.</summary>
    public bool Journals { get; set; }

    /// <summary>Counts every change of the set, so a reader (the mesh of flames, the heat list) rebuilds only then.</summary>
    public int Version { get; private set; }

    /// <summary>How many cells are on fire, sparks included.</summary>
    public int Count => _cells.Count;

    /// <summary>Every cell on fire by its packed cell (<see cref="CellKey"/>).</summary>
    internal IReadOnlyDictionary<long, BurningCell> Cells => _cells;

    /// <summary>Whether the block in the cell is burning (a spark on its face does not count).</summary>
    public bool IsBurning(int x, int y, int z) =>
        _cells.Count > 0 && _cells.TryGetValue(CellKey.Pack(x, y, z), out var cell) && !cell.IsSpark;

    /// <summary>The fire in the cell, a spark included, or null.</summary>
    public BurningCell? At(int x, int y, int z) =>
        _cells.Count > 0 && _cells.TryGetValue(CellKey.Pack(x, y, z), out var cell) ? cell : null;

    /// <summary>
    /// Whether a body with its feet at (<paramref name="x"/>, <paramref name="feetY"/>, <paramref name="z"/>),
    /// <paramref name="radius"/> wide and <paramref name="height"/> tall stands in or on a burning block: one in its
    /// footprint, from the cell under its feet to the one at its head. Such a body catches the <c>burning</c> effect.
    /// </summary>
    public bool Touches(float x, float feetY, float z, float radius, float height)
    {
        if (_cells.Count == 0) return false;
        var minX = (int)MathF.Floor(x - radius);
        var maxX = (int)MathF.Floor(x + radius);
        var minZ = (int)MathF.Floor(z - radius);
        var maxZ = (int)MathF.Floor(z + radius);
        var minY = (int)MathF.Floor(feetY - FireConfig.BodyReach);
        var maxY = (int)MathF.Floor(feetY + height);
        for (var cy = minY; cy <= maxY; cy++)
        for (var cx = minX; cx <= maxX; cx++)
        for (var cz = minZ; cz <= maxZ; cz++)
            if (IsBurning(cx, cy, cz)) return true;
        return false;
    }

    /// <summary>
    /// The burning blocks as heat sources and warm places, each cell's lower corner like every lit station cell
    /// (at most <see cref="FireConfig.MaxHeatCells"/>): what the heat field melts snow by and the climate warms a
    /// body by. Rebuilt only when the set changed.
    /// </summary>
    public IReadOnlyList<Vector3> HeatCells
    {
        get
        {
            if (_heatVersion == Version) return _heatCells;
            _heatVersion = Version;
            _heatCells.Clear();
            foreach (var (key, cell) in _cells)
            {
                if (cell.IsSpark) continue;
                if (_heatCells.Count >= FireConfig.MaxHeatCells) break;
                CellKey.Unpack(key, out var x, out var y, out var z);
                _heatCells.Add(new Vector3(x, y, z));
            }
            return _heatCells;
        }
    }

    /// <summary>
    /// A fire starter's caught strike at the block in (x, y, z) on <paramref name="face"/>: a block that burns catches
    /// fire with a fresh fire's vigor, any other gets a small flame on the struck face that goes out by itself. False
    /// when nothing was lit (an unloaded or empty cell, one already burning, a block under water or spoken for).
    /// </summary>
    public bool Strike(ChunkManager chunks, IFireHost host, int x, int y, int z, int face, Random random)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || id == 0 || BlockType.IsFluid(id)) return false;
        if (BlockType.BurnById[id] != null)
            return Ignite(chunks, host, x, y, z, tame: false, random);
        if (IsBurning(x, y, z) || FireRules.Wet(chunks, x, y, z) || (uint)face >= 6) return false;
        Set(x, y, z, new BurningCell { Duration = FireConfig.SparkSeconds, Face = (byte)face });
        return true;
    }

    /// <summary>
    /// Sets the block in (x, y, z) on fire if it burns: <paramref name="tame"/> for a spell or a burning body, whose
    /// fire takes only kindling, with <paramref name="vigor"/> left to spread. False when it did not catch: not
    /// loaded, nothing that burns (or no kindling), already burning, unbreakable there, spoken for
    /// (<see cref="IFireHost.Protects"/>), wet, or a cap is reached.
    /// </summary>
    public bool Ignite(ChunkManager chunks, IFireHost host, int x, int y, int z, bool tame, Random random,
        int vigor = FireConfig.StartVigor)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _)) return false;
        var profile = BlockType.BurnById[id];
        if (!FireRules.Takes(profile, tame) || IsBurning(x, y, z)) return false;
        if (chunks.IsUnbreakableAt(id, x, y, z) || host.Protects(x, y, z) || FireRules.Wet(chunks, x, y, z)) return false;
        if (_cells.Count >= FireConfig.MaxCells
            || _perColumn.GetValueOrDefault(ColumnKey(x, z)) >= FireConfig.MaxCellsPerColumn)
            return false;
        Set(x, y, z, new BurningCell
        {
            Id = id,
            Duration = FireRules.RollDuration(profile!, random.NextSingle()),
            Vigor = (byte)Math.Clamp(vigor, 0, byte.MaxValue),
            Tame = tame,
        });
        return true;
    }

    /// <summary>Puts out whatever burns in the box (inclusive), as water or frost does; returns how many cells.</summary>
    public int Extinguish(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        if (_cells.Count == 0) return 0;
        _scratch.Clear();
        foreach (var key in _cells.Keys)
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            if (x >= minX && x <= maxX && y >= minY && y <= maxY && z >= minZ && z <= maxZ) _scratch.Add(key);
        }
        foreach (var key in _scratch) Remove(key, FireEnd.Doused);
        return _scratch.Count;
    }

    /// <summary>
    /// One authoritative frame: every <see cref="FireConfig.TickSeconds"/> the fire tick of every burning cell (see the
    /// class remarks) under <paramref name="inputs"/>' sky. A cell in an unloaded chunk freezes.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, IFireHost host, in WeatheringInputs inputs, Random random)
    {
        if (_cells.Count == 0 || deltaTime <= 0f)
        {
            _clock = 0f;
            return;
        }
        _clock += deltaTime;
        if (_clock < FireConfig.TickSeconds) return;
        var step = _clock;
        _clock = 0f;

        _rain.Clear();
        _scratch.Clear();
        _scratch.AddRange(_cells.Keys);
        foreach (var key in _scratch)
            if (_cells.TryGetValue(key, out var cell))
                Tick(key, cell, step, chunks, host, inputs, random);
    }

    // One cell's fire tick
    private void Tick(long key, BurningCell cell, float step, ChunkManager chunks, IFireHost host,
        in WeatheringInputs inputs, Random random)
    {
        CellKey.Unpack(key, out var x, out var y, out var z);
        if (!chunks.TryGetCell(x, y, z, out var id, out var state)) return;

        // Restored from a save: the block found there is the one that burns
        if (!cell.IsSpark && cell.Id == 0 && BlockType.BurnById[id] != null) cell.Id = id;
        if (cell.IsSpark ? id == 0 : id != cell.Id)
        {
            Remove(key, FireEnd.Gone);
            return;
        }
        if (FireRules.Wet(chunks, x, y, z) || RainedOut(chunks, inputs, x, y, z, random, out var rain, out var storm))
        {
            Remove(key, FireEnd.Doused);
            return;
        }

        cell.Elapsed += step;
        if (cell.Elapsed >= cell.Duration && !(BlockType.IsTreeWood(id) && HoldsBurningWood(chunks, x, y, z)))
        {
            // Out of the set first: the break path reads "is it burning" for nothing, but its hooks may light anew
            Remove(key, cell.IsSpark ? FireEnd.Gone : FireEnd.Burnt);
            if (!cell.IsSpark) host.BurnAway(x, y, z, id, state, BlockType.BurnById[id]!);
            return;
        }
        if (cell.IsSpark || !SpreadEnabled) return;
        if (random.NextSingle() >= FireRules.SpreadChance(cell.Vigor, rain, storm)) return;
        TrySpread(cell, x, y, z, chunks, host, random);
    }

    // Whether the burnt-through tree wood in (x, y, z) still carries wood that burns: the cell over it while that
    // burns at all, a cell beside it while that has not burnt through itself. Such a cell smolders on, so a burning
    // tree stands as a charred frame and comes down from the top instead of being felled under its own fire. The
    // wait runs upward only (a cell beside counts only before its own end), so it always ends
    private bool HoldsBurningWood(ChunkManager chunks, int x, int y, int z)
    {
        for (var face = 0; face < 6; face++)
        {
            var n = Chunk.CubeFaces[face].normal;
            if (n.Y < -0.5f) continue;
            int nx = x + (int)n.X, ny = y + (int)n.Y, nz = z + (int)n.Z;
            if (!_cells.TryGetValue(CellKey.Pack(nx, ny, nz), out var other) || other.IsSpark) continue;
            if (n.Y < 0.5f && other.Elapsed >= other.Duration) continue;
            if (chunks.TryGetCell(nx, ny, nz, out var id, out _) && BlockType.IsTreeWood(id)) return true;
        }
        return false;
    }

    // Whether this tick's rain puts the cell out, and the rain and storm over it either way (nothing under a roof)
    private bool RainedOut(ChunkManager chunks, in WeatheringInputs inputs, int x, int y, int z, Random random,
        out float rain, out float storm)
    {
        rain = 0f;
        storm = 0f;
        if (inputs.Weather.Precipitation <= 0f) return false;
        var column = ColumnKey(x, z);
        if (!_rain.TryGetValue(column, out var falling))
            _rain[column] = falling = FireRules.RainAt(chunks.ColumnSource, inputs.Weather, x, z);
        if (falling.Rain <= 0f || !FireRules.OpenToSky(chunks, x, y, z)) return false;
        (rain, storm) = falling;
        return random.NextSingle() < FireRules.DouseChance(rain, storm);
    }

    // One spread attempt: the flame licks at a few cells in its reach (FireConfig.SpreadTries draws) and takes the
    // first that holds something to burn, which catches by its own profile; a fuse there is lit. So a fire climbs a
    // bare trunk, where one cell in its reach is wood, as surely as it runs through a crown
    private void TrySpread(BurningCell from, int x, int y, int z, ChunkManager chunks, IFireHost host, Random random)
    {
        for (var attempt = 0; attempt < FireConfig.SpreadTries; attempt++)
        {
            var (dx, dy, dz) = FireRules.PickReach(random.NextSingle());
            int tx = x + dx, ty = y + dy, tz = z + dz;
            if (!chunks.TryGetCell(tx, ty, tz, out var target, out _) || target == 0) continue;
            var fuse = !from.Tame && BlockType.ById[target] is { OnBreak: BlockBreakAction.PrimeTnt };
            if (!fuse && (!FireRules.Takes(BlockType.BurnById[target], from.Tame) || IsBurning(tx, ty, tz))) continue;
            // Over a gap only: a full block between the two stops the flame
            if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) > 1
                && !HeatField.LineClear(chunks, x, y, z, tx, ty, tz))
                continue;
            if (fuse)
            {
                if (!FireRules.Wet(chunks, tx, ty, tz)) host.Prime(tx, ty, tz, target);
                return;
            }
            if (random.NextSingle() < BlockType.BurnById[target]!.Catch)
                Ignite(chunks, host, tx, ty, tz, from.Tame, random, from.Vigor - 1);
            return;
        }
    }

    /// <summary>A client's frame: the mirrored cells age for the look (the server ends them).</summary>
    public void UpdateMirror(float deltaTime)
    {
        if (_cells.Count == 0 || deltaTime <= 0f) return;
        foreach (var cell in _cells.Values) cell.Elapsed = MathF.Min(cell.Elapsed + deltaTime, cell.Duration);
    }

    /// <summary>Applies one change the server journaled to a client's mirror.</summary>
    public void ApplyNet(in FireChange change)
    {
        var key = CellKey.Pack(change.X, change.Y, change.Z);
        if (change.Cell != null) Set(change.X, change.Y, change.Z, change.Cell);
        else Remove(key, change.End);
    }

    /// <summary>Forgets every cell without a word: a client leaving its world.</summary>
    public void Clear()
    {
        if (_cells.Count == 0) return;
        _cells.Clear();
        _perColumn.Clear();
        _ends.Clear();
        Version++;
    }

    /// <summary>Moves the changes journaled since the last call into <paramref name="into"/> (cleared first).</summary>
    public void DrainJournal(List<FireChange> into)
    {
        into.Clear();
        into.AddRange(_journal);
        _journal.Clear();
    }

    /// <summary>Every cell on fire as a change that sets it: what a joining client is sent, and what a save keeps.</summary>
    public void Snapshot(List<FireChange> into)
    {
        into.Clear();
        foreach (var (key, cell) in _cells)
        {
            CellKey.Unpack(key, out var x, out var y, out var z);
            into.Add(new FireChange(x, y, z, cell, FireEnd.Gone));
        }
    }

    /// <summary>Moves the fires that ended since the last call into <paramref name="into"/> (cleared first), for the
    /// collapse, steam and sound of each where it is drawn.</summary>
    public void TakeEnds(List<(Vector3 Cell, FireEnd End, bool Spark)> into)
    {
        into.Clear();
        into.AddRange(_ends);
        _ends.Clear();
    }

    /// <summary>Puts a saved cell back as it was (<see cref="FireSaves"/>); its block is read on its first tick.</summary>
    internal void Restore(int x, int y, int z, BurningCell cell) => Set(x, y, z, cell, journal: false);

    private static long ColumnKey(int x, int z) => ChunkKey.Pack(x >> Chunk.SizeShift, 0, z >> Chunk.SizeShift);

    private void Set(int x, int y, int z, BurningCell cell, bool journal = true)
    {
        var key = CellKey.Pack(x, y, z);
        if (!_cells.ContainsKey(key))
        {
            var column = ColumnKey(x, z);
            _perColumn[column] = _perColumn.GetValueOrDefault(column) + 1;
        }
        _cells[key] = cell;
        Version++;
        if (journal && Journals) _journal.Add(new FireChange(x, y, z, cell, FireEnd.Gone));
    }

    private void Remove(long key, FireEnd end)
    {
        if (!_cells.Remove(key, out var cell)) return;
        CellKey.Unpack(key, out var x, out var y, out var z);
        var column = ColumnKey(x, z);
        if (_perColumn.GetValueOrDefault(column) <= 1) _perColumn.Remove(column);
        else _perColumn[column]--;
        Version++;
        if (_ends.Count < MaxKeptEnds) _ends.Add((new Vector3(x, y, z), end, cell.IsSpark));
        if (Journals) _journal.Add(new FireChange(x, y, z, null, end));
        if (!cell.IsSpark) Ended?.Invoke(x, y, z, end);
    }
}
