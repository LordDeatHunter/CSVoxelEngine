using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.Simulation.Dinosaurs;

/// <summary>
/// Where the dinosaurs of the underground jungle turn up: its share of the underground wildlife turns
/// (<see cref="TryTakeTurn"/>) finds an open, dry floor out of everybody's sight, decides which dinosaur comes
/// (<see cref="Choose"/>) and sets down its group, or a T-rex in its place (<see cref="WildlifeManager.TurnsTRex"/>). Which kinds are dinosaurs at all is data (<see cref="EntityType.IsDinosaur"/>). Main thread only.
/// </summary>
internal sealed class DinosaurSpawns(WildlifeManager wildlife, MobCaps caps)
{
    private static readonly (WildlifeKind Kind, float Weight)[] Weights =
    [
        (WildlifeKind.Raptor, DinosaurSpawnConfig.RaptorWeight),
        (WildlifeKind.Pterodactyl, DinosaurSpawnConfig.PterodactylWeight),
        (WildlifeKind.Triceratops, DinosaurSpawnConfig.TriceratopsWeight),
    ];

    /// <summary>
    /// Whether the ground cell (<paramref name="x"/>, <paramref name="groundY"/>, <paramref name="z"/>) is open floor of the
    /// underground jungle with room for a big body: dry, level, off the pits (<see cref="UnderJungleLand.IsOpenGround"/>), and
    /// clear of a jungle shrine's lower building and the ground before its door.
    /// </summary>
    public static bool IsJungleBelowFloor(int x, int groundY, int z) =>
        UnderJungleLand.ColumnAt(x, z).Floor == groundY + 1
        && UnderJungleLand.IsOpenGround(x, z, DinosaurSpawnConfig.GroundRadiusBlocks, DinosaurSpawnConfig.HeadroomBlocks)
        && !JungleShrinePlacement.MeetsGate(x - DinosaurSpawnConfig.ShrineClearBlocks, z - DinosaurSpawnConfig.ShrineClearBlocks,
            x + DinosaurSpawnConfig.ShrineClearBlocks, z + DinosaurSpawnConfig.ShrineClearBlocks);

    /// <summary>The dinosaurs' share of an underground turn for <paramref name="target"/> among
    /// <paramref name="targets"/>; false when it is not theirs or found no place, and the turn goes on to others.</summary>
    public bool TryTakeTurn(ChunkManager chunks, IMobTarget target, IReadOnlyList<IMobTarget> targets)
    {
        var (tx, ty, tz) = target.Eye.BlockCell();
        if (!UnderJungleLand.Contains(tx, ty, tz) || Random.Shared.NextSingle() >= DinosaurSpawnConfig.SpawnChance) return false;
        // The land knows its own floor, so no try is lost to a tree top or to the caves around it, and every one is judged whole
        for (var tries = 0; tries < DinosaurSpawnConfig.SpawnTries; tries++)
        {
            MobSpawner.RingColumn(SpawnOrigin.Of(target), DinosaurSpawnConfig.SpawnMinRadiusBlocks,
                DinosaurSpawnConfig.SpawnMaxRadiusBlocks, out var x, out var z);
            var groundY = UnderJungleLand.ColumnAt(x, z).Floor - 1;
            var at = new Vector3(x + 0.5f, groundY + 1f, z + 0.5f);
            if (!IsJungleBelowFloor(x, groundY, z) || Math.Abs(groundY + 1 - ty) > DinosaurSpawnConfig.SearchHalfHeight
                || !StandsOpen(chunks, x, groundY, z) || Choose(at, Random.Shared.NextSingle()) is not { } kind
                || !IsOpenAndDry(chunks, at) || IsSeen(chunks, at, targets))
                continue;

            // Any of them can be a T-rex instead, where one has room to lie; the count behind it starts over once it is there
            if (wildlife.TurnsTRex(at, Random.Shared.NextSingle()) && PlaceTRex(chunks, x, groundY, z, targets)) return true;
            if (PlaceGroup(chunks, kind, x, groundY, z)) return true;
        }
        return false;
    }

    // Whether the floor cell is there in the live world, open above and lit by nobody's lamp
    private static bool StandsOpen(ChunkManager chunks, int x, int groundY, int z) =>
        MobSpawner.TryScanFloor(chunks, x, groundY + 2, z, 3, out var floorY) && floorY == groundY
        && !MobSpawner.IsLitByManMadeLight(chunks, x, groundY + 1, z);

