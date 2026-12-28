using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Mires;
using VoxelEngine.Simulation;

namespace VoxelEngine.Player;

/// <summary>
/// Reads the state of a player's body from the live chunk map alone, with no simulation state:
/// whether it stands on ground, swims, touches lava, and whether the cells that decide those
/// are loaded at all. The dedicated server judges every connected player through it (it never
/// simulates their bodies, only the positions their states report), and the local physics shares
/// its lava rule (<see cref="PlayerPhysics.UpdateWaterState"/>). GL-free; main thread only, like
/// every read of the live chunk map.
/// </summary>
public static class PlayerBodyProbe
{
    /// <summary>
    /// Whether the body's surroundings are loaded: the chunk of the feet cell and of the cell
    /// <see cref="NetworkConfig.NetGroundProbeBlocks"/> below the feet. When they are not,
    /// nothing about the body can be judged (an unloaded cell would read as air), so callers treat
    /// the body as unknown and judge nothing.
    /// </summary>
    public static bool IsKnown(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var x = MathUtils.FloorToInt(eye.X);
        var z = MathUtils.FloorToInt(eye.Z);
        return chunks.ChunkAt(x, MathUtils.FloorToInt(feet), z) != null
               && chunks.ChunkAt(x, MathUtils.FloorToInt(feet - NetworkConfig.NetGroundProbeBlocks), z) != null;
    }

    /// <summary>
    /// Whether the body stands on something: the body box lowered by
    /// <see cref="NetworkConfig.NetGroundProbeBlocks"/> collides under the player-body rule
    /// (<see cref="BodyCollision.BodyCollides"/>), or its feet stand in a sink block's soft layer
    /// (<see cref="SinkLayerTop"/>) or a mire (<see cref="MireAt"/>), which the client's physics treats as ground
    /// while the body sinks through it. A body already inside a solid reads grounded too, so a buried player is
    /// never billed a fall.
    /// </summary>
    public static bool Grounded(Vector3 eye, ChunkManager chunks) =>
        BodyCollision.BodyCollides(eye - new Vector3(0f, NetworkConfig.NetGroundProbeBlocks, 0f), chunks)
        || SinkLayerTop(eye, chunks) != null || MireAt(eye, chunks) != null;

    /// <summary>The mire (<see cref="MireContact"/>: quicksand, deep mud) the body is sunk in, or null.</summary>
    public static MireContact? MireAt(Vector3 eye, ChunkManager chunks) =>
        MireContact.Of(eye - new Vector3(0f, Camera.EyeHeight, 0f), PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight, chunks);

    /// <summary>
    /// Whether the body could have touched down within <paramref name="reach"/> blocks below this
    /// eye: the body box lowered by that much (plus <see cref="NetworkConfig.NetGroundProbeBlocks"/>)
    /// collides, so it straddles any ground top within that distance. The server reads it at the
    /// low point of a descent-then-rise, whose landing fell between two states.
    /// </summary>
    public static bool GroundedWithin(Vector3 eye, float reach, ChunkManager chunks) =>
        BodyCollision.BodyCollides(eye - new Vector3(0f, reach + NetworkConfig.NetGroundProbeBlocks, 0f), chunks);

