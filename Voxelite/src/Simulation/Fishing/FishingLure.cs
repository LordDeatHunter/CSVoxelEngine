using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.Fishing;

/// <summary>
/// A cast lure: the bobber at the end of a player's line, GL-free. On the authoritative side it flies under
/// <see cref="FishingConfig.LureGravityScale"/> of the usual pull, floats on water with its middle
/// <see cref="FishingConfig.LureFloatDepthBlocks"/> under the surface (dipping to
/// <see cref="FishingConfig.LureBiteDipBlocks"/> while a fish has it), rests on whatever solid it lands on and burns up
/// in lava (<see cref="Burned"/>). One fish at a time can take it (<see cref="TryBite"/>): a bitten lure refuses every
/// other fish until <see cref="ClearBite"/>. A client's copy only mirrors the server's (<see cref="Mirror"/>).
/// Main thread only.
/// </summary>
public sealed class FishingLure(int ownerId, Vector3 position, Vector3 velocity, ushort baitId)
{
    private static readonly Vector3 Half = new(FishingConfig.LureHalfExtent);

    /// <summary>The player whose line it hangs on (0 for the local player in singleplayer).</summary>
    public int OwnerId { get; } = ownerId;

    /// <summary>Its middle, in world space.</summary>
    public Vector3 Position { get; private set; } = position;

    /// <summary>Its speed, blocks per second.</summary>
    public Vector3 Velocity { get; private set; } = velocity;

    /// <summary>The bait on its hook, 0 for a bare hook.</summary>
    public ushort BaitId { get; private set; } = baitId;

    /// <summary>Whether it floats on a fluid (fish heed only a floating lure).</summary>
    public bool InWater { get; private set; }

    /// <summary>Whether the fluid it floats on is water (<see cref="BlockType.IsWater"/>), the only one fish live in: on
    /// oil it bobs and nothing bites. Decided where the lure is simulated (singleplayer, the server).</summary>
    public bool HoldsFish { get; private set; }

    /// <summary>Seconds it has floated since it last landed on water; fish come once it settled.</summary>
    public float FloatSeconds { get; private set; }

    /// <summary>Seconds since it was cast.</summary>
    public float AgeSeconds { get; private set; }

    /// <summary>Whether it touched lava this step: it burns, and the line comes back.</summary>
    public bool Burned { get; private set; }

    /// <summary>The fish that has it, on the authoritative side; null while none bit.</summary>
    public Fish? Biter { get; private set; }

    /// <summary>Whether a fish has it: the authoritative <see cref="Biter"/>, or what a client's mirror was sent.</summary>
    public bool IsBitten { get; private set; }

    /// <summary>
    /// <paramref name="fish"/> takes the lure. Only a floating lure no fish has yet can be taken: true when this fish now
    /// has it, false (changing nothing) when the lure is out of the water or another fish (or this one) already does.
    /// </summary>
    public bool TryBite(Fish fish)
    {
        if (IsBitten || !HoldsFish) return false;
        Biter = fish;
        IsBitten = true;
        return true;
    }

    /// <summary>Frees the lure for the next fish (the minigame ended without a catch, or the fish was lost).</summary>
    public void ClearBite()
    {
        Biter = null;
        IsBitten = false;
    }

    /// <summary>A hooked fish at <paramref name="fish"/> pulls the lure across the water toward itself.</summary>
    public void Tug(Vector3 fish, float deltaTime)
    {
        var across = new Vector3(fish.X - Position.X, 0f, fish.Z - Position.Z);
        if (across.LengthSquared() < 1e-4f) return;
        Velocity += Vector3.Normalize(across) * FishingConfig.LureTugAccel * deltaTime;
    }

    /// <summary>One authoritative step of <paramref name="deltaTime"/> seconds.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f) return;
        AgeSeconds += deltaTime;

        var (x, y, z) = Position.BlockCell();
        var id = chunks.GetBlockGlobal(x, y, z);
        if (BurningFluid.Is(id))
        {
            Burned = true;
            return;
        }

        // The point that rests on the surface: depth above the middle. Its own cell's water names the surface, so a lure
        // under a full cell keeps rising to the column's top; with that point already in the air, the middle's water does
        var depth = IsBitten ? FishingConfig.LureBiteDipBlocks : FishingConfig.LureFloatDepthBlocks;
        var waterline = Position.Y + depth;
        var surfaceCellY = MathUtils.FloorToInt(waterline);
        var surfaceY = chunks.GetFluidSurfaceGlobal(x, surfaceCellY, z);
        if (float.IsNegativeInfinity(surfaceY))
        {
            surfaceCellY = y;
            surfaceY = chunks.GetFluidSurfaceGlobal(x, y, z);
        }
        var floating = !float.IsNegativeInfinity(surfaceY);
        var velocity = Velocity;
        if (floating)
        {
            var rise = Math.Clamp((surfaceY - waterline) * FishingConfig.LureBuoyancyStiffness,
                -FishingConfig.LureRiseSpeed, FishingConfig.LureRiseSpeed);
            velocity.Y = MathUtils.Damp(velocity.Y, rise, FishingConfig.LureFloatDrag, deltaTime);
            var drag = MathF.Exp(-FishingConfig.LureWaterDrag * deltaTime);
            velocity.X *= drag;
            velocity.Z *= drag;
        }
        else
        {
            velocity.Y = MathF.Max(velocity.Y - BodyMotion.Gravity * FishingConfig.LureGravityScale * deltaTime,
                BodyMotion.TerminalVelocity);
        }

        var step = velocity * deltaTime;
        var position = BoxSweep.MoveOnAxis(Position, step.X, 0, Half, chunks, out var hitX);
        position = BoxSweep.MoveOnAxis(position, step.Z, 2, Half, chunks, out var hitZ);
        position = BoxSweep.MoveOnAxis(position, step.Y, 1, Half, chunks, out var hitY);
        if (hitX) velocity.X = 0f;
        if (hitZ) velocity.Z = 0f;
        if (hitY)
        {
            velocity.Y = 0f;
            BodyMotion.ScrubOnGround(ref velocity, deltaTime);
        }

        Position = position;
        Velocity = velocity;
        if (floating && !InWater) FloatSeconds = 0f;
        InWater = floating;
        // It floats on any fluid, but only water holds fish: on oil it bobs and nothing ever bites
        HoldsFish = floating && BlockType.IsWater(chunks.GetBlockGlobal(x, surfaceCellY, z));
        if (floating) FloatSeconds += deltaTime;
    }

    /// <summary>A client's copy takes the server's state.</summary>
    public void Mirror(Vector3 position, Vector3 velocity, bool inWater, bool bitten, ushort baitId)
    {
        Position = position;
        Velocity = velocity;
        InWater = inWater;
        IsBitten = bitten;
        BaitId = baitId;
    }

    /// <summary>A client's airborne copy flies on along its velocity under the lure's gravity between snapshots; a
    /// floating one holds where the server last put it.</summary>
    public void DeadReckon(float deltaTime)
    {
        if (InWater || deltaTime <= 0f) return;
        var velocity = Velocity;
        velocity.Y = MathF.Max(velocity.Y - BodyMotion.Gravity * FishingConfig.LureGravityScale * deltaTime,
            BodyMotion.TerminalVelocity);
        Position += velocity * deltaTime;
        Velocity = velocity;
    }
}
