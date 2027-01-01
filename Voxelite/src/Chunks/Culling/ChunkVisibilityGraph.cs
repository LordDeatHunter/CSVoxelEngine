using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Chunks.Culling;

/// <summary>
/// The cave cull: which loaded chunks a line of sight from the camera's chunk can reach through open cells, walked
/// over the chunks' face-to-face visibility sets (<see cref="ChunkVisibility"/>, the Minecraft "advanced cave culling"
/// search), which it reads from the map's <see cref="MeshedChunkWindow"/>. From the camera's chunk every face is open; a chunk entered through one face is left only through the
/// faces its set joins to it, and never back against a direction the path already took, so the walk stays a
/// front that only moves away from the camera. A chunk not loaded or not meshed yet counts as open, so a streaming
/// hole never hides what is past it. The chunk passes draw only the chunks it reached (<see cref="Sees"/>): a cave
/// sealed off from the camera, or the underside of the surface seen from inside the rock, is never drawn. The walk
/// re-runs only when the camera changes chunk, the meshed set changes or a chunk's set changes. Main thread only.
/// </summary>
public sealed class ChunkVisibilityGraph(ChunkMap chunks)
{
    // One past the load radius, so the walk reaches the outermost loaded chunks
    private const int Reach = StreamingConfig.ChunkRadius + 1;
    private const int Span = 2 * Reach + 1;

    private const int ReachSq = Reach * Reach;

    // The walk that last claimed each cell of the MeshedChunkWindow. The walk spans fewer positions than the window, so no
    // two it can claim share a cell
    private readonly int[] _reached = new int[MeshedChunkWindow.CellCount];
    // Every position is queued at most once, so the queue never wraps: one packed node each (see Pack)
    private readonly int[] _queue = new int[Span * Span * Span];
    private int _stamp;
    private Vector3 _lastCamChunk = new(float.NaN);
    private int _lastMeshVersion = -1;
    private int _lastVisibilityVersion = -1;
    private int _framesSinceWalk;

    /// <summary>Whether the position of <paramref name="chunk"/> was reached by the last walk, so it may be drawn.</summary>
    public bool Sees(Chunk chunk) =>
        SeesCell(MeshedChunkWindow.CellOf((int)chunk.Position.X, (int)chunk.Position.Y, (int)chunk.Position.Z));

    /// <summary><see cref="Sees"/> for the chunk position whose <see cref="MeshedChunkWindow.CellOf"/> cell this is.</summary>
    internal bool SeesCell(int cell) => !PostProcessConfig.ChunkCaveCullEnabled || _reached[cell] == _stamp;

    /// <summary>
    /// Whether the last walk left the loaded, meshed chunks: it reached the edge of the load radius, or a chunk not
    /// loaded or not meshed yet (open, and maybe a hole the far terrain shows through). False means every line of
    /// sight from the camera ends inside drawn chunks (a sealed cave), so nothing past them, the far LOD terrain
    /// included, can show.
    /// </summary>
    public bool SeesBeyondLoaded => !PostProcessConfig.ChunkCaveCullEnabled || _escaped;

    /// <summary>
    /// Whether the last walk reached anything that may hold sky light: a chunk whose last light flood lit a cell with
    /// sun (<see cref="Chunk.HasSkyLight"/>), or, where no flood says (a chunk not loaded or meshed yet, an all-air or
    /// enclosed one, the load radius's edge), one whose top lies within <see cref="Chunk.LightBorder"/> of the lowest
    /// terrain around its column, the deepest sun can spread. False means the camera sees only sunless chunks, deep in
    /// a cave or the hell: the sun's shadows fall on nothing in view and the far terrain, sky-exposed by definition,
    /// cannot show.
    /// </summary>
    public bool SeesSky => !PostProcessConfig.ChunkCaveCullEnabled || _seesSky;

    private bool _escaped = true;
    private bool _seesSky = true;
    // The walk's column source (null: no terrain known, so every estimate says "may see sky") and the lowest terrain
    // height per column it has read, which never changes for a column of one world
    private IColumnSource? _columns;
    private readonly Dictionary<(int X, int Z), int> _columnFloor = new();

    /// <summary>
    /// Re-walks the graph from the chunk holding <paramref name="eye"/> at once when the camera changed chunk or
    /// <paramref name="visibilityVersion"/> moved (an edit changed a set), and at most every
    /// <see cref="PostProcessConfig.CaveCullMeshRewalkFrames"/> frames when only <paramref name="meshVersion"/> moved
    /// (streaming; see <see cref="ChunkRenderLists"/>).
    /// </summary>
    public void Update(Vector3 eye, int meshVersion, int visibilityVersion, IColumnSource? columns = null)
    {
        // The floors cached below belong to one source
        if (!ReferenceEquals(columns, _columns)) _columnFloor.Clear();
        _columns = columns;
        var camChunk = (eye / Chunk.Size).Floor();
        _framesSinceWalk++;
        if (camChunk == _lastCamChunk)
        {
            if (meshVersion == _lastMeshVersion && visibilityVersion == _lastVisibilityVersion) return;
            if (visibilityVersion == _lastVisibilityVersion && _framesSinceWalk < PostProcessConfig.CaveCullMeshRewalkFrames)
                return;
        }
        _framesSinceWalk = 0;
        _lastCamChunk = camChunk;
        _lastMeshVersion = meshVersion;
        _lastVisibilityVersion = visibilityVersion;
        Walk((int)camChunk.X, (int)camChunk.Y, (int)camChunk.Z);
    }

