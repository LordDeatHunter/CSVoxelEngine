using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;

namespace VoxelEngine.Chunks;

/// <summary>
/// The cave cull: which loaded chunks a line of sight from the camera's chunk can reach through open cells, walked
/// over the chunks' face-to-face visibility sets (<see cref="ChunkVisibility"/>, the Minecraft "advanced cave culling"
/// search). From the camera's chunk every face is open; a chunk entered through one face is left only through the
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

    private readonly int[] _visited = new int[Span * Span * Span];
    private readonly Queue<(int X, int Y, int Z, int Entry, int Dirs)> _queue = new(4096);
    private int _stamp;
    private Vector3 _lastCamChunk = new(float.NaN);
    private int _lastMeshVersion = -1;
    private int _lastVisibilityVersion = -1;
    private int _framesSinceWalk;

    /// <summary>Whether <paramref name="chunk"/> was reached by the last walk, and so may be drawn.</summary>
    public bool Sees(Chunk chunk) => !PostProcessConfig.ChunkCaveCullEnabled || chunk.CaveStamp == _stamp;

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
        // A fresh stamp marks both the visited cells and the chunks reached; wrapping back to 0 clears the array
        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_visited);
            _stamp = 1;
        }

        _queue.Clear();
        _escaped = false;
        _seesSky = false;
        Visit(cx, cy, cz, cx, cy, cz);
        Mark(cx, cy, cz);
        for (var face = 0; face < ChunkVisibility.Faces; face++)
            Enqueue(cx, cy, cz, cx, cy, cz, face, 0);

        while (_queue.TryDequeue(out var node))
        {
            var set = Mark(node.X, node.Y, node.Z);
            for (var face = 0; face < ChunkVisibility.Faces; face++)
            {
                // Never back against a direction the path already took
                if ((node.Dirs >> (face ^ 1) & 1) != 0) continue;
                if (!ChunkVisibility.Connected(set, node.Entry, face)) continue;
                Enqueue(cx, cy, cz, node.X, node.Y, node.Z, face, node.Dirs);
            }
        }
    }

    private void Enqueue(int cx, int cy, int cz, int x, int y, int z, int face, int dirs)
    {
        var (dx, dy, dz) = ChunkVisibility.Step(face);
        var (nx, ny, nz) = (x + dx, y + dy, z + dz);
        var (ox, oy, oz) = (nx - cx, ny - cy, nz - cz);
        if (ox * ox + oy * oy + oz * oz > Reach * Reach)
        {
            // The sight line leaves the load radius here; the chunk it leaves stands in for what lies past it, whose
            // columns may not exist yet
            _escaped = true;
            NoteSky(x, y, z, null);
            return;
        }
        if (!Visit(cx, cy, cz, nx, ny, nz)) return;
        _queue.Enqueue((nx, ny, nz, face ^ 1, dirs | 1 << face));
    }

    // Claims the cell at (x, y, z) for this walk; false when it is out of reach or already claimed
    private bool Visit(int cx, int cy, int cz, int x, int y, int z)
    {
        var (ox, oy, oz) = (x - cx, y - cy, z - cz);
        var i = ((ox + Reach) * Span + oy + Reach) * Span + oz + Reach;
        if (_visited[i] == _stamp) return false;
        _visited[i] = _stamp;
        return true;
    }

    // Stamps the chunk at (x, y, z) as reached and returns its set: open for a chunk not loaded or not meshed yet
    private ulong Mark(int x, int y, int z)
    {
        if (!chunks.TryGetValue(x, y, z, out var chunk))
        {
            _escaped = true;
            NoteSky(x, y, z, null);
            return ChunkVisibility.All;
        }
        chunk.CaveStamp = _stamp;
        if (chunk.IsMeshed)
        {
            NoteSky(x, y, z, chunk.HasSkyLight);
            return chunk.Visibility;
        }
        _escaped = true;
        NoteSky(x, y, z, null);
        return ChunkVisibility.All;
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
