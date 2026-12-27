using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// Minecraft-style random ticks: every <see cref="SimulationConfig.RandomTickSeconds"/>, in every loaded chunk
/// within <see cref="SimulationConfig.RandomTickChunkRadius"/> chunks of a player (a 16x16x16 chunk is the unit,
/// like a Minecraft section), <see cref="SimulationConfig.RandomTickCellsPerChunk"/>
/// cells are drawn at random and each runs its block's behavior. Which behavior a block has is data: its JSON
/// <c>randomTick.behavior</c>, parsed at load into <see cref="BlockType.RandomTick"/> and mapped here once, at
/// construction, to one handler per block id, so the loop asks "what does this id do?" with one array read and
/// never branches on an id. A block with no behavior does nothing.
///
/// <para><b>Simulation distance.</b> Only chunks near the world's streaming foci tick (the camera in singleplayer,
/// every connected player on a server), like Minecraft's simulation distance: the far loaded ring costs one
/// distance test per chunk.</para>
///
/// <para><b>Spread over the frames.</b> A tick's pass over those chunks is walked a stretch a frame, as much of it as the
/// frame's share of <see cref="SimulationConfig.RandomTickSeconds"/>, so no frame carries a whole pass.</para>
///
/// <para><b>Cheap skip.</b> A chunk is passed over with one vectorized search of its palette
/// (<see cref="ChunkBlocks.IdSpan"/>: the one id of a uniform chunk, the palette of an indexed one) for any
/// random-ticking id, so the sky, solid stone and most of the underground cost a palette scan each.</para>
///
/// <para><b>Authority.</b> Runs only where the world is simulated: <see cref="World.Update"/> on a singleplayer
/// world and on the dedicated server (a client returns into <c>UpdateClient</c> first), never while loading.
/// Every change goes through <see cref="RandomTickCells.Replace"/>, the full edit path, whose raw writes the
/// server journals to its clients like any other simulation step.</para>
///
/// <para><b>The weather draw.</b> What falls from the sky lands on any exposed block, not only on ticking ids, so
/// the snowfall runs as its own draw of columns (<see cref="WeatherDraw"/>) in the same frames, over the same radius
/// and through the same edit path, after the chunks' cells.</para>
///
/// <para><b>Tests.</b> The constructor takes the <see cref="Random"/> to draw from, so a seeded one makes a run
/// repeatable, <see cref="ForceTick"/> runs one cell's behavior directly, <see cref="ForceSnowfall"/> one
/// column's weather (<c>World.RandomTicks</c> hands a
/// world's own manager to a loopback test).</para>
///
/// Main thread only: it writes block data and schedules remeshes.
/// </summary>
public sealed class RandomTickManager
{
    private readonly IRandomTickBehavior?[] _behaviorById;

    // Every random-ticking id as a char, the search set a chunk's palette is scanned with
    private readonly SearchValues<char> _tickingIds;

    private readonly RandomTickCells _cells;

    private readonly WeatherDraw _weatherDraw;

    /// <summary>How many times faster than normal the ticks and the weather draw run (a scenario's speed-up op; 1 in
    /// play). The per-frame cap scales with it.</summary>
    internal float Speed { get; set; } = 1f;

    /// <summary>The full edit path its changes go through, for another simulation that swaps a cell's block the same
    /// way (the volcano arena's breaking deck) between its own <c>BeginFrame</c> and <c>FlushDirty</c>.</summary>
    internal RandomTickCells Cells => _cells;

    // How far into the current pass the walk is, in RadiusOffsets entries, and the part of an entry it is still owed
    private int _next;
    private float _owed;

    /// <summary>
    /// Builds the behavior table from the loaded blocks, over the side systems every change runs through (see
    /// <see cref="RandomTickCells.Replace"/>); <paramref name="random"/> defaults to a fresh, unseeded draw.
    /// </summary>
    public RandomTickManager(DropManager drops, FluidManager fluids, LeafDecayManager leafDecay, FallingBlockManager falling,
        Random? random = null)
    {
        _cells = new RandomTickCells(random ?? new Random(), drops, fluids, leafDecay, falling);
        _behaviorById = new IRandomTickBehavior?[BlockTables.IdCount];

        var grass = new GrassSpread();
        var soak = new Soak();
        var growDown = new GrowDown();
        var farmland = new FarmlandTick();
        var ripen = new Ripen();
        var melt = new Melt();
        var growCrust = new GrowCrust();
        var ticking = new List<char>();
        foreach (var type in BlockType.Types.Values)
        {
            var behavior = type.RandomTick switch
            {
                RandomTickKind.GrassSpread => grass,
                RandomTickKind.Soak => soak,
                RandomTickKind.GrowDown => growDown,
                RandomTickKind.Farmland => farmland,
                RandomTickKind.Ripen => ripen,
                RandomTickKind.Melt => (IRandomTickBehavior)melt,
                RandomTickKind.GrowCrust => growCrust,
                _ => null,
            };
            if (behavior == null) continue;
            _behaviorById[type.Id] = behavior;
            ticking.Add((char)type.Id);
        }
        _tickingIds = SearchValues.Create(ticking.ToArray());
        _weatherDraw = new WeatherDraw([new Snowfall(BlockType.ById[TerrainGenerator.SnowBlock]!, _cells.Heat)]);
    }

