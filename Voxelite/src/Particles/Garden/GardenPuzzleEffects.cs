using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Particles.Garden;

/// <summary>
/// The show of the Lost Gardens' puzzles near the camera: a flower that opens throws stars of its own color and one that
/// closes a breath of pollen, a stone button that goes in dust, a leaf tile that lights up glints and one that falls leaves dust, a room that is solved
/// twinkles, dust drifts from the cracks before a hidden hole with a scratching behind it now and then, and a covered mural
/// glimmers through its leaves. All of it is read off the cells and the puzzles as this side holds them, so singleplayer and
/// every client show the same and nothing of it is sent. Never on a server. Main thread only.
/// </summary>
internal sealed class GardenPuzzleEffects(World world, ChunkManager chunks, FireParticleSystem particles, BlockDebrisSystem debris)
{
    private const float DustPerSecond = 1.6f;
    private const float GlimmersPerSecond = 0.35f;
    private const float ScratchLeastSeconds = 7f;
    private const float ScratchMostSeconds = 16f;
    private const float ScratchVolume = 0.6f;

    private static readonly (byte R, byte G, byte B) Amber = (255, 190, 96);

    // What a cell counts as whose block is gone
    private const byte Gone = byte.MaxValue;

    // The stage each flower, button and tile was last seen in, and the rooms last seen unsolved, forgotten once the camera leaves
    private readonly Dictionary<(int X, int Y, int Z), byte> _stages = [];
    private readonly HashSet<LivePuzzle> _unsolved = [];
    private readonly PetrifiedEffects _petrified = new(world, chunks, particles, debris);
    private readonly WaterfallEffects _waterfalls = new(world, chunks, particles);
    private float _untilScratch = ScratchLeastSeconds;

    internal void Update(float deltaTime)
    {
        // Wherever there is restoring water, a conquered garden's included
        _petrified.Update(deltaTime);
        var (x, y, z) = world.Camera.Position.BlockCell();
        GardenRecord? here = null;
        foreach (var record in world.Landmarks.Gardens.Records)
            if (!record.Conquered && record.Site.Holds(x, y, z)) here = record;
        if (here == null)
        {
            _stages.Clear();
            _unsolved.Clear();
            return;
        }

        foreach (var room in here.Site.Furniture.Puzzles)
        {
            WatchPieces(here.Site, room);
            WatchSolved(here, room);
            _waterfalls.Update(here.Site, room, deltaTime);
        }
        foreach (var hint in here.Site.Furniture.Hints)
            if (hint.Covered) Glimmer(here.Site, hint.Panel, deltaTime);
        _untilScratch -= deltaTime;
        var scratch = _untilScratch <= 0f;
        if (scratch) _untilScratch = ScratchLeastSeconds + Random.Shared.NextSingle() * (ScratchMostSeconds - ScratchLeastSeconds);
        foreach (var nook in here.Site.Layout.Nooks) Draft(here.Site, nook, deltaTime, scratch);
    }

    private void WatchPieces(GardenSite site, GardenPuzzleRoom room)
    {
        for (var i = 0; i < room.Pieces.Count; i++)
        {
            if (GardenPuzzleBlocks.FlowerOf(room.PieceBlocks[i]) is not { } flower)
            {
                if (room.PieceBlocks[i] == GardenPuzzleBlocks.Button) WatchButton(site, room.Pieces[i][0]);
                if (LitStageOf(room.PieceBlocks[i]) is { } lit) WatchLit(site, room.Pieces[i][^1], room.PieceBlocks[i], lit);
                continue;
            }
            var (u, y, v) = room.Pieces[i][^1];
            var (x, z) = site.ToWorld(u, v);
            if (!chunks.TryGetCell(x, y, z, out var id, out var stage) || id != flower.Upper) continue;
            if (_stages.TryGetValue((x, y, z), out var before) && before != stage)
            {
                var heart = new Vector3(x + 0.5f, y + 0.4f, z + 0.5f);
                if (stage == PuzzleFlower.Open) particles.Glints(heart, flower.Tint, 9, 0.9f, 0.05f);
                else particles.Puff(heart, 5, 0.5f, FireParticleKind.Pollen);
            }
            _stages[(x, y, z)] = stage;
        }
    }

    // The same for every button, so it gives nothing away
    private void WatchButton(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        if (!chunks.TryGetCell(x, cell.Y, z, out var id, out var stage) || id != GardenPuzzleBlocks.Button) return;
        if (_stages.TryGetValue((x, cell.Y, z), out var before) && before != stage && stage == LiveWatchedButton.Pressed)
            particles.Puff(new Vector3(x + 0.5f, cell.Y + 0.15f, z + 0.5f), 6, 0.5f, FireParticleKind.Dust);
        _stages[(x, cell.Y, z)] = stage;
    }

