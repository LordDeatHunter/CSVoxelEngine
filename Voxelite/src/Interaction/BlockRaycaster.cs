using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Interaction;

/// <summary>
/// GL-free, main-thread voxel raycasting: the DDA walk the camera aims with and the
/// line-of-sight test combat uses. Extracted from <see cref="Camera"/> so the ray logic is a
/// pure function of the inputs rather than a method on the player.
/// </summary>
public static class BlockRaycaster
{
    /// <summary>
    /// Whether any targetable block cell lies on the segment from <paramref name="from"/> to
    /// <paramref name="to"/>: the line-of-sight test the punch uses so a slime behind a wall
    /// cannot be hit. Uses the same box-aware walk as <see cref="Raycast"/> (so flowers and
    /// thin wood are aimed through), and fluids never block.
    /// </summary>
    public static bool SegmentHitsBlock(Vector3 from, Vector3 to, ChunkManager chunkManager) =>
        SightHit(from, to, chunkManager, out _);

    /// <summary>
    /// Whether the segment from <paramref name="from"/> to the center of <paramref name="cell"/> (its minimum corner)
    /// meets no sight-blocking block before that cell: the cell itself never shields itself, so a swing reaches a
    /// bush it faces even though a bush stops a punch aimed at a mob behind it.
    /// </summary>
    public static bool ClearLineToCell(Vector3 from, Vector3 cell, ChunkManager chunkManager) =>
        !SightHit(from, cell + new Vector3(0.5f), chunkManager, out var hit) || hit == cell;

    // The first sight-blocking cell (its minimum corner) on the segment, if any
    private static bool SightHit(Vector3 from, Vector3 to, ChunkManager chunkManager, out Vector3 hitCell)
    {
        hitCell = Vector3.Zero;
        var delta = to - from;
        var distance = delta.Length();
        if (distance < 1e-4f) return false;

        // A diagonal segment crosses up to 3 cells per block traveled; cap the walk on cells
        // and stop on traveled distance, exactly like the capped shoulder-camera walk. The walk
        // is sight-only: a plant never stops a punch (BlockType.BlocksSightAt).
        var steps = Math.Max(1, (int)MathF.Ceiling(distance * 3f) + 2);
        return Raycast(from, delta / distance, distance, steps, stopAtRange: true,
            chunkManager, out hitCell, out _, out _, out _, includeFluids: false, sightOnly: true);
    }

