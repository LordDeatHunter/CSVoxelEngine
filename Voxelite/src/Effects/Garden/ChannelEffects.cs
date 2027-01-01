using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Effects.Garden;

/// <summary>
/// The show of the root channels round the camera (<see cref="ChannelView"/>, one for each room of them): dust off a tile
/// that turns, drops where the water runs on, a spurt wherever it meets stone, the spring welling up, and the leaves, stars
/// and light of the root it brings back. All of it is read off the living puzzle, so singleplayer and every client show the
/// same and nothing of it is sent. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class ChannelEffects(World world, ChunkManager chunks, FireParticleSystem fire, BlockDebrisSystem debris,
    LeafParticleSystem leaves)
{
    private const float SpurtsPerSecond = 7f;
    private const float FrontDropsPerSecond = 16f;
    private const float WellingPerSecond = 2.2f;
    private const float GreenGlintsPerSecond = 0.3f;
    private const float DropSize = 0.045f;
    // The water's surface over the corner of its cell
    private const float WaterRow = ChannelWater.Surface / 16f;

    private static readonly (byte R, byte G, byte B) GreenGlint = (190, 226, 120);

    private readonly Dictionary<LiveRootChannels, ChannelView> _views = [];
    private readonly HashSet<LiveRootChannels> _near = [];
    private readonly List<LiveRootChannels> _left = [];

    /// <summary>The rooms near the camera.</summary>
    internal IReadOnlyCollection<ChannelView> Views => _views.Values;

    /// <summary>The corner of the tile under the crosshair that a click would turn, or null.</summary>
    internal Vector3? Aimed { get; private set; }

    internal void Update(float deltaTime)
    {
        _near.Clear();
        Aimed = null;
        var (x, y, z) = world.Camera.Position.BlockCell();
        foreach (var record in world.Landmarks.Gardens.Records)
        {
            if (!record.Site.Holds(x, y, z)) continue;
            foreach (var room in record.Site.Furniture.Puzzles)
                if (room.Kind is RootChannels && IsNear(record.Site, room)) Show(record, room, deltaTime);
        }

        foreach (var live in _views.Keys)
            if (!_near.Contains(live)) _left.Add(live);
        foreach (var live in _left)
        {
            _views[live].Release();
            _views.Remove(live);
        }
        _left.Clear();
    }

    private void Show(GardenRecord record, GardenPuzzleRoom room, float deltaTime)
    {
        var live = (LiveRootChannels)world.Landmarks.Puzzles.Of(record, room);
        _near.Add(live);
        if (!_views.TryGetValue(live, out var view)) _views[live] = view = new ChannelView(chunks, record.Site, live);
        var bloomed = view.Bloom;
        view.Update(deltaTime);
        ShowTiles(view);
        ShowWater(view, deltaTime);
        ShowRoot(view, bloomed, deltaTime);
        if (!record.Conquered && !live.IsSolved && AimedTileOf(view) is { } tile) Aimed = view.Tiles[tile];
    }

    private void ShowTiles(ChannelView view)
    {
        foreach (var tile in view.Turned)
        {
            var above = view.Tiles[tile] + Vector3.UnitY;
            debris.Skirt(above, view.Live.Room.PieceBlocks[tile], 7, 1.3f, 0.06f);
            if (view.Live.Flow.IsWet(tile)) Splash(above + new Vector3(0.5f, 0f, 0.5f), 0.3f, 6, 1.7f);
        }
        foreach (var tile in view.Landed)
        {
            var above = view.Tiles[tile] + Vector3.UnitY;
            debris.Skirt(above, view.Live.Room.PieceBlocks[tile], 4, 0.9f, 0.05f);
            fire.Puff(above + new Vector3(0.5f, 0f, 0.5f), 3, 0.9f, FireParticleKind.Dust);
        }
    }

    private void ShowWater(ChannelView view, float deltaTime)
    {
        var (grid, flow) = (view.Live.Grid, view.Live.Flow);
        var middle = new Vector3(0.5f, WaterRow, 0.5f);
        if (Comes(WellingPerSecond, deltaTime)) Splash(view.Spring + middle, 0.12f, 2, 0.8f);
        if (flow.Front is { } front && Comes(FrontDropsPerSecond, deltaTime))
            Splash(view.Tiles[front] + middle + ChannelWater.FrontOf(grid, flow[front]), 0.08f, 1, 1f);
        for (var tile = 0; tile < grid.Count; tile++)
        for (var side = 0; side < ChannelGrid.Sides; side++)
        {
            if (!flow.Leaks(tile, side) || !Comes(SpurtsPerSecond, deltaTime) || !view.Stands(tile)) continue;
            // Up the stone it runs against, and back over the tile
            var way = ChannelWater.WayOf(grid.WorldSideOf(side));
            var outward = new Vector3(way.X, 0f, way.Y);
            debris.Gore(view.Tiles[tile] + middle + outward * 0.4f, Vector3.Normalize(new Vector3(-way.X * 0.35f, 1f, -way.Y * 0.35f)),
                JuiceConfig.WaterSplashColor, 1, 1.5f, DropSize);
        }
    }

    // The dry root rustles, bursts into leaf and is lit a while; ever after a star winks in its crown now and then
    private void ShowRoot(ChannelView view, float? before, float deltaTime)
    {
        var crown = view.Root + new Vector3(0.5f, 0.6f, 0.5f);
        if (view.Bloom is not { } now)
        {
            if (view.Live.IsSolved && Comes(GreenGlintsPerSecond, deltaTime)) fire.Glints(crown, GreenGlint, 1, 0.8f, 0f);
            return;
        }
        if (before == null) world.Sounds.PlayAt(SfxLibrary.GardenRustleGroup, crown);
        if (before is not { } earlier || earlier >= GardenPlayConfig.RootGreenSeconds || now < GardenPlayConfig.RootGreenSeconds) return;
        world.Sounds.PlayAt(SfxLibrary.GardenBloomGroup, crown);
        leaves.Shed(view.Root, new LeafLook(BlockType.ById[GardenPalette.Leaves]!.FaceTiles[4], Vector3.One, false), 12);
        fire.Glints(crown, GreenGlint, 14, 1.3f, 0.05f);
        fire.Puff(crown, 8, 0.9f, FireParticleKind.Pollen);
        Splash(view.Basin + new Vector3(0.5f, WaterRow, 0.5f), 0.45f, 10, 1.4f);
        world.Shows?.GardenEffects.Glow(crown + Vector3.UnitY * 0.4f);
    }

    private int? AimedTileOf(ChannelView view)
    {
        if (!world.LeftClick.HasSelectedBlock) return null;
        var cell = world.LeftClick.SelectedBlockPosition.BlockCell();
        for (var i = 0; i < view.Tiles.Length; i++)
            if (view.Tiles[i].BlockCell() == cell) return view.IsMoving(i) || !view.Stands(i) ? null : i;
        return null;
    }

    private void Splash(Vector3 at, float radius, int count, float speed) =>
        debris.Splash(at, JuiceConfig.WaterSplashColor, radius, count, speed, DropSize);

    private static bool Comes(float perSecond, float deltaTime) => Random.Shared.NextSingle() < perSecond * deltaTime;

    private bool IsNear(GardenSite site, GardenPuzzleRoom room)
    {
        const float reach = GardenPlayConfig.ChannelSightBlocks;
        var (x, z) = site.ToWorld(room.Room.Box.CenterU, room.Room.Box.CenterV);
        return Vector3.DistanceSquared(new Vector3(x, room.Room.FloorY, z), world.Camera.Position) < reach * reach;
    }
}