    // The stage in which a piece of a floor puzzle or the climb glows; null for a block that never does
    private static byte? LitStageOf(ushort block) =>
        block == GardenPuzzleBlocks.PathTile ? LiveSafePath.Lit
        : block == GardenPuzzleBlocks.CrownFlower ? (byte)1
        : null;

    private void WatchLit(GardenSite site, GardenCell cell, ushort block, byte lit)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        if (!chunks.TryGetCell(x, cell.Y, z, out var id, out var stage)) return;
        if (id != block) stage = Gone;
        if (_stages.TryGetValue((x, cell.Y, z), out var before) && before != stage)
        {
            var middle = new Vector3(x + 0.5f, cell.Y + 0.5f, z + 0.5f);
            if (stage == lit) particles.Glints(middle + new Vector3(0f, 0.6f, 0f), Amber, 7, 0.8f, 0.05f);
            else if (stage == Gone) particles.Puff(middle, 9, 0.8f, FireParticleKind.Dust);
        }
        _stages[(x, cell.Y, z)] = stage;
    }

    private void WatchSolved(GardenRecord record, GardenPuzzleRoom room)
    {
        var live = world.Landmarks.Puzzles.Of(record, room);
        if (!live.IsSolved)
        {
            _unsolved.Add(live);
            return;
        }
        if (!_unsolved.Remove(live)) return;
        var box = room.Room.Box;
        var (x, z) = record.Site.ToWorld(box.CenterU, box.CenterV);
        particles.Glints(new Vector3(x + 0.5f, room.Room.FloorY + 2.5f, z + 0.5f), Amber, 28, 5f, 0.04f);
    }

    // Dust from the cracks into the room, for as long as any of the patch stands, and a scratching behind it
    private void Draft(GardenSite site, GardenNook nook, float deltaTime, bool scratch)
    {
        if (!TryFindFace(site, nook, out var face)) return;
        var (u, v) = nook.Wall.ColumnAt(face - 1, nook.PatchAt + Random.Shared.Next(nook.PatchWidth));
        var (x, z) = site.ToWorld(u, v);
        var before = new Vector3(x + 0.5f, nook.FloorY + 1f + Random.Shared.NextSingle() * GardenNook.PatchRows, z + 0.5f);
        if (!IsNear(before)) return;
        var (dx, dz) = site.DirectionToWorld(nook.Wall.Outward.DU, nook.Wall.Outward.DV);
        var crack = before + new Vector3(dx, 0f, dz) * 0.42f;
        if (Random.Shared.NextSingle() < DustPerSecond * deltaTime) particles.Puff(crack, 1, 0.3f, FireParticleKind.Dust);
        if (scratch) world.Sounds.PlayAt("garden_scratching", crack, volume: ScratchVolume);
    }

    // How far into the wall the patch's first standing layer lies: a block, where the nook is made easier to see
    private bool TryFindFace(GardenSite site, GardenNook nook, out int depth)
    {
        for (depth = 0; depth < GardenConfig.ShellBlocks; depth++)
        {
            var (u, v) = nook.Wall.ColumnAt(depth, nook.PatchAt);
            var (x, z) = site.ToWorld(u, v);
            if (chunks.TryGetCell(x, nook.FloorY + 1, z, out var id, out _) && BlockType.IsSolid(id)) return true;
        }
        return false;
    }

    // A warm star winking between the leaves of a curtain, gone once they are cut
    private void Glimmer(GardenSite site, GardenPanel panel, float deltaTime)
    {
        if (Random.Shared.NextSingle() >= GlimmersPerSecond * deltaTime || panel.Wall is not { } wall) return;
        var (du, dv) = wall.Inward;
        var (x, z) = site.ToWorld(panel.Cell.U + du, panel.Cell.V + dv);
        var at = new Vector3(x + 0.5f, panel.Cell.Y + 0.5f, z + 0.5f);
        if (!IsNear(at) || !chunks.TryGetCell(x, panel.Cell.Y, z, out var id, out _) || id != GardenPuzzleBlocks.Curtain) return;
        particles.Glints(at, Amber, 1, 0.8f, 0f);
    }

    private bool IsNear(Vector3 at) =>
        Vector3.DistanceSquared(at, world.Camera.Position) < GardenConfig.PuzzleEffectBlocks * GardenConfig.PuzzleEffectBlocks;
}