    // The T-rex on the first open floor near the cell that holds it, out of everybody's sight, or false for none: the turn
    // then stays an ordinary dinosaur's, and the count stands
    private bool PlaceTRex(ChunkManager chunks, int x, int groundY, int z, IReadOnlyList<IMobTarget> targets)
    {
        for (var tries = 0; tries < TRexConfig.SpawnTries; tries++)
        {
            var shift = tries == 0 ? 0 : TRexConfig.SpawnShiftBlocks;
            var nx = x + Random.Shared.Next(-shift, shift + 1);
            var nz = z + Random.Shared.Next(-shift, shift + 1);
            if (!MobSpawner.TryScanFloor(chunks, nx, groundY + 3, nz, 6, out var floorY) || !IsJungleBelowFloor(nx, floorY, nz))
                continue;
            var feet = new Vector3(nx + 0.5f, floorY + 1f, nz + 0.5f);
            if (!IsOpenAndDry(chunks, feet, TRexConfig.SpawnHalfWidthBlocks, TRexConfig.SpawnHeightBlocks)
                || IsSeen(chunks, feet, targets) || wildlife.Place(chunks, WildlifeKind.TRex, nx, floorY, nz) == null)
                continue;
            wildlife.TRexes.Reset();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Which dinosaur comes at <paramref name="at"/> for <paramref name="roll"/> (uniform in [0, 1)): by weight among the kinds
    /// with room for one more group there (<see cref="HasRoomFor"/>); null when none has.
    /// </summary>
    public WildlifeKind? Choose(Vector3 at, float roll)
    {
        var total = 0f;
        foreach (var (kind, weight) in Weights)
            if (HasRoomFor(kind, at)) total += weight;
        var left = roll * total;
        foreach (var (kind, weight) in Weights)
        {
            if (!HasRoomFor(kind, at)) continue;
            left -= weight;
            if (left < 0f) return kind;
        }
        return null;
    }

    // None of the kind lives near the spot, the dinosaurs there are few, and a hostile kind has room under its caps
    private bool HasRoomFor(WildlifeKind kind, Vector3 at)
    {
        if (!wildlife.Runs(kind) || (WildlifeSpecies.FillsHostileCap(kind) && !caps.AllowsNaturalSpawnAt(at))) return false;
        var near = 0;
        foreach (var mob in wildlife.Mobs)
        {
            if (!mob.Type.IsDinosaur || mob.IsDying || mob.IsTamed
                || Vector3.DistanceSquared(mob.Position, at) > DinosaurSpawnConfig.CrowdRadiusBlocks * DinosaurSpawnConfig.CrowdRadiusBlocks)
                continue;
            if (mob.Kind == kind) return false;
            near++;
        }
        return near + WildlifeSpecies.GroupOf(kind).Min <= DinosaurSpawnConfig.MaxNearby;
    }

    // The group round the cell; false when not one of it found room
    private bool PlaceGroup(ChunkManager chunks, WildlifeKind kind, int x, int groundY, int z)
    {
        var (min, max) = WildlifeSpecies.GroupOf(kind);
        var count = Random.Shared.Next(min, max + 1);
        var placed = false;
        var heart = new Vector3(x + 0.5f, groundY + 1f, z + 0.5f);
        // One that finds no floor of its own beside the first is tried again elsewhere, so a pack is seldom short
        for (var tries = count * 4; count > 0 && tries > 0; tries--)
        {
            var nx = x + Random.Shared.Next(-DinosaurSpawnConfig.GroupSpreadBlocks, DinosaurSpawnConfig.GroupSpreadBlocks + 1);
            var nz = z + Random.Shared.Next(-DinosaurSpawnConfig.GroupSpreadBlocks, DinosaurSpawnConfig.GroupSpreadBlocks + 1);
            if (!MobSpawner.TryScanFloor(chunks, nx, groundY + 3, nz, 6, out var floorY) || !IsJungleBelowFloor(nx, floorY, nz)
                || !IsOpenAndDry(chunks, new Vector3(nx + 0.5f, floorY + 1f, nz + 0.5f)))
                continue;
            if (wildlife.Place(chunks, kind, nx, floorY, nz) is not { } mob) continue;
            // They keep together about the place they came to, until they move on (DinosaurRoam)
            if (!WildlifeSpecies.Flies(kind)) mob.WanderAnchor = heart;
            placed = true;
            count--;
        }
        return placed;
    }

    /// <summary>Whether a big body has room to stand at <paramref name="feet"/>: air for <paramref name="half"/> blocks to every
    /// side and <paramref name="height"/> up, level ground under it, and no water near.</summary>
    public static bool IsOpenAndDry(ChunkManager chunks, Vector3 feet, float half = DinosaurSpawnConfig.OpenHalfWidthBlocks,
        float height = DinosaurSpawnConfig.OpenHeightBlocks)
    {
        // A block of unevenness is no wall
        var body = new Vector3(half, (height - 1.1f) * 0.5f, half);
        if (BoxSweep.IsColliding(feet + new Vector3(0f, 1.1f + body.Y, 0f), body, chunks)) return false;
        var (x, y, z) = feet.BlockCell();
        for (var dx = -DinosaurSpawnConfig.DryRadiusBlocks; dx <= DinosaurSpawnConfig.DryRadiusBlocks; dx++)
            for (var dz = -DinosaurSpawnConfig.DryRadiusBlocks; dz <= DinosaurSpawnConfig.DryRadiusBlocks; dz++)
                for (var dy = -2; dy <= 0; dy++)
                    if (BlockType.IsFluid(chunks.GetBlockGlobal(x + dx, y + dy, z + dz))) return false;
        return true;
    }

    // Anybody looking its way with nothing between would see it appear
    private static bool IsSeen(ChunkManager chunks, Vector3 feet, IReadOnlyList<IMobTarget> targets)
    {
        var middle = feet + new Vector3(0f, 1f, 0f);
        for (var i = 0; i < targets.Count; i++)
        {
            var eye = targets[i].Eye;
            if (Vector3.Dot(targets[i].Facing, middle - eye) >= 0f && !BlockRaycaster.SegmentHitsBlock(eye, middle, chunks))
                return true;
        }
        return false;
    }
}
