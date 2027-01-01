using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// How a block turns into chunk geometry. <see cref="Model"/> emits the baked quads of its
/// JSON model; the others are procedural emitters that predate models or need per-cell state
/// and still own their own geometry (ankle-high pebble clusters,
/// crossed-stick branch piles, layered snow boxes, the sloped translucent tops of a fluid).
/// <see cref="TreeWood"/> is the reworked trees' wood: one block per species whose thickness
/// and parent direction live in the cell's state byte (<see cref="WoodState"/>), drawn as a node
/// box plus one tube toward every connected neighbor (<see cref="TreeWoodShape"/>), or as a
/// plain culled cube at full thickness.
/// <see cref="Quern"/> replays only its model's base quads: the plate and handle spin as a
/// dynamic entity (see <see cref="QuernRenderer"/>), so the chunk never holds them.
/// <see cref="Multiblock"/> and <see cref="MultiblockPart"/> are the two halves of a structure
/// that spans a cubic volume of cells (2x2x2 for the kiln, <c>multiblock.size</c>): the anchor (the volume's minimum corner) emits its whole
/// baked model — authored in 0..16 * size model units and pre-rotated to each facing, see
/// <see cref="MultiblockShape"/> — turned to the facing in the cell's state byte, while each of
/// the other cells is a part that draws nothing at all and only exists so the volume is
/// solid and can be mined.
/// <see cref="Pane"/> is a glass pane: a thin center post plus an arm toward every neighboring
/// pane or solid full cube, derived from the neighbors at mesh time (see <see cref="PaneShape"/>);
/// its model only supplies the tiles and the icon.
/// <see cref="Beam"/> is a timber beam: an 8 px square beam along the axis its state byte names, plus a stub toward
/// every neighbor beam that points at it, so beams join in a T or a + (see <see cref="BeamShape"/>).
/// <see cref="Pipe"/> is a pipe: a core plus an arm toward every pipe of its kind and every container it reaches into, on
/// the sides its state byte leaves on (see <see cref="PipeShape"/>); its model only supplies the tile and the icon.
/// <see cref="WheelRim"/> is one of the eight cells round a big wheel's hub (see <see cref="WheelShape"/>): it draws
/// nothing, since the hub's model, which turns, covers the whole disc.
/// </summary>
public enum BlockRenderer
{
    Model,
    TreeWood,
    Pebbles,
    BranchPile,
    IngotPile,
    Fluid,
    Quern,
    SnowLayers,
    Multiblock,
    MultiblockPart,
    Pane,
    Beam,
    Pipe,
    WheelRim,
    /// <summary>A machine being built (<see cref="Simulation.Building.BuildingSite"/>): the chunk meshes nothing, the parts
    /// in it draw as an entity pass.</summary>
    BuildingSite,
}
