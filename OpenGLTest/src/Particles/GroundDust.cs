using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;

namespace VoxelEngine.Particles;

/// <summary>
/// The cosmetic ground dust: a landing from a real fall kicks up a puff of chips of the block
/// landed on, decided by <see cref="LandingDust"/> and drawn as <see cref="BlockDebris"/> through
/// <see cref="BlockDebrisSystem.Puff"/>, and a landing slime splats chips of its own green instead
/// (<see cref="BlockDebrisSystem.Splat"/>); sprinting over loose ground puffs at every footfall
/// (<see cref="FootstepDust"/>), and a settling sand cube throws a skirt of its own chips
/// (<see cref="LandBlock"/>). Owned by <see cref="World"/>, which feeds it the local
/// player each frame (singleplayer and a client, whose own physics runs locally) and the mobs'
/// landings in singleplayer; a headless server never calls it. Main thread only.
/// </summary>
public sealed class GroundDust
{
    // The player's own landings, tracked apart from the health pool's FallTracker so the dust runs
    // the same way on a client, which bills no fall damage itself
    private readonly FallTracker _landing = new();

    // The gait clock as the last frame left it, so a frame's footfalls are the strikes crossed since
    private float _lastWalkPhase;
    private bool _hasWalkPhase;

    // Last frame's feet, which give the direction the body runs in
    private Vector3 _lastFeet;
    private Vector2 _runDirection;

    /// <summary>
    /// One frame of the local player: a landing that ended a fall kicks up its puff (none landing in
    /// water), and while sprinting over loose ground every footfall of the gait
    /// (<paramref name="walkPhase"/>, <see cref="PlayerModel.WalkPhase"/>) kicks up a small one.
    /// <paramref name="horizontalSpeed"/> is the body's real sideways speed this frame.
    /// </summary>
    public void UpdatePlayer(Camera camera, float walkPhase, float horizontalSpeed, ChunkManager chunks,
        BlockDebrisSystem debris, Random? random = null)
    {
        var feet = camera.Position - new Vector3(0f, Camera.EyeHeight, 0f);
        _landing.Observe(feet.Y, camera.IsGrounded, camera.IsFlying, camera.IsInWater, camera.IsCreative,
            FallTracker.DefaultMaxStepBlocks);
        if (_landing.LandedDrop > 0f && !camera.IsInWater)
            Land(feet, _landing.LandedDrop, PlayerPhysics.PlayerRadius, chunks, debris, random);

        // The heading only moves while the body does, so a stop keeps the last one
        var moved = new Vector2(feet.X - _lastFeet.X, feet.Z - _lastFeet.Z);
        if (moved.LengthSquared() > 1e-8f) _runDirection = Vector2.Normalize(moved);
        _lastFeet = feet;

        // A dodge's slide scuffs the ground like a sprint's footfalls
        Step(walkPhase, camera.IsSprinting || camera.Dodge.IsActive, camera.IsGrounded, camera.IsFlying, camera.IsSneaking, camera.IsInWater,
            horizontalSpeed, _runDirection, feet, chunks, debris, random);
    }

