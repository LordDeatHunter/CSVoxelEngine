using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// CPU-side mesh of one chunk, produced off the main thread. The opaque lists become the
/// chunk's normal mesh; the translucent ones its fluid mesh, drawn blended after everything
/// opaque so the sea floor shows through the water. <paramref name="HasWater"/> says whether
/// any of those translucent quads are fluid — glass lands in the same lists.
/// </summary>
public record ChunkMeshData(List<Vertex> Vertices, List<uint> Indices,
    List<Vertex> TranslucentVertices, List<uint> TranslucentIndices, bool HasWater)
{
    /// <summary>
    /// The chunk's own 16^3 cells of the light flood this mesh was built with, packed
    /// <c>sun &lt;&lt; 4 | block</c> (levels 0..15) in <see cref="Chunk.Idx"/> order, or null
    /// when the build skipped the light flood (all-air or fully enclosed).
    /// </summary>
    public byte[]? Light { get; init; }

    /// <summary>Whether any of the fluid quads mirror the world (water): only those need the planar reflection,
    /// while every fluid still wants the scene copies (oil's edge reads the depth behind it).</summary>
    public bool HasMirror { get; init; }

    /// <summary>
    /// Local <see cref="Chunk.Idx"/> indices of the chunk's exposed hot-fluid cells
    /// (<see cref="Chunk.IsHotFluidVent"/>), or null when there are none.
    /// </summary>
    public ushort[]? HotFluidVents { get; init; }

    /// <summary>Local <see cref="Chunk.Idx"/> indices of the chunk's hot-spring water tops (their
    /// vents steam), or null when there are none.</summary>
    public ushort[]? SpringVents { get; init; }

    /// <summary>Local <see cref="Chunk.Idx"/> indices of the cells mist hangs at on a fall that frays into spray
    /// (<c>flow.frays</c>): where it leaves the land and where it ends, or null when there are none.</summary>
    public ushort[]? SprayVents { get; init; }

    /// <summary>The cells where moving water comes down onto flat water and the sides it foams at
    /// (<see cref="Meshing.FoamFeet"/>), or null when there are none.</summary>
    public ushort[]? FoamFeet { get; init; }

    /// <summary>
    /// Chunk-local points of the flames of the blocks that burn one (<see cref="BlockType.FlamePoints"/>,
    /// already turned to each cell's facing), or null when there are none.
    /// </summary>
    public Vector3[]? FlamePoints { get; init; }

    /// <summary>A sample of the faces that grew crystals (<see cref="SpikeFace"/>), which sparkle, or null when there
    /// are none.</summary>
    public uint[]? SpikeFaces { get; init; }

    /// <summary>
    /// Local <see cref="Chunk.Idx"/> indices of the chunk's chest cells, or null when there are none. A chest has
    /// no quads in the chunk mesh: the chest pass draws it from the shared chest model, so its lid can swing.
    /// </summary>
    public ushort[]? ChestCells { get; init; }

    /// <summary>
    /// Local <see cref="Chunk.Idx"/> indices of the chunk's cells whose model has moving parts (a power block, a
    /// machine structure's anchor), or null when there are none. The chunk mesh holds only the elements that stand
    /// still; the part pass draws the rest posed.
    /// </summary>
    public ushort[]? PartCells { get; init; }

    /// <summary>Which of the chunk's faces see each other through its open cells (<see cref="ChunkVisibility"/>):
    /// every pair for an all-air chunk, none for a solid one.</summary>
    public ulong Visibility { get; init; } = ChunkVisibility.All;

    /// <summary>Whether any of the chunk's own cells holds sun (sky) light, from the light flood; null when the build
    /// ran no flood (an all-air or fully enclosed chunk), where the cave cull estimates it from the terrain.</summary>
    public bool? HasSkyLight { get; init; }

    /// <summary>First index of the shadow caster range, which runs to the end of <see cref="Indices"/>
    /// (<see cref="ShadowCasterMesh"/>); 0 when the build made no caster quads, so the cascades draw the whole mesh.</summary>
    public int CasterIndexStart { get; init; }

    /// <summary>How many trailing <see cref="Indices"/> are depth-only caster quads, which only the shadow
    /// cascades draw; the camera and the mirror draw the indices before them.</summary>
    public int CasterIndexCount { get; init; }

    /// <summary>First index of the leaf fringe fins (<see cref="LeafFringe"/>), near the tail of the camera range, before
    /// the turf overlays and the caster quads: every fin's first winding, then every fin's second (<see cref="ShadowCasterMesh.Compose"/>).
    /// Meaningful only when <see cref="FinIndexCount"/> is not 0.</summary>
    public int FinIndexStart { get; init; }

    /// <summary>How many indices the fins part holds, both windings (0 when the build laid out no fins part: no fins,
    /// no caster range, or a mesh too big to reorder, whose fins then stay among the other quads).</summary>
    public int FinIndexCount { get; init; }

    /// <summary>How many indices the turf overlays (<see cref="TopSpread"/>) hold, the very tail of the camera range right
    /// before the caster quads; 0 in the same cases as <see cref="FinIndexCount"/>.</summary>
    public int SpreadIndexCount { get; init; }

    /// <summary>Where each face direction's bucket of the solid part (the list's head, from index 0) ends; all zero when
    /// the build made no solid part (<see cref="ShadowCasterMesh"/>).</summary>
    public FaceBucketEnds SolidFaceEnds { get; init; }

    /// <summary>Whether open faces went without their crystals or rocks, the chunk being out of <see cref="ClusterReach"/>.</summary>
    public bool LeftOutClusters { get; init; }

    /// <summary>The chunk's <see cref="Chunk.Edits"/> when the build began: every one of those writes is in this mesh.</summary>
    public int Edits { get; internal set; }

    /// <summary>Where in the chunk the camera range's geometry lies (<see cref="ChunkOccupancy"/>); empty on a server,
    /// which draws nothing.</summary>
    public ChunkOccupancy Occupancy { get; init; }
}