    /// <summary>
    /// Whether a bounce block (a slime block) lies under the body's footprint within
    /// <paramref name="depth"/> blocks below the feet (at least the cell just under them). An
    /// unloaded cell reads as air, so it bounces nothing.
    /// </summary>
    public static bool BounceWithin(Vector3 eye, float depth, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var top = MathUtils.FloorToInt(feet - SinkLayer.FeetTolerance);
        var bottom = Math.Min(top, MathUtils.FloorToInt(feet - depth));
        FootprintCells(eye, out var minX, out var minZ, out var maxX, out var maxZ);
        for (var y = top; y >= bottom; y--)
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (BlockType.BouncesAt(chunks.GetBlockGlobal(x, y, z)))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The top of the sink block's soft layer the feet stand in (<see cref="SinkLayer.FeetIn"/>), read
    /// over the body's footprint in the cell just under the feet, or null when they stand in none.
    /// An unloaded cell reads as air, so it holds no layer.
    /// </summary>
    public static float? SinkLayerTop(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var y = MathUtils.FloorToInt(feet - SinkLayer.FeetTolerance);
        FootprintCells(eye, out var minX, out var minZ, out var maxX, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (SinkLayer.FeetIn(feet, y, BlockType.SinkOf(chunks.GetBlockGlobal(x, y, z))))
                return y + 1f;
        }
        return null;
    }

    /// <summary>
    /// Whether a landing here is cushioned and bills no fall damage: a bounce block (a slime block)
    /// or a soft-landing block (a cloud) lies under any part of the body's footprint, in the cell
    /// just under the feet (which, for a body sunk into a soft layer, is that block's own cell).
    /// The fall tracker reads it in singleplayer and on the server alike.
    /// </summary>
    public static bool LandingCushioned(Vector3 eye, ChunkManager chunks)
    {
        var y = MathUtils.FloorToInt(eye.Y - Camera.EyeHeight - SinkLayer.FeetTolerance);
        FootprintCells(eye, out var minX, out var minZ, out var maxX, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (BlockType.BouncesAt(id) || BlockType.SoftLandingAt(id))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The fastest the body may fall where it stands: the smallest <see cref="BlockType.FallSpeedOf"/> among the
    /// pass-through blocks its box overlaps (a cobweb catches a fall), or 0 when none of them holds a fall. The local
    /// physics caps its descent with it and both fall trackers forget a fall it holds.
    /// </summary>
    public static float FallCap(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feet, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feet + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        var cap = 0f;
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var speed = BlockType.FallSpeedOf(chunks.GetBlockGlobal(x, y, z));
            if (speed > 0f && (cap == 0f || speed < cap)) cap = speed;
        }
        return cap;
    }

    /// <summary>
    /// Whether the body hangs on something it can climb: its box overlaps the middle of a climbable cell (a rope's
    /// strand, <see cref="PlayerConfig.ClimbGrabHalfWidth"/> either side of the cell's center), so brushing the
    /// cell's edge grabs nothing. The local physics climbs on it and both fall trackers forget a fall it catches.
    /// </summary>
    public static bool OnClimbable(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feet, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feet + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        const float grab = PlayerConfig.ClimbGrabHalfWidth;
        for (var x = minX; x <= maxX; x++)
        {
            if (max.X <= x + 0.5f - grab || min.X >= x + 0.5f + grab) continue;
            for (var z = minZ; z <= maxZ; z++)
            {
                if (max.Z <= z + 0.5f - grab || min.Z >= z + 0.5f + grab) continue;
                for (var y = minY; y <= maxY; y++)
                    if (BlockType.IsClimbable(chunks.GetBlockGlobal(x, y, z)))
                        return true;
            }
        }
        return false;
    }

    /// <summary>Whether what the body is in holds its fall, so a fall tracker forgets the drop so far: a block with a
    /// fall speed (<see cref="FallCap"/>, a cobweb), a mire it plunges into or one it climbs (<see cref="OnClimbable"/>, a
    /// rope).</summary>
    public static bool HoldsFall(Vector3 eye, ChunkManager chunks) =>
        FallCap(eye, chunks) > 0f || OnClimbable(eye, chunks) || MireAt(eye, chunks) != null;

    /// <summary>
    /// Movement speed multiplier from the pass-through blocks the body overlaps: the smallest
    /// <see cref="BlockType.MovementSpeedOf"/> among them, or 1 when none. A block with a positive movement speed does not
    /// collide (<see cref="BodyCollision.BodyCollides"/>) but slows a walk through it (leaves, a cobweb, a mire).
    /// </summary>
    public static float MoveFactor(Vector3 eye, ChunkManager chunks)
    {
        var feet = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feet, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feet + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        var factor = 1f;
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var speed = BlockType.MovementSpeedOf(chunks.GetBlockGlobal(x, y, z));
            if (speed > 0f && speed < factor) factor = speed;
        }
        return factor;
    }

    /// <summary>The slipperiest friction of the ground under the body's footprint, the default over none.</summary>
    public static float GroundFriction(Vector3 eye, ChunkManager chunks)
    {
        var y = MathUtils.FloorToInt(eye.Y - Camera.EyeHeight - 0.02f);
        FootprintCells(eye, out var minX, out var minZ, out var maxX, out var maxZ);
        var friction = float.PositiveInfinity;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (BlockType.IsSolidCell(id, chunks.GetStateGlobal(x, y, z)))
                friction = MathF.Min(friction, BlockType.FrictionOf(id));
        }
        return float.IsFinite(friction) ? friction : BlockType.DefaultFriction;
    }

    // The block columns the body's footprint covers
    private static void FootprintCells(Vector3 eye, out int minX, out int minZ, out int maxX, out int maxZ)
    {
        minX = MathUtils.FloorToInt(eye.X - PlayerPhysics.PlayerRadius);
        maxX = MathUtils.FloorToInt(eye.X + PlayerPhysics.PlayerRadius);
        minZ = MathUtils.FloorToInt(eye.Z - PlayerPhysics.PlayerRadius);
        maxZ = MathUtils.FloorToInt(eye.Z + PlayerPhysics.PlayerRadius);
    }

    /// <summary>
    /// Whether any cell of the body from its feet to its eye holds hot water (<see cref="ChunkManager.IsHotWater"/>: water
    /// a <c>heatsWater</c> block, a hot spring's sulfur, keeps hot), so a body wading or soaking in a spring is warmed.
    /// </summary>
    public static bool InHotWater(Vector3 eye, ChunkManager chunks)
    {
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, eye.Y - Camera.EyeHeight, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, eye.Y, eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
            if (chunks.IsHotWater(x, y, z))
                return true;
        return false;
    }