    /// <summary>
    /// Advances the gait to <paramref name="walkPhase"/> and kicks up one footstep puff of the block
    /// underfoot per foot strike crossed since the last call (<see cref="FootstepDust.FootfallsBetween"/>,
    /// at most two, so a hitch never bursts), when <see cref="FootstepDust.Kicks"/> allows it; the
    /// grit is kicked up and back against <paramref name="runDirection"/> (a unit XZ vector, or zero).
    /// The first call only seeds the clock. Returns how many chips it spawned.
    /// </summary>
    public int Step(float walkPhase, bool sprinting, bool grounded, bool flying, bool sneaking, bool inWater,
        float horizontalSpeed, Vector2 runDirection, Vector3 feet, ChunkManager chunks, BlockDebrisSystem debris,
        Random? random = null)
    {
        var footfalls = _hasWalkPhase ? FootstepDust.FootfallsBetween(_lastWalkPhase, walkPhase) : 0;
        _lastWalkPhase = walkPhase;
        _hasWalkPhase = true;
        if (footfalls <= 0) return 0;
        if (!FootstepDust.BodyKicks(sprinting, grounded, flying, sneaking, inWater, horizontalSpeed))
            return 0;
        if (!TryFindSurface(chunks, feet, PlayerPhysics.PlayerRadius, out var cell, out var blockId)
            || !FootstepDust.Kicks(sprinting, grounded, flying, sneaking, inWater, horizontalSpeed, blockId))
            return 0;

        var kick = new Vector3(-runDirection.X * JuiceConfig.FootstepDustKickBack,
            JuiceConfig.FootstepDustLift, -runDirection.Y * JuiceConfig.FootstepDustKickBack);
        var puffs = Math.Min(footfalls, 2);
        for (var i = 0; i < puffs; i++)
            debris.Puff(feet + new Vector3(0f, JuiceConfig.FootstepDustSize, 0f), cell, blockId,
                JuiceConfig.FootstepDustCount, JuiceConfig.FootstepDustSpeed,
                JuiceConfig.FootstepDustSize, random, chunks.ColumnSource, kick);
        return puffs * JuiceConfig.FootstepDustCount;
    }

