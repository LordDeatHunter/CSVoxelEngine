using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Effects.Water.Shores;

/// <summary>
/// Where the shores round the eye are: a map of <see cref="Size"/> by <see cref="Size"/> columns that wraps (a column's texel is
/// its x and z modulo the size), kept a tile a chunk column. It is read off the drawn chunks and follows their remeshes, a few
/// tiles a frame, so an edit shows within moments. Everything drawn at a shore reads this one map, by the functions of the
/// shore block in test-fragment.glsl. GL-free; main thread only.
/// </summary>
internal sealed class ShoreField
{
    /// <summary>Tiles along the map, and columns.</summary>
    internal const int Tiles = 16, Size = Tiles * ShoreSolver.Tile;

    // Tiles whose surfaces a tile is solved from, each way
    private const int HaloTiles = (ShoreSolver.Halo + ShoreSolver.Tile - 1) / ShoreSolver.Tile;

    private readonly ShoreTile[] _tiles = new ShoreTile[Tiles * Tiles];
    private readonly (int X, int Z)[] _nearestFirst = new (int, int)[Tiles * Tiles];
    private readonly ShoreSolver _solver = new();
    private readonly Stopwatch _spent = new();
    private ChunkManager? _chunks;
    private int _eyeX, _eyeY, _eyeZ;
    private bool _isIdle;

    internal ShoreField()
    {
        for (var i = 0; i < _tiles.Length; i++)
        {
            _tiles[i] = new ShoreTile();
            _nearestFirst[i] = (i / Tiles - Tiles / 2, i % Tiles - Tiles / 2);
        }

        Array.Sort(_nearestFirst, static (a, b) => (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z));
    }

    /// <summary>The fluids with waves, by the numbers the map holds.</summary>
    internal ShoreFluids Fluids { get; private set; } = null!;

    /// <summary>The tiles in no order; their <see cref="ShoreTile.UploadDue"/> is for the textures' owner to clear.</summary>
    internal IReadOnlyList<ShoreTile> All => _tiles;

    /// <summary>Moves whenever the map changed.</summary>
    internal int Version { get; private set; }

    /// <summary>Follows the eye and the chunks of <paramref name="chunks"/> for this frame.</summary>
    internal void Update(ChunkManager chunks, Vector3 eye)
    {
        using var _ = TraceRecorder.Zone("shore.field");
        var isNew = !ReferenceEquals(chunks, _chunks);
        if (isNew)
        {
            if (_chunks != null) _chunks.ChunkMeshed -= OnMeshed;
            _chunks = chunks;
            chunks.ChunkMeshed += OnMeshed;
            Fluids = new ShoreFluids();
            for (var i = 0; i < Fluids.Profiles.Count; i++) _solver.Rooms[i] = Fluids.Profiles[i].Profile.Room;
            foreach (var tile in _tiles) tile.IsPlaced = false;
        }

        int x = MathUtils.FloorToInt(eye.X) >> Chunk.SizeShift, y = MathUtils.FloorToInt(eye.Y) >> Chunk.SizeShift,
            z = MathUtils.FloorToInt(eye.Z) >> Chunk.SizeShift;
        if (isNew || x != _eyeX || z != _eyeZ || y != _eyeY)
        {
            // Of two surfaces in a column the one nearer the eye counts
            if (y != _eyeY)
                foreach (var tile in _tiles) tile.ScanDue = true;
            (_eyeX, _eyeY, _eyeZ) = (x, y, z);
            foreach (var (dx, dz) in _nearestFirst)
            {
                var tile = SlotOf(x + dx, z + dz);
                if (tile.IsPlaced && tile.X == x + dx && tile.Z == z + dz) continue;
                tile.Place(x + dx, z + dz);
                Version++;
            }

            _isIdle = false;
        }

        if (!_isIdle) Work();
    }

    private void OnMeshed(Chunk chunk)
    {
        if (Math.Abs((int)chunk.Position.Y - _eyeY) > ShoreConfig.ReachChunksY) return;
        if (Find((int)chunk.Position.X, (int)chunk.Position.Z) is not { } tile) return;
        tile.ScanDue = true;
        _isIdle = false;
    }

    private ShoreTile SlotOf(int x, int z) => _tiles[(x & (Tiles - 1)) * Tiles + (z & (Tiles - 1))];

    private ShoreTile? Find(int x, int z) => SlotOf(x, z) is { IsPlaced: true } tile && tile.X == x && tile.Z == z ? tile : null;

    // Half the time for the scans, the rest for solving, the nearest tiles first
    private void Work()
    {
        _spent.Restart();
        var isScanned = Do(static tile => tile.ScanDue, Scan, ShoreConfig.BudgetMs * 0.5);
        _isIdle = Do(static tile => tile.SolveDue, Solve, ShoreConfig.BudgetMs) && isScanned;
    }

    // Whether nothing is left to do
    private bool Do(Func<ShoreTile, bool> isDue, Action<ShoreTile> work, double untilMs)
    {
        var done = 0;
        foreach (var (dx, dz) in _nearestFirst)
        {
            if (Find(_eyeX + dx, _eyeZ + dz) is not { } tile || !isDue(tile)) continue;
            if (done > 0 && _spent.Elapsed.TotalMilliseconds > untilMs) return false;
            work(tile);
            done++;
        }

        return true;
    }

