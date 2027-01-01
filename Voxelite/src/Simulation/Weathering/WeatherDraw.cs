using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.RandomTicks;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// The weather's own random draw, beside the random tick's per-block behaviors: what falls from the sky lands on any
/// exposed block, not only on ids that tick, so instead of drawing cells of chunks it draws columns. Every
/// <see cref="SimulationConfig.RandomTickSeconds"/> it visits every chunk column within
/// <see cref="SimulationConfig.RandomTickChunkRadius"/> chunks (horizontally) of a player, a stretch each frame like the
/// random tick, and draws <see cref="WeatheringConfig.ColumnDrawsPerChunkColumn"/> random columns of each. Each active
/// <see cref="IWeatherDrawBehavior"/> first gates the column by its <see cref="IWeatherDrawBehavior.Chance"/> (how
/// hard it snows there), and only a column that passes has its exposed top searched (<see cref="ColumnTops"/>) and
/// handed to the behavior. Under a clear sky no behavior is active and a pass costs nothing.
///
/// Owned by <see cref="RandomTickManager"/>, which brackets it with the frame's chunk cache and remesh batch; runs only
/// where the world is simulated. Main thread only.
/// </summary>
internal sealed class WeatherDraw(IWeatherDrawBehavior[] behaviors)
{
    // Every chunk-column offset within the draw radius of a focus
    private static readonly (int X, int Z)[] ColumnOffsets = BuildColumnOffsets();

    private readonly List<IWeatherDrawBehavior> _active = [];

    // How far into the current pass the walk is, in ColumnOffsets entries, and the part of an entry it is still owed
    private int _next;
    private float _owed;

    /// <summary>
    /// Draws the columns due for <paramref name="passes"/> passes (the random tick's share of the frame) around
    /// <paramref name="foci"/> (chunk positions) under <paramref name="inputs"/>. Called between the cells'
    /// <c>BeginFrame</c> and <c>FlushDirty</c>.
    /// </summary>
    internal void Update(float passes, RandomTickCells cells, Vector3[] foci, in WeatheringInputs inputs)
    {
        CollectActive(inputs);
        if (_active.Count == 0)
        {
            _owed = 0f;
            return;
        }

        _owed += passes * ColumnOffsets.Length;
        var due = (int)_owed;
        if (due <= 0) return;
        _owed -= due;
        for (; due > 0; due--)
        {
            DrawAt(ColumnOffsets[_next], cells, foci, inputs);
            _next = (_next + 1) % ColumnOffsets.Length;
        }
    }

    /// <summary>Test seam: hands the column (x, z), searched from chunk height <paramref name="focusChunkY"/>, to every
    /// behavior active under <paramref name="inputs"/>, skipping their chance gate.</summary>
    internal void ForceColumn(RandomTickCells cells, in WeatheringInputs inputs, int x, int z, int focusChunkY)
    {
        CollectActive(inputs);
        foreach (var behavior in _active)
            VisitTop(behavior, cells, inputs, x, z, focusChunkY);
    }

    private void CollectActive(in WeatheringInputs inputs)
    {
        _active.Clear();
        foreach (var behavior in behaviors)
            if (behavior.Active(inputs)) _active.Add(behavior);
    }

    // The draws of the chunk column at this offset from each focus, each column once a pass: one a nearer-listed focus
    // also reaches is that one's
    private void DrawAt((int X, int Z) offset, RandomTickCells cells, Vector3[] foci, in WeatheringInputs inputs)
    {
        for (var f = 0; f < foci.Length; f++)
        {
            var cx = (int)foci[f].X + offset.X;
            var cz = (int)foci[f].Z + offset.Z;
            if (ReachedEarlier(foci, f, cx, cz)) continue;
            // Before the chance: a chunk column not loaded yet has no climate at hand, and reading it would generate it here
            if (!ColumnTops.IsLoaded(cells.Chunks, cx, cz, (int)foci[f].Y)) continue;
            for (var d = 0; d < WeatheringConfig.ColumnDrawsPerChunkColumn; d++)
            {
                var x = (cx << Chunk.SizeShift) + cells.Random.Next(Chunk.Size);
                var z = (cz << Chunk.SizeShift) + cells.Random.Next(Chunk.Size);
                foreach (var behavior in _active)
                {
                    if (cells.Random.NextSingle() >= behavior.Chance(cells, inputs, x, z)) continue;
                    VisitTop(behavior, cells, inputs, x, z, (int)foci[f].Y);
                }
            }
        }
    }

    private static void VisitTop(IWeatherDrawBehavior behavior, RandomTickCells cells, in WeatheringInputs inputs,
        int x, int z, int focusChunkY)
    {
        if (ColumnTops.TryFind(cells.Chunks, x, z, focusChunkY, SimulationConfig.RandomTickChunkRadius,
                out var y, out var id, out var state))
            behavior.Visit(cells, inputs, x, y, z, id, state);
    }

    private static bool ReachedEarlier(Vector3[] foci, int count, int cx, int cz)
    {
        for (var g = 0; g < count; g++)
        {
            var dx = cx - (int)foci[g].X;
            var dz = cz - (int)foci[g].Z;
            if (dx * dx + dz * dz <= SimulationConfig.RandomTickChunkRadiusSq) return true;
        }
        return false;
    }

    private static (int X, int Z)[] BuildColumnOffsets()
    {
        const int r = SimulationConfig.RandomTickChunkRadius;
        var offsets = new List<(int X, int Z)>();
        for (var x = -r; x <= r; x++)
        for (var z = -r; z <= r; z++)
            if (x * x + z * z <= SimulationConfig.RandomTickChunkRadiusSq)
                offsets.Add((x, z));
        return offsets.ToArray();
    }
}