    private void Walk(int cx, int cy, int cz)
    {
        // A fresh stamp forgets the last walk; wrapping back to the start clears the array
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_reached);
            _stamp = 1;
        }

        _escaped = false;
        _seesSky = false;
        var window = chunks.Meshed;
        var head = 0;
        var tail = 0;
        _reached[MeshedChunkWindow.CellOf(cx, cy, cz)] = _stamp;
        ReadSet(window, cx, cy, cz);
        Spread(0, 0, 0, 0, AllFaces);

        while (head < tail)
        {
            var node = _queue[head++];
            var (ox, oy, oz) = ((node & OffsetMask) - Reach, (node >> OffsetBits & OffsetMask) - Reach,
                (node >> 2 * OffsetBits & OffsetMask) - Reach);
            var entry = node >> EntryShift & 7;
            var dirs = node >> DirsShift & AllFaces;
            var set = ReadSet(window, cx + ox, cy + oy, cz + oz);
            // Out through the faces the set joins to the entry, never back against a direction the path already took
            Spread(ox, oy, oz, dirs, (int)(set >> entry * ChunkVisibility.Faces) & ~Opposites(dirs) & AllFaces);
        }

        // Steps out of the position at an offset from the camera's through every face in exits
        void Spread(int ox, int oy, int oz, int dirs, int exits)
        {
            for (; exits != 0; exits &= exits - 1)
            {
                var face = BitOperations.TrailingZeroCount(exits);
                var step = (face & 1) * 2 - 1;
                var (nx, ny, nz) = (ox, oy, oz);
                if (face < 2) nx += step;
                else if (face < 4) ny += step;
                else nz += step;
                if (nx * nx + ny * ny + nz * nz > ReachSq)
                {
                    // The sight line leaves the load radius here; the chunk it leaves stands in for what lies past it,
                    // whose columns may not exist yet
                    _escaped = true;
                    NoteSky(cx + ox, cy + oy, cz + oz, null);
                    continue;
                }

                ref var reached = ref _reached[MeshedChunkWindow.CellOf(cx + nx, cy + ny, cz + nz)];
                if (reached == _stamp) continue;
                reached = _stamp;
                _queue[tail++] = nx + Reach | ny + Reach << OffsetBits | nz + Reach << 2 * OffsetBits
                                 | (face ^ 1) << EntryShift | (dirs | 1 << face) << DirsShift;
            }
        }
    }

    // A queued node: the offset from the camera's chunk plus Reach per axis, the entry face and the directions taken
    private const int OffsetBits = 6;
    private const int OffsetMask = (1 << OffsetBits) - 1;
    private const int EntryShift = 3 * OffsetBits;
    private const int DirsShift = EntryShift + 3;
    private const int AllFaces = (1 << ChunkVisibility.Faces) - 1;

    // A face mask with every face swapped for its opposite (face ^ 1)
    private static int Opposites(int faces) => (faces & 0b010101) << 1 | (faces & 0b101010) >> 1;

    // The set of the reached position (x, y, z): open for a chunk not loaded or not meshed yet
    private ulong ReadSet(MeshedChunkWindow window, int x, int y, int z)
    {
        if (!window.TryGet(x, y, z, out var set, out var sky)) _escaped = true;
        if (!_seesSky) NoteSky(x, y, z, sky);
        return set;
    }

    // Folds one reached chunk into SeesSky: its flood's answer when it has one, else the terrain estimate
    private void NoteSky(int x, int y, int z, bool? known)
    {
        if (_seesSky) return;
        _seesSky = known ?? MaySeeSky(x, y, z);
    }

    // Sun seeds at the terrain height and spreads at most LightBorder cells, sideways too, so a chunk whose top lies
    // deeper than that under the lowest terrain of its 3x3 columns holds none. Unknown terrain may see sky.
    private bool MaySeeSky(int x, int y, int z)
    {
        var top = (y + 1) * Chunk.Size - 1;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!TryColumnFloor(x + dx, z + dz, out var floor)) return true;
            if (top + Chunk.LightBorder >= floor) return true;
        }
        return false;
    }

    private bool TryColumnFloor(int x, int z, out int floor)
    {
        if (_columnFloor.TryGetValue((x, z), out floor)) return true;
        if (_columns == null || !_columns.TryPeek(x, z, out var terrain) || terrain.IsEmpty) return false;
        floor = int.MaxValue;
        foreach (var height in terrain.Heights) floor = Math.Min(floor, height);
        _columnFloor[(x, z)] = floor;
        return true;
    }
}
