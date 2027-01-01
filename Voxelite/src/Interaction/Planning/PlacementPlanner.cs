using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Interaction.Planning;

/// <summary>
/// The rules of one placement: which cells a block set against a face fills, as what, and whether it may
/// (<see cref="PlacementPlan"/>). It writes nothing and says nothing, so <see cref="BlockPlacer"/> places by it and
/// previews by it alike. Owned by <see cref="BlockPlacer"/>; main thread only.
/// </summary>
internal sealed class PlacementPlanner(World world, ChunkManager chunks, FallingBlockManager falling)
{
    /// <summary>
    /// Plans <paramref name="blockId"/> against the face of <paramref name="hit"/> with outward normal
    /// <paramref name="normal"/>. The filled cell is the neighbor across that face, or the hit cell itself when it holds a
    /// stack a placement may take over (layered snow). Live cubes and bodies refuse solid blocks, a fragile block needs
    /// something to hold it, and a block of several cells needs room for each. <paramref name="viewDirection"/> is the
    /// placing player's look, which faces a block that takes its facing from it (stairs, <see cref="Placement.LookFacing"/>).
    /// Null when nothing could go there at all: an unloaded cell, or a face the block cannot be mounted on.
    /// </summary>
    internal PlacementPlan? Plan(Vector3 hit, Vector3 normal, ushort blockId, byte state, Vector3 viewDirection)
    {
        var place = Placement.TargetCell(hit, normal, world.Edits.BlockIdAt(hit),
            chunks.GetStateGlobal((int)hit.X, (int)hit.Y, (int)hit.Z), blockId);
        // A rope held against a rope lengthens it: the new cell goes under the chain's lowest
        if (BlockSupport.TryChainEnd(blockId, hit, chunks, out var chainEnd)) place = chainEnd;
        if (!chunks.Chunks.ContainsKey(VoxelCoords.ChunkPosOf(place))) return null;

        // A torch against a block's side becomes its wall torch, leaning out from that wall (the
        // facing rides in the state byte); under a ceiling it has nothing to hang from
        if (!Placement.TryMount(blockId, state, normal, place == hit, viewDirection, out blockId, out state)) return null;

        var type = BlockType.ById[blockId];
        var inGarden = world.Placer.RefusedByGarden(place, blockId, quiet: true);
        // A big wheel fills nine cells or none (WheelEdits, which knows what each of them may stand in)
        if (type is { WheelRimId: not 0 })
        {
            var wheel = world.Wheels.Plan(place, blockId, state);
            return inGarden ? wheel with { Fits = false, Refusal = GardenManager.RefusalText } : wheel with { Refusal = RefusalAt(wheel.Cells) };
        }

        // A placed log is building material, not part of a tree: it is a plain full cube that
        // never connects to tree wood around it and never fells (see TreeWoodShape.Connects)
        if (BlockType.IsTreeWood(blockId) && state == 0) state = WoodState.Detached;
        // A placed leaf is decoration, not canopy: persistent, so no missing tip ever decays it
        if (TreeGenerator.IsLeaf(blockId) && state == 0) state = LeafState.Encode(0, persistent: true);
        // A door set beside a single door's free edge hangs mirrored, so the two make a double door
        if (type is { SideHinged: true }) state = DoubleDoor.PlacedState(chunks, place, DoorState.Facing(state));

        var fits = !inGarden && MainFits(place, blockId, state);
        List<PlannedCell> cells = [new(place, blockId, state)];
        // A door needs the cell above free for its upper half too, or nothing is placed or spent
        if (type is { UpperHalfId: not 0 and var upperId })
        {
            cells.Add(new(place + Vector3.UnitY, upperId, Placement.PlacedStageOf(upperId, state)));
            fits = fits && PartnerFits(place + Vector3.UnitY, upperId);
        }
        // A pole raises its upper parts over itself, each facing as it does, or nothing is placed or spent
        var above = place;
        foreach (var part in type?.RaisesIds ?? [])
        {
            above += Vector3.UnitY;
            cells.Add(new(above, part, BlockType.ById[part]!.HasHorizontalFacing ? state : (byte)0));
            fits = fits && PartnerFits(above, part);
        }
        // A wide block's side half goes to the placer's right (a long block's behind it, away from the placer); with
        // only the opposite cell free the main half moves there so the side half takes the aimed cell; with neither,
        // nothing is placed or spent
        if (type is { SideHalfId: not 0 and var sideId })
        {
            var offset = TallBlock.SideOffset(state & 3, type.SideHalfBehind);
            var side = place + offset;
            if (!PartnerFits(side, sideId))
            {
                if (PartnerFits(place - offset, blockId))
                {
                    cells[0] = new(place - offset, blockId, state);
                    side = place;
                }
                else
                {
                    fits = false;
                }
            }
            cells.Add(new(side, sideId, state));
        }
        return new PlacementPlan(cells, fits, inGarden ? GardenManager.RefusalText : RefusalAt(cells));
    }