    /// <summary>
    /// Ticks the chunks due this frame (at most <see cref="SimulationConfig.MaxRandomTicksPerFrame"/> whole passes)
    /// among the loaded ones near <paramref name="foci"/> (chunk positions, <see cref="StreamingFocus.Chunks"/>) and the
    /// weather draw's columns under <paramref name="inputs"/>' sky, then remeshes what they changed in one batch. Called
    /// after every other edit path of the frame.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, Vector3[] foci, in WeatheringInputs inputs)
    {
        var passes = MathF.Min(deltaTime / SimulationConfig.RandomTickSeconds, SimulationConfig.MaxRandomTicksPerFrame) * Speed;
        _owed += passes * RadiusOffsets.Length;
        var due = (int)_owed;
        _owed -= due;

        _cells.Inputs = inputs;
        _cells.BeginFrame(chunks);
        for (; due > 0; due--)
        {
            TickChunksAt(RadiusOffsets[_next], chunks, foci);
            _next = (_next + 1) % RadiusOffsets.Length;
        }
        _weatherDraw.Update(passes, _cells, foci, inputs);
        _cells.FlushDirty();
    }

    /// <summary>Turns one cell into <paramref name="id"/> with <paramref name="state"/> outside the draw, through the same
    /// edit path as a tick's change (<see cref="RandomTickCells.Replace"/>): a block that aged (<see cref="Aging.AgingManager"/>).</summary>
    internal void Replace(ChunkManager chunks, (int X, int Y, int Z) cell, ushort id, byte state)
    {
        _cells.BeginFrame(chunks);
        _cells.Replace(cell.X, cell.Y, cell.Z, id, state);
        _cells.FlushDirty();
    }

    /// <summary>
    /// Test seam: runs the behavior of the block in world cell (x, y, z) once, as if the tick had drawn it.
    /// Does nothing for an unloaded cell or a block with no behavior.
    /// </summary>
    internal void ForceTick(ChunkManager chunks, int x, int y, int z, WeatheringInputs? inputs = null)
    {
        _cells.Inputs = inputs ?? WeatheringInputs.Calm;
        _cells.BeginFrame(chunks);
        if (_cells.TryGetCell(x, y, z, out var id, out var state))
            _behaviorById[id]?.Tick(_cells, BlockType.ById[id]!, x, y, z, state);
        _cells.FlushDirty();
    }

    /// <summary>
    /// Test seam: hands the column (x, z) to the weather draw's behaviors active under <paramref name="inputs"/> as if
    /// the draw had picked it and passed its chance, its exposed top searched from chunk height
    /// <paramref name="focusChunkY"/>.
    /// </summary>
    internal void ForceSnowfall(ChunkManager chunks, in WeatheringInputs inputs, int x, int z, int focusChunkY)
    {
        _cells.Inputs = inputs;
        _cells.BeginFrame(chunks);
        _weatherDraw.ForceColumn(_cells, inputs, x, z, focusChunkY);
        _cells.FlushDirty();
    }

    // Every chunk offset within the tick radius of a focus, so a tick looks up the few thousand chunks in reach
    // instead of walking the whole loaded ring
    private static readonly (int X, int Y, int Z)[] RadiusOffsets = BuildRadiusOffsets();

    private static (int X, int Y, int Z)[] BuildRadiusOffsets()
    {
        const int r = SimulationConfig.RandomTickChunkRadius;
        var offsets = new List<(int X, int Y, int Z)>();
        for (var x = -r; x <= r; x++)
        for (var y = -r; y <= r; y++)
        for (var z = -r; z <= r; z++)
            if (x * x + y * y + z * z <= SimulationConfig.RandomTickChunkRadiusSq)
                offsets.Add((x, y, z));
        return offsets.ToArray();
    }

    // The loaded chunk at this offset from each focus, each once a pass: a chunk a nearer-listed focus also reaches is
    // that one's
    private void TickChunksAt((int X, int Y, int Z) offset, ChunkManager chunks, Vector3[] foci)
    {
        for (var f = 0; f < foci.Length; f++)
        {
            var position = foci[f] + new Vector3(offset.X, offset.Y, offset.Z);
            if (StreamingFocus.WithinRadius(foci.AsSpan(0, f), position, SimulationConfig.RandomTickChunkRadiusSq))
                continue;
            if (!chunks.Chunks.TryGetValue(position, out var chunk) || !chunk.IsBlockDataReady) continue;
            if (MemoryMarshal.Cast<ushort, char>(chunk.Storage.IdSpan).IndexOfAny(_tickingIds) < 0) continue;
            TickChunk(chunk);
        }
    }

    private void TickChunk(Chunk chunk)
    {
        var baseX = (int)chunk.Position.X * Chunk.Size;
        var baseY = (int)chunk.Position.Y * Chunk.Size;
        var baseZ = (int)chunk.Position.Z * Chunk.Size;
        for (var i = 0; i < SimulationConfig.RandomTickCellsPerChunk; i++)
        {
            // Read through the chunk each draw: a behavior's write can publish a new storage
            var index = _cells.Random.Next(Chunk.BlockCount);
            var id = chunk.Storage.Get(index);
            if (_behaviorById[id] is not { } behavior) continue;

            var x = index >> (2 * Chunk.SizeShift);
            var y = (index >> Chunk.SizeShift) & Chunk.SizeMask;
            var z = index & Chunk.SizeMask;
            behavior.Tick(_cells, BlockType.ById[id]!, baseX + x, baseY + y, baseZ + z, chunk.GetLocalState(x, y, z));
        }
    }
}