    // Finds the still surface of each column of the tile
    private void Scan(ShoreTile tile)
    {
        tile.ScanDue = false;
        Span<int> level = stackalloc int[ShoreTile.Columns];
        Span<byte> fluid = stackalloc byte[ShoreTile.Columns];
        level.Fill(ShoreSolver.NoLevel);
        fluid.Clear();
        for (var dy = -ShoreConfig.ReachChunksY; dy <= ShoreConfig.ReachChunksY; dy++)
            if (_chunks!.Chunks.TryGetValue(tile.X, _eyeY + dy, tile.Z, out var chunk) && chunk.HasWaterMesh)
                ScanChunk(chunk, level, fluid);

        var isSame = level.SequenceEqual(tile.Level) && fluid.SequenceEqual(tile.Fluid);
        if (!isSame)
        {
            level.CopyTo(tile.Level);
            fluid.CopyTo(tile.Fluid);
            tile.HasSurface = level.ContainsAnyExcept(ShoreSolver.NoLevel);
        }

        // With the surfaces unchanged it can only be the land beside them, which matters no farther than the next tile
        var reach = isSame ? 1 : HaloTiles;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            if (Find(tile.X + dx, tile.Z + dz) is { } near) near.SolveDue = true;
    }

    private void ScanChunk(Chunk chunk, Span<int> level, Span<byte> fluid)
    {
        int x0 = (int)chunk.Position.X * Chunk.Size, y0 = (int)chunk.Position.Y * Chunk.Size, z0 = (int)chunk.Position.Z * Chunk.Size;
        var middle = _eyeY * Chunk.Size + Chunk.Size / 2;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var isUnderFluid = BlockType.HoldsFluid(_chunks!.GetBlockGlobal(x0 + x, y0 + Chunk.Size, z0 + z));
            for (var y = Chunk.Size - 1; y >= 0; y--)
            {
                var id = chunk.GetLocalBlock(x, y, z);
                var isTop = !isUnderFluid;
                isUnderFluid = BlockType.HoldsFluid(id);
                if (!isTop || !isUnderFluid) continue;
                var column = x * Chunk.Size + z;
                if (level[column] != ShoreSolver.NoLevel && Math.Abs(level[column] - middle) <= Math.Abs(y0 + y - middle)) continue;
                // A plant under water stands in a source; a flooded block holds the level
                var state = chunk.GetLocalState(x, y, z);
                FloodedBlocks.See(ref id, ref state);
                if (!BlockType.IsFluid(id)) (id, state) = (BlockType.SubmergedInById[id], FluidState.Source);
                var number = FluidState.IsSource(state) ? Fluids.NumberOf(id) : -1;
                if (number < 0) continue;
                level[column] = y0 + y;
                fluid[column] = (byte)number;
            }
        }
    }

    private void Solve(ShoreTile tile)
    {
        tile.SolveDue = false;
        var anySurface = false;
        for (var dx = -HaloTiles; dx <= HaloTiles; dx++)
        for (var dz = -HaloTiles; dz <= HaloTiles; dz++)
            anySurface |= Gather(Find(tile.X + dx, tile.Z + dz), dx * ShoreSolver.Tile, dz * ShoreSolver.Tile);

        int x0 = tile.X * Chunk.Size, z0 = tile.Z * Chunk.Size;
        if (anySurface && _solver.Solve((x, y, z) => GroundAt(x0 + x, y, z0 + z))) tile.Take(_solver.Columns, _solver.Walls);
        else if (tile.HasWaves) tile.Clear();
        else return;
        Version++;
    }

    // Copies the part of a tile the solver looks at, its corner at (x0, z0) from the solved tile's
    private bool Gather(ShoreTile? tile, int x0, int z0)
    {
        const int low = -ShoreSolver.Halo, high = ShoreSolver.Tile + ShoreSolver.Halo;
        for (var x = Math.Max(0, low - x0); x < Math.Min(ShoreSolver.Tile, high - x0); x++)
        for (var z = Math.Max(0, low - z0); z < Math.Min(ShoreSolver.Tile, high - z0); z++)
        {
            var at = ShoreSolver.IndexOf(x0 + x, z0 + z);
            _solver.Level[at] = tile?.Level[x * ShoreSolver.Tile + z] ?? ShoreSolver.NoLevel;
            _solver.Fluid[at] = tile?.Fluid[x * ShoreSolver.Tile + z] ?? 0;
        }

        return tile?.HasSurface == true;
    }

    private ShoreGround GroundAt(int x, int y, int z)
    {
        if (!_chunks!.TryGetCell(x, y, z, out var id, out _) || BlockType.HoldsFluid(id)) return ShoreGround.None;
        if (!BlockType.Occludes(id) || !_chunks.TryGetCell(x, y + 1, z, out var above, out _)) return ShoreGround.Blocked;
        if (IsRoom(above)) return ShoreGround.Level;
        if (!BlockType.Occludes(above) || !_chunks.TryGetCell(x, y + 2, z, out var top, out _)) return ShoreGround.Blocked;
        if (IsRoom(top)) return ShoreGround.LowWall;
        return BlockType.Occludes(top) ? ShoreGround.Wall : ShoreGround.Blocked;

        static bool IsRoom(ushort block) => !BlockType.IsSolid(block) && !BlockType.Occludes(block) && !BlockType.HoldsFluid(block);
    }
}