    /// <summary>
    /// The raw box-aware DDA walk: steps <paramref name="origin"/>/<paramref name="direction"/>
    /// cell by cell and reports the first targetable cell. A fluid is targetable only when
    /// <paramref name="includeFluids"/> is set and the cell is a source, and a cell only counts
    /// when the ray enters one of its <see cref="BlockHitbox"/>es. <paramref name="stopAtRange"/>
    /// chooses a cell-count cap (<paramref name="cellCap"/>) for capped walks or a
    /// distance-derived cell budget for uncapped walks; every hit is still bounded by
    /// <paramref name="range"/>. <paramref name="hitT"/> is the distance along the ray to the hit.
    /// </summary>
    public static bool Raycast(Vector3 origin, Vector3 direction, float range, float cellCap, bool stopAtRange,
        ChunkManager chunkManager, out Vector3 hitPosition, out Vector3 hitNormal, out int hitBoxIndex,
        out float hitT, bool includeFluids, bool sightOnly = false)
    {
        // DDA iterations count cell boundaries, not distance traveled. Give distance-bounded
        // rays enough steps for the worst case of crossing three axes per block, then stop
        // at the same range boundary used to test each block shape. tMax holds distance to
        // the next cell boundary per axis.
        var currentPosition = origin.Floor();
        var step = direction.Sign();
        var tDelta = Vector3.Abs(Vector3.One / direction);
        var dist = Vector3.Distance(Vector3.Zero, direction);
        var stepLimit = stopAtRange ? cellCap : MathF.Ceiling(range * dist * 3f) + 1f;
        var lastStepNormal = Vector3.Zero;

        var tMax = new Vector3(
            (step.X > 0 ? currentPosition.X + 1 - origin.X : origin.X - currentPosition.X) * tDelta.X,
            (step.Y > 0 ? currentPosition.Y + 1 - origin.Y : origin.Y - currentPosition.Y) * tDelta.Y,
            (step.Z > 0 ? currentPosition.Z + 1 - origin.Z : origin.Z - currentPosition.Z) * tDelta.Z
        );

        hitPosition = Vector3.Zero;
        hitNormal = Vector3.Zero;
        hitBoxIndex = 0;
        hitT = 0f;

        for (var i = 0; i < stepLimit; i++)
        {
            // currentPosition components are floored floats, so the int casts are exact
            var cellX = (int)currentPosition.X;
            var cellY = (int)currentPosition.Y;
            var cellZ = (int)currentPosition.Z;
            var cellId = chunkManager.GetBlockGlobal(cellX, cellY, cellZ);

            if (TryHitCell(i, cellX, cellY, cellZ, cellId, currentPosition,
                    out hitT, out hitNormal, out hitBoxIndex))
            {
                hitPosition = currentPosition;
                return true;
            }

            if (Math.Min(tMax.X, Math.Min(tMax.Y, tMax.Z)) > range)
                break;

            if (tMax.X < tMax.Y && tMax.X < tMax.Z)
            {
                currentPosition.X += step.X;
                tMax.X += tDelta.X;
                lastStepNormal = new Vector3(-step.X, 0, 0);
            }
            else if (tMax.Y < tMax.Z)
            {
                currentPosition.Y += step.Y;
                tMax.Y += tDelta.Y;
                lastStepNormal = new Vector3(0, -step.Y, 0);
            }
            else
            {
                currentPosition.Z += step.Z;
                tMax.Z += tDelta.Z;
                lastStepNormal = new Vector3(0, 0, -step.Z);
            }
        }

        return false;

        bool TryHitCell(int step, int cellX, int cellY, int cellZ, ushort cellId, Vector3 cell,
            out float cellT, out Vector3 cellNormal, out int cellBox)
        {
            cellT = 0f;
            cellNormal = Vector3.Zero;
            cellBox = 0;

            // A fluid is hit only for a caller that asked for it, and then only as a source: a
            // flowing skirt is aimed through (Minecraft's SOURCE_ONLY), and the cell the eye is
            // already inside is skipped so swimming never targets the water on the player's face.
            var targetsCell = cellId != 0 && (!BlockType.IsFluid(cellId)
                || (includeFluids && step > 0 && FluidState.IsSource(chunkManager.GetStateGlobal(cellX, cellY, cellZ))));
            // A sight-only walk (the combat line of sight) walks through a block that does not
            // block sight (a plant): the plant still aims for mining, it just never stops a punch
            if (!targetsCell || !BlockType.TargetableAt(cellId)) return false;
            if (sightOnly && !BlockType.BlocksSightAt(cellId)) return false;

            // Every cell aims at its drawn shape: tree wood at its node and tubes, layered
            // snow at its stack depth, a facing block at its turned boxes (see BlockShape)
            var boxes = BlockShape.BoxesAt(cellId, chunkManager, cellX, cellY, cellZ);
            if (boxes == null || boxes.Length == 0)
            {
                cellNormal = EntryNormal(lastStepNormal, direction);
                if (!RayIntersectsBox(origin, direction, cell, cell + Vector3.One,
                        range, out cellT, out _))
                    return false;
                return true;
            }

            cellT = float.PositiveInfinity;
            cellBox = -1;
            for (var b = 0; b < boxes.Length; b++)
            {
                var boxMin = cell + boxes[b].Min;
                var boxMax = cell + boxes[b].Max;
                if (!RayIntersectsBox(origin, direction, boxMin, boxMax, range, out var t, out var normal))
                    continue;
                if (t >= cellT) continue;
                cellT = t;
                cellBox = b;
                cellNormal = normal;
            }

            if (cellBox < 0) return false;
            // The eye inside the box has no entry face: fall back to the cell entry.
            if (cellNormal == Vector3.Zero) cellNormal = EntryNormal(lastStepNormal, direction);
            return true;
        }
    }

    private static Vector3 EntryNormal(Vector3 lastStepNormal, Vector3 direction) =>
        lastStepNormal == Vector3.Zero ? -direction.Sign() : lastStepNormal;

    internal static bool RayIntersectsBox(Vector3 origin, Vector3 direction, Vector3 min, Vector3 max,
        float maxDistance, out float tEnter, out Vector3 normal)
    {
        tEnter = 0f;
        normal = Vector3.Zero;
        var tExit = float.PositiveInfinity;
        var hitAxis = -1;

        for (var axis = 0; axis < 3; axis++)
        {
            var o = axis == 0 ? origin.X : axis == 1 ? origin.Y : origin.Z;
            var d = axis == 0 ? direction.X : axis == 1 ? direction.Y : direction.Z;
            var lo = axis == 0 ? min.X : axis == 1 ? min.Y : min.Z;
            var hi = axis == 0 ? max.X : axis == 1 ? max.Y : max.Z;

            if (MathF.Abs(d) < 1e-8f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }

            var t1 = (lo - o) / d;
            var t2 = (hi - o) / d;
            var tNear = MathF.Min(t1, t2);
            var tFar = MathF.Max(t1, t2);
            if (tNear > tEnter || (tNear == tEnter && hitAxis < 0))
            {
                tEnter = tNear;
                hitAxis = axis;
            }
            tExit = MathF.Min(tExit, tFar);
            if (tEnter > tExit) return false;
        }

        if (tExit < 0f || tEnter > maxDistance) return false;
        if (tEnter < 0f)
        {
            tEnter = 0f;
            normal = Vector3.Zero;
            return true;
        }

        var sign = (hitAxis == 0 ? direction.X : hitAxis == 1 ? direction.Y : direction.Z) > 0f ? -1f : 1f;
        normal = hitAxis switch
        {
            0 => new Vector3(sign, 0f, 0f),
            1 => new Vector3(0f, sign, 0f),
            _ => new Vector3(0f, 0f, sign),
        };
        return true;
    }
}
