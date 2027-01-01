using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Core;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>
/// The way a <see cref="TRex"/> on its feet breaks for itself: the leaves and thin tree wood its body walks into go down
/// through the ordinary break path (<see cref="BlockEditor.RemoveBlock"/>), so every hook of a block edit runs and a cut tree
/// topples. Rock, thick trunks and whatever a player placed stay. Authoritative side only.
/// </summary>
internal sealed class TRexTrample(BlockEditor edits)
{
    // Nobody: it breaks its way for no player, and what it breaks drops nothing
    private readonly PlayerContext _nobody = new(Inventory.Empty()) { IsCreative = true };
    private float _in;

    /// <summary>One frame of <paramref name="rex"/> among the blocks.</summary>
    public void Update(TRex rex, ChunkManager chunks, float deltaTime)
    {
        _in -= deltaTime;
        if (_in > 0f || !rex.IsUp || rex.IsDying) return;
        var velocity = rex.Velocity;
        // Only on its way, or trying to be
        if (!rex.IsPushing && velocity.X * velocity.X + velocity.Z * velocity.Z < 0.25f) return;
        _in = TRexConfig.TrampleEverySeconds;

        var half = rex.BodyHalfExtent + TRexConfig.TrampleMarginBlocks;
        var ahead = rex.Feet + rex.FacingDirection * TRexConfig.TrampleAheadBlocks;
        var min = Vector3.Min(rex.Feet, ahead) - new Vector3(half, 0f, half);
        var max = Vector3.Max(rex.Feet, ahead) + new Vector3(half, rex.BodyHeight, half);
        var (x0, y0, z0) = (min + new Vector3(0f, 0.05f, 0f)).BlockCell();
        var (x1, y1, z1) = max.BlockCell();
        var left = TRexConfig.TrampleCells;
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
                for (var z = z0; z <= z1; z++)
                {
                    if (!GivesWay(chunks, x, y, z)) continue;
                    // A tree falls the way it walks
                    _nobody.Eye = rex.Position;
                    edits.RemoveBlock(new Vector3(x, y, z), _nobody, predicted: false);
                    if (--left <= 0) return;
                }
    }

    /// <summary>Whether the block in a cell gives way: a leaf, or tree wood thin enough, that no player placed.</summary>
    public static bool GivesWay(ChunkManager chunks, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out var state) || id == 0) return false;
        var soft = TreeGenerator.IsLeaf(id)
                   || (BlockType.IsTreeWood(id) && !WoodState.IsDetached(state)
                       && WoodState.DiameterPx(state) <= TRexConfig.TrampleMaxDiameterPx);
        return soft && !chunks.IsPlayerPlaced(x, y, z);
    }
}