    /// <summary>
    /// Takes every landing the <paramref name="mobs"/> noted this frame and raises its dust: a slime
    /// splats its own goo on every real landing (<see cref="Splat"/>), any other mob kicks up the
    /// ground's dust after a real fall (<see cref="Land"/>).
    /// </summary>
    public void TakeMobLandings(IReadOnlyList<Mob> mobs, ChunkManager chunks, BlockDebrisSystem debris,
        Random? random = null)
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (!mob.TryTakeLanding(out var impactSpeed, out var fallBlocks)) continue;
            var feet = mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f);
            if (mob is Slime slime)
            {
                // A bigger slime splats bigger by its body scale. Splat widens the spread by that
                // scale itself, so it gets the size-1 width rather than the already scaled body.
                var scale = SlimeSize.Scale(slime.Size);
                Splat(feet, impactSpeed, SplatColorOf(mob.Type), mob.BodyHalfExtent / scale, debris, scale, random);
            }
            else
                Land(feet, fallBlocks, mob.BodyHalfExtent, chunks, debris, random);
        }
    }

    // Each splatting kind's skin color, read once from its model
    private readonly Dictionary<EntityType, Vector3> _splatColors = new();

    private Vector3 SplatColorOf(EntityType type)
    {
        if (!_splatColors.TryGetValue(type, out var color))
        {
            color = LandingDust.SkinColor(type.Model, JuiceConfig.SlimeSplatFallbackColor);
            _splatColors[type] = color;
        }
        return color;
    }

    /// <summary>
    /// A slime whose feet are at <paramref name="feet"/> landed at <paramref name="impactSpeed"/>
    /// blocks per second: throws the goo <see cref="LandingDust.SplatCount"/> sizes, in
    /// <paramref name="colorSrgb"/>, from under a body <paramref name="halfWidth"/> across.
    /// <paramref name="scale"/> is the slime's body scale (<see cref="SlimeSize.Scale"/>), growing the
    /// count, the fling, the spread and the chips. Returns how many chips it spawned.
    /// </summary>
    public static int Splat(Vector3 feet, float impactSpeed, Vector3 colorSrgb, float halfWidth,
        BlockDebrisSystem debris, float scale = 1f, Random? random = null)
    {
        var count = LandingDust.SplatCount(impactSpeed, scale);
        if (count <= 0) return 0;
        var size = JuiceConfig.SlimeSplatSize * scale;
        debris.Splat(feet + new Vector3(0f, size, 0f), colorSrgb, halfWidth * scale, count,
            LandingDust.SplatSpeed(impactSpeed, scale), size, random);
        return count;
    }

    /// <summary>
    /// A mob whose death animation just ended bursts into chips of its own skin color
    /// (<see cref="LandingDust.SkinColor"/> of its model: a goblin's mean skin color, a slime's
    /// green), spread by its body width, and a mob that bleeds (<see cref="EntityType.BloodColor"/>) spills its
    /// blood out where the corpse was, which lies there as stains well after it is gone
    /// (<see cref="JuiceConfig.GoreLingerSeconds"/>), however it died. A small body bursts and spills its share only
    /// (<see cref="GoreAmount"/>). Returns how many chips and droplets it spawned.
    /// </summary>
    public static int DeathPoof(Mob mob, BlockDebrisSystem debris, Random? random = null)
    {
        var color = LandingDust.SkinColor(mob.Type.Model, JuiceConfig.MobDeathPoofFallbackColor);
        var height = mob.BodyHalfHeight * 2f;
        var count = GoreAmount.Count(JuiceConfig.MobDeathPoofCount, height);
        debris.Splat(mob.Position, color, mob.BodyHalfExtent, count,
            JuiceConfig.MobDeathPoofSpeed, GoreAmount.Size(JuiceConfig.MobDeathPoofSize, height), random, DebrisLook.Fragment);
        if (mob.Type.BloodColor is not { } blood) return count;
        var spill = GoreAmount.Count(JuiceConfig.GoreSpillCount, height);
        debris.Gore(mob.Position, Vector3.Zero, blood, spill, JuiceConfig.GoreSpillSpeed,
            GoreAmount.Size(JuiceConfig.GoreSize, height) * mob.Type.BloodSizeScale * JuiceConfig.GoreSpillSizeScale,
            random, JuiceConfig.GoreLingerSeconds);
        return count + spill;
    }

    /// <summary>
    /// A body whose feet are at <paramref name="feet"/> landed after falling
    /// <paramref name="fallBlocks"/>: kicks up the puff <see cref="LandingDust"/> sizes, of the block
    /// under the feet. Returns how many chips it spawned (0 for a short fall or no ground found).
    /// </summary>
    public static int Land(Vector3 feet, float fallBlocks, float halfWidth, ChunkManager chunks,
        BlockDebrisSystem debris, Random? random = null)
    {
        var count = LandingDust.Count(fallBlocks);
        if (count <= 0) return 0;
        if (!TryFindSurface(chunks, feet, halfWidth, out var cell, out var blockId)) return 0;
        debris.Puff(feet + new Vector3(0f, JuiceConfig.LandingDustSize, 0f), cell, blockId, count,
            LandingDust.Speed(fallBlocks), JuiceConfig.LandingDustSize, random, chunks.ColumnSource);
        return count;
    }

    /// <summary>
    /// A heavy blow on the ground at <paramref name="at"/> (a T-rex's stomp, a bear's slam): throws <paramref name="count"/>
    /// chips of the very ground there at <paramref name="speed"/>. Nothing where there is no ground.
    /// </summary>
    public static void Burst(Vector3 at, int count, float speed, ChunkManager chunks, BlockDebrisSystem debris)
    {
        if (TryFindSurface(chunks, at with { Y = MathF.Floor(at.Y) }, 0.4f, out var cell, out var id))
            debris.Puff(at with { Y = cell.Y + 1.05f }, cell, id, count, speed, 0.12f);
    }

    /// <summary>
    /// A falling block (sand, gravel) settled into <paramref name="cell"/> after a fall of
    /// <paramref name="fallBlocks"/>: throws the skirt of its own chips <see cref="LandingDust.FallingBlockCount"/>
    /// sizes (<see cref="BlockDebrisSystem.Skirt"/>), none when it settled <paramref name="submerged"/>.
    /// Returns how many chips it spawned.
    /// </summary>
    public static int LandBlock(Vector3 cell, ushort blockId, float fallBlocks, bool submerged, BlockDebrisSystem debris,
        IColumnSource? columns = null, Random? random = null)
    {
        if (submerged) return 0;
        var count = LandingDust.FallingBlockCount(fallBlocks);
        if (count <= 0) return 0;
        debris.Skirt(cell, blockId, count, LandingDust.FallingBlockSpeed(fallBlocks),
            JuiceConfig.FallingBlockDustSize, random, columns);
        return count;
    }

    /// <summary>
    /// A felled tree's trunk just hit the ground lying in <paramref name="woodCells"/> (its landed wood,
    /// <see cref="TopplingTree.GatherLanded"/>): kicks up a puff of the ground's own chips under at most
    /// <see cref="JuiceConfig.TreeThudDustPoints"/> of them, spread evenly along the trunk. A
    /// stretch with no ground under it (a trunk lying over a drop) raises nothing. Returns how many
    /// chips it spawned.
    /// </summary>
    public static int TreeThud(IReadOnlyList<Vector3> woodCells, ChunkManager chunks, BlockDebrisSystem debris,
        Random? random = null)
    {
        if (woodCells.Count == 0) return 0;
        var points = Math.Min(woodCells.Count, JuiceConfig.TreeThudDustPoints);
        var step = (float)woodCells.Count / points;
        var size = JuiceConfig.LandingDustSize;
        var spawned = 0;
        for (var i = 0; i < points; i++)
        {
            var feet = woodCells[(int)(i * step)] + new Vector3(0.5f, 0f, 0.5f);
            if (!TryFindSurface(chunks, feet, 0.45f, out var ground, out var groundId)) continue;
            debris.Puff(feet + new Vector3(0f, size, 0f), ground, groundId, JuiceConfig.TreeThudDustCount,
                JuiceConfig.TreeThudDustSpeed, size, random, chunks.ColumnSource);
            spawned += JuiceConfig.TreeThudDustCount;
        }
        return spawned;
    }

    /// <summary>
    /// The block a body standing with its feet at <paramref name="feet"/> stands on, and its cell:
    /// the feet's own cell under their center first (a cover the feet sink into, such as a layered
    /// snow drift, or a slab the body stands on), then the cell below, under the center and then under
    /// the four corners of a body <paramref name="halfWidth"/> across, so a body on a ledge's edge
    /// still finds the ledge. Only a solid block or a stack block (snow, pebbles) counts; a plant or
    /// a fluid is looked through. False when nothing is underfoot.
    /// </summary>
    public static bool TryFindSurface(ChunkManager chunks, Vector3 feet, float halfWidth, out Vector3 cell,
        out ushort blockId)
    {
        var x0 = MathUtils.FloorToInt(feet.X);
        var z0 = MathUtils.FloorToInt(feet.Z);
        var feetRow = MathUtils.FloorToInt(feet.Y + 0.01f);
        if (Probe(chunks, x0, feetRow, z0, out cell, out blockId)) return true;

        var belowRow = MathUtils.FloorToInt(feet.Y - 0.05f);
        if (belowRow == feetRow) return false;
        if (Probe(chunks, x0, belowRow, z0, out cell, out blockId)) return true;
        // A hair inside the body, so a body pressed against a wall never reads the wall's cell
        var h = halfWidth * 0.9f;
        for (var corner = 0; corner < 4; corner++)
        {
            var x = MathUtils.FloorToInt(feet.X + ((corner & 1) == 0 ? -h : h));
            var z = MathUtils.FloorToInt(feet.Z + ((corner & 2) == 0 ? -h : h));
            if (Probe(chunks, x, belowRow, z, out cell, out blockId)) return true;
        }

        return false;
    }

    private static bool Probe(ChunkManager chunks, int x, int y, int z, out Vector3 cell, out ushort blockId)
    {
        blockId = chunks.GetBlockGlobal(x, y, z);
        cell = new Vector3(x, y, z);
        if (StandsOn(blockId)) return true;
        blockId = BlockType.Air;
        return false;
    }

    // What dust can come off: a solid block, or a stack block a body stands in or on (a snow
    // drift's partial layers are walked through, yet that is the ground the feet scuff).
    private static bool StandsOn(ushort id) =>
        id != BlockType.Air && !BlockType.IsFluid(id)
        && (BlockType.IsSolid(id) || BlockType.ById[id] is { StackMax: > 0 });
}