    // What an unseen block in the way of one of the cells has to say (the space over a museum pedestal)
    private string? RefusalAt(IEnumerable<PlannedCell> cells)
    {
        foreach (var (cell, _, _) in cells)
            if (BlockType.ById[world.Edits.BlockIdAt(cell)]?.PlacementRefusal is { } refusal)
                return refusal;
        return null;
    }

    // Whether the block's own half may go into the aimed cell
    private bool MainFits(Vector3 cell, ushort blockId, byte state)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (!chunks.TryGetCell(x, y, z, out var existing, out var existingState)
            || !Placement.CanOccupy(existing, existingState, blockId))
            return false;
        // A flame water puts out (a torch) is never set into water or any other fluid
        if (BlockType.IsDoused(blockId) && BlockType.IsFluid(existing)) return false;
        if (!IsClear(cell, blockId)) return false;
        // Fragile blocks need something solid holding them up (the ground, or the wall a wall
        // torch hangs on), a torch a full block face: a flower planted into mid-air would hover
        // until anything remeshed it, so the placement fails and the caller keeps its item
        return !BlockSupport.TryGetSupportCell(blockId, state, cell, out var support)
               || BlockSupport.CanHold(blockId, world.Edits.BlockIdAt(support),
                   chunks.GetStateGlobal((int)support.X, (int)support.Y, (int)support.Z));
    }

    /// <summary>Whether nothing that is no block (a live falling cube, a body, a track) is in the way of
    /// <paramref name="blockId"/> in <paramref name="cell"/>.</summary>
    internal bool IsClear(Vector3 cell, ushort blockId)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        // A live cube owns its cell until it lands: placing into one would cement the cube
        // inside the new block, so the placement fails and the caller keeps its item.
        if (falling.OverlapsAny(x, y, z)) return false;
        // A solid block inside a player's or a mob's body would trap them (or force the physics to
        // shove them out); non-solid blocks are fine to stand in. Flying is noclip but the
        // placement is still refused, so dropping out of flight never leaves the player buried.
        if (BlockType.IsSolid(blockId) && world.Placer.BodyBlocksPlacement(cell)) return false;
        // Track crosses cells without filling them: a solid block where its rails or a rider go is refused
        return !BlockType.IsSolid(blockId) || !world.Railway.KeepsFree(x, y, z);
    }

    // Whether a two-cell block's other half (a door's top, a workbench's side) may go into the cell: loaded, holding
    // nothing a placement may not take over, no live falling cube in it and no body in the way
    private bool PartnerFits(Vector3 cell, ushort id)
    {
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        if (!chunks.TryGetCell(x, y, z, out var existing, out var state) || !Placement.CanOccupy(existing, state, id))
            return false;
        if (falling.OverlapsAny(x, y, z) || world.Placer.RefusedByGarden(cell, id, quiet: true)) return false;
        return !(BlockType.IsSolid(id) && world.Placer.BodyBlocksPlacement(cell));
    }
}