    /// <summary>
    /// Whether the body swims: a fluid surface over its footprint reaches above the feet, within
    /// <see cref="PlayerPhysics.SwimDepth"/> of them. The same test as the swim half of
    /// <see cref="PlayerPhysics.UpdateWaterState"/>; keep the two together.
    /// </summary>
    public static bool InWater(Vector3 eye, ChunkManager chunks) => InFluid(eye, chunks, wetOnly: false);

    /// <summary>
    /// Whether the body stands or swims in water (<see cref="BlockType.IsWater"/>): <see cref="InWater"/> over the
    /// fluids that wet only, so a wade through oil or lava cools nobody and conducts no spell.
    /// </summary>
    public static bool InWetFluid(Vector3 eye, ChunkManager chunks) => InFluid(eye, chunks, wetOnly: true);

    // A fluid cell that is water, or a plant standing in water (kelp)
    private static bool IsWetCell(ushort id) => BlockType.IsWater(BlockType.IsFluid(id) ? id : BlockType.SubmergedInById[id]);

    private static bool InFluid(Vector3 eye, ChunkManager chunks, bool wetOnly)
    {
        var feetY = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feetY, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feetY + PlayerPhysics.SwimDepth,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (chunks.GetFluidSurfaceGlobal(x, y, z) > feetY
                && (!wetOnly || IsWetCell(chunks.GetBlockGlobal(x, y, z))))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether the eye is under a fluid surface (the eye cell's own fluid height, so a one-block
    /// pool's 8/9 surface leaves a standing eye dry), and which fluid that is (<paramref name="fluid"/>, 0 where the
    /// eye cell holds none): what burns, drowns and fogs the view is the fluid's own data. The one eye rule
    /// <see cref="PlayerPhysics.UpdateWaterState"/>, the shoulder camera's eye and the server's drowning all read.
    /// </summary>
    public static bool EyeInFluid(Vector3 eye, ChunkManager chunks, out ushort fluid)
    {
        fluid = 0;
        var (x, y, z) = eye.BlockCell();
        if (eye.Y >= chunks.GetFluidSurfaceGlobal(x, y, z))
            return false;
        if (chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsFluid(id)) fluid = id;
        return true;
    }

    /// <summary>Whether the eye is under a fluid (<see cref="EyeInFluid"/>) or a mire, and which block covers it: what the
    /// view shows.</summary>
    public static bool EyeCovered(Vector3 eye, ChunkManager chunks, out ushort cover) =>
        MireContact.Covers(eye, chunks, out cover) || EyeInFluid(eye, chunks, out cover);

    /// <summary>Whether the body cannot breathe where its eye is, so its air runs out: under a fluid that does not burn it, or
    /// under a mire. The one drowning rule, read by singleplayer and the server.</summary>
    public static bool CannotBreathe(Vector3 eye, ChunkManager chunks) =>
        EyeCovered(eye, chunks, out var cover) && !BurningFluid.Is(cover);

    /// <summary>
    /// Whether any cell of the body box holds a burning fluid (a fluid with a light emission:
    /// lava). Lava burns on body contact, not just eye contact, so a wade through a shallow pool
    /// keeps the eye dry but still hurts. An unloaded cell is not lava.
    /// </summary>
    public static bool InLava(Vector3 eye, ChunkManager chunks)
    {
        var feetY = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feetY, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feetY + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        return BurningFluid.AnyInBox(min, max, chunks);
    }

    /// <summary>
    /// How fast the body wades and swims: the slowest <see cref="BlockType.SwimSpeedOf"/> among the cells its box
    /// overlaps (a thick fluid drags on any contact, so a wade through a shallow dip is slow too), 1 when it touches only
    /// water or no fluid. An unloaded cell drags nothing.
    /// </summary>
    public static float SwimFactor(Vector3 eye, ChunkManager chunks)
    {
        var feetY = eye.Y - Camera.EyeHeight;
        var min = new Vector3(eye.X - PlayerPhysics.PlayerRadius, feetY, eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(eye.X + PlayerPhysics.PlayerRadius, feetY + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        var factor = 1f;
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            if (chunks.TryGetCell(x, y, z, out var id, out _))
                factor = MathF.Min(factor, BlockType.SwimSpeedOf(id));
        }
        return factor;
    }

    /// <summary>
    /// Whether a body with its eye at <paramref name="eye"/> stands in a lit campfire (<see cref="CampfireManager.IsBodyInLit"/>).
    /// </summary>
    public static bool OnLitCampfire(Vector3 eye, CampfireManager campfires) =>
        campfires.IsBodyInLit(eye.X, eye.Y - Camera.EyeHeight, eye.Z, PlayerPhysics.PlayerRadius);

    /// <summary>Whether a body with its eye at <paramref name="eye"/> stands in or on a burning block
    /// (<see cref="Simulation.Fire.BlockFireManager.Touches"/>).</summary>
    public static bool InBlockFire(Vector3 eye, Simulation.Fire.BlockFireManager fires) =>
        fires.Touches(eye.X, eye.Y - Camera.EyeHeight, eye.Z, PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight);
}
