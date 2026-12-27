using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Simulation.Leatherwork;
using VoxelEngine.Simulation.Smithing;
using VoxelEngine.Simulation.WorkStations;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The iron works' draws of the entity pass: what a bloomery holds (the ore charge in its throat, the fuel bed and
/// the finished blooms in its tapping arch, and the glow of its hearth and throat, which follows the fire's heat)
/// what lies on a work station (an anvil's metal, a fleshing beam's hides), what is in a tanning vat (its water or
/// liquor, the hides soaking in it, the leather left when it is done), what hangs on a drying rack, and every bellows that is pressed down, squashed to its height. Where a bloomery's props lie is <see cref="BloomeryLayout"/>. Owns no GL
/// resource: the meshes, the ember quad and the texture binds are <see cref="StationPasses"/>'s. Render thread only.
/// </summary>
internal sealed class SmithingPasses(RenderManager owner, StationPasses stations)
{
    private const float PieceSize = KilnRenderer.FuelSize;
    private const float WorkPieceSize = 0.36f;
    // How far apart along x a station's stack and its finished results lie when both are on it
    private const float WorkPileSpread = 0.2f;

    // A pool station draws one piece of its material per this many units, so a deep pool stays a low heap
    private const int PoolUnitsPerPiece = 6;
    // A work station's stack draws at most this many pieces, each standing for an even share past it, so 32 chain
    // is a pile rather than a tower and still shrinks as the work spends it
    private const int MaxStackPieces = 10;

    // Where on a pool station's surface the picked piece is shaped, and where the rest of the pool waits meanwhile
    private static readonly Vector3 ShapingSpot = new(-0.06f, 0f, 0.06f);
    private static readonly Vector3 PoolAside = new(0.2f, 0f, -0.2f);
    // A tanning vat's inside: the liquid's width and the floor the finished leather lies on
    private const float VatInnerWidth = 12f / 16f;
    private const float VatFloorY = 2f / 16f;
    // Radians each piece of a pile turns against the one below, so the pile reads as separate pieces
    private const float StackTwist = 0.18f;

    // When each work station was last hit, for the jolt of its stack
    private readonly WorkHitPulses _hitPulses = new();

    // How high each block shaped on a pool station reaches (ModelTopShare), read off its model once
    private readonly Dictionary<ushort, float> _modelTops = new();

    /// <summary>
    /// Draws every bloomery's props and every work station's stack. Nothing is drawn for the station or the shaft
    /// themselves: they are the block's own model.
    /// </summary>
    internal void RenderSmithing(Camera camera, SmithingStations smithing, ChunkManager chunks)
    {
        if (camera == null || smithing == null) return;
        if (!smithing.HasAny && smithing.Bellows.Active.Count == 0) return;

        owner.WorldShader.Use();
        owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (anchor, facing, state) in smithing.Bloomeries.View())
            if (StationPasses.InView(frustum, anchor, StationDisplayConfig.StructureReach))
                DrawBloomery(anchor, facing, state, viewProj, ref atlasBound);

        foreach (var (anchor, state) in smithing.CokeOvens.View())
            if (StationPasses.InView(frustum, anchor, StationDisplayConfig.StructureReach))
                DrawCokeOven(anchor, state, viewProj, ref atlasBound);

        var now = owner.Lighting.Time;
        foreach (var (cell, state) in smithing.WorkStations.View())
            DrawWorkStation(cell, state, now, frustum, viewProj, ref atlasBound);
        _hitPulses.Sweep(now);

        foreach (var (cell, state) in smithing.Vats.View())
            if (StationPasses.InView(frustum, cell))
                DrawVat(cell, state, viewProj, ref atlasBound);

        foreach (var (cell, rack) in smithing.Racks.View())
            if (!rack.IsEmpty && StationPasses.InView(frustum, cell))
                DrawRack(cell, rack, chunks.GetStateGlobal((int)cell.X, (int)cell.Y, (int)cell.Z) & 3, viewProj, ref atlasBound);

        // A pressed bellows: its block model squashed to its height, standing on the cell's floor (the chunk
        // mesh leaves the cell out while it is not a full block, see BellowsSquash)
        foreach (var (cell, id, height) in smithing.Bellows.Active)
        {
            if (!StationPasses.InView(frustum, cell)) continue;
            stations.BindAtlas(ref atlasBound);
            if (owner.BlockCubes.Get(id) is not { } cube) continue;
            var model = Matrix4x4.CreateScale(1f, height, 1f)
                        * Matrix4x4.CreateTranslation(cell + new Vector3(0.5f, height * 0.5f, 0.5f));
            owner.SetDrawUniforms(model, model * viewProj, 1f, owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f)));
            cube.Render();
        }

        // Leave the shared alpha uniform where every other entity pass expects it
        owner.SetDrawAlpha(1f);
    }

    private void DrawBloomery(Vector3 anchor, int facing, BloomeryManager.BloomeryState state, Matrix4x4 viewProj,
        ref bool atlasBound)
    {
        var light = owner.LightAt(BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.MouthLocal));
        var yaw = KilnRenderer.OpeningYaw(facing);

        if (state.Lit)
        {
            stations.BindAtlas(ref atlasBound);
            var glow = BloomeryRules.GlowAlpha(state.Heat);
            stations.DrawEmberBed(BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.HearthEmberLocal),
                BloomeryLayout.HearthEmberSize, yaw, glow, viewProj);
            stations.DrawEmberBed(BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.ThroatEmberLocal),
                new Vector2(BloomeryLayout.ThroatEmberSize), yaw, glow, viewProj);
        }

        DrawFuelBed(anchor, facing, state, yaw, light, viewProj, ref atlasBound);

        var (charge, topScale) = BloomeryLayout.ChargeStack(state.Ore,
            state.UnitProgress / Config.BloomeryConfig.SecondsPerOre);
        DrawPile(state.Profile.OreId, charge, topScale,
            BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.ChargeLocal), yaw, PieceSize, light, viewProj,
            ref atlasBound);

        DrawPile(HotMetals.HotOf(state.Profile.BloomId), state.Blooms, 1f,
            BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.BloomLocal), yaw, PieceSize, light, viewProj, ref atlasBound);
        DrawPile(state.Heating.InputId, state.Heating.InputCount, 1f,
            BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.HeatingLocal), yaw, PieceSize, light, viewProj, ref atlasBound);
        DrawPile(state.Heating.ResultId, state.Heating.ResultCount, 1f,
            BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.HeatedLocal), yaw, PieceSize, light, viewProj, ref atlasBound);
    }

    // The embers and the stored fuel in the firebox and the creosote in the trough; the chamber is shut
    private void DrawCokeOven(Vector3 anchor, CokeOvenState state, Matrix4x4 viewProj, ref bool atlasBound)
    {
        var yaw = KilnRenderer.OpeningYaw(state.Facing);
        if (state.Lit || state.LiquidMl > 0) stations.BindAtlas(ref atlasBound);
        if (state.Lit)
            stations.DrawEmberBed(CokeOvenLayout.ToWorld(anchor, state.Facing, CokeOvenLayout.EmberLocal), CokeOvenLayout.EmberSize,
                yaw, 1f, viewProj);
        if (state.LiquidMl > 0)
            stations.DrawLiquidSurface(CokeOvenLayout.ToWorld(anchor, state.Facing,
                    CokeOvenLayout.LiquidLocal(state.LiquidMl / (float)Math.Max(1, state.Profile.TankMl))),
                CokeOvenLayout.TroughSize, yaw, state.Profile.LiquidId, viewProj);

        if (state.Fuel <= 0 || !StationFuel.IsSolid(state.FuelItemId)
            || stations.BindStationMesh(state.FuelItemId, ref atlasBound) is not { } mesh)
            return;
        var light = owner.LightAt(CokeOvenLayout.ToWorld(anchor, state.Facing, CokeOvenLayout.MouthLocal));
        var isItem = ItemRegistry.IsItem(state.FuelItemId);
        var orient = isItem ? SpritePose.LyingFaceUp(yaw) : Matrix4x4.CreateRotationY(yaw);
        var lift = isItem ? SpritePose.RestingLift(PieceSize) : PieceSize * 0.5f;
        for (var i = 0; i < state.Fuel; i++)
        {
            var at = CokeOvenLayout.ToWorld(anchor, state.Facing, CokeOvenLayout.FuelLocal(i, lift * 2f)) + new Vector3(0f, lift, 0f);
            var placed = Matrix4x4.CreateScale(PieceSize) * orient * Matrix4x4.CreateTranslation(at);
            owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
            mesh.Render();
        }
    }

    // The stored fuel as a bed on the hearth floor (BloomeryLayout.FuelSlotLocal): sprites lie face-up on it,
    // cubes stand on it, both turned to the arch
    private void DrawFuelBed(Vector3 anchor, int facing, BloomeryManager.BloomeryState state, float yaw,
        EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound)
    {
        if (state.Fuel <= 0 || state.FuelItemId == 0) return;
        if (stations.BindStationMesh(state.FuelItemId, ref atlasBound) is not { } mesh) return;

        var isItem = ItemRegistry.IsItem(state.FuelItemId);
        var orient = isItem ? SpritePose.LyingFaceUp(yaw) : Matrix4x4.CreateRotationY(yaw);
        var lift = isItem ? SpritePose.RestingLift(PieceSize) : PieceSize * 0.5f;
        for (var i = 0; i < state.Fuel; i++)
        {
            var placed = Matrix4x4.CreateScale(PieceSize)
                         * orient
                         * Matrix4x4.CreateTranslation(
                             BloomeryLayout.ToWorld(anchor, facing, BloomeryLayout.FuelSlotLocal(i, state.Fuel))
                             + new Vector3(0f, lift, 0f));
            owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
            mesh.Render();
        }
    }

    // A pile of `count` pieces of `id` standing on `foot`: each rests on the one below and is turned a little
    // against it, and the top one is drawn at `topScale` of its size (the unit a bloomery is smelting away). An
    // item is a face-up sprite, a block a cube.
    // A work station's stack on its surface, beside it the second input stacked with it (a chain piece's lining) and the
    // finished results waiting for their collect item
    private void DrawWorkStation(Vector3 cell, WorkStationManager.State state, float now, in Frustum frustum,
        Matrix4x4 viewProj, ref bool atlasBound)
    {
        if (state.IsEmpty || BlockType.ById[state.BlockId]?.WorkStation is not { } profile) return;
        // Watched out of view too, so a stack that comes into view does not jolt for a hit long past
        var sinceHit = _hitPulses.Observe(cell, state, now);
        if (!StationPasses.InView(frustum, cell)) return;
        var light = owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f));
        var spread = state.InputCount > 0 && (state.FinishedCount > 0 || state.ExtraCount > 0) ? WorkPileSpread : 0f;
        var surface = cell + new Vector3(0.5f, profile.SurfaceY, 0.5f);
        if (profile.Pool)
        {
            DrawPool(state, surface, light, viewProj, ref atlasBound, sinceHit, (int)(cell.X * 31f + cell.Z * 17f));
            return;
        }
        if (state.InputCount > 0)
            DrawPile(state.InputId, StackPieces(state.InputCount), 1f, surface + new Vector3(spread, 0f, 0f), 0f, WorkPieceSize, light,
                viewProj, ref atlasBound, sinceHit);
        if (state.ExtraCount > 0)
            DrawPile(state.ExtraId, StackPieces(state.ExtraCount), 1f, surface - new Vector3(spread, 0f, 0f), 0f, WorkPieceSize, light,
                viewProj, ref atlasBound, sinceHit);
        // Beside the second input when there is one too, else where it would lie
        if (state.FinishedCount > 0)
            DrawPile(state.FinishedId, state.FinishedCount, 1f,
                surface - (state.ExtraCount > 0 ? new Vector3(0f, 0f, WorkPileSpread) : new Vector3(spread, 0f, 0f)), 0f,
                WorkPieceSize, light, viewProj, ref atlasBound);
    }

    private static int StackPieces(int count)
    {
        if (count <= MaxStackPieces) return count;
        var perPiece = (count + MaxStackPieces - 1) / MaxStackPieces;
        return (count + perPiece - 1) / perPiece;
    }

    // A pool station's material as a low heap of pieces. Once a piece is picked, one lump of it is set out to be shaped
    // and the rest of the heap moves aside; the lump shrinks as the piece grows out of it in its place, every hit
    // squashing both and throwing off bits (ClayShaping)
    private void DrawPool(WorkStationManager.State state, Vector3 surface, EntityLightSample light, Matrix4x4 viewProj,
        ref bool atlasBound, float sinceHit, int cellSeed)
    {
        var pieces = (state.InputCount + PoolUnitsPerPiece - 1) / PoolUnitsPerPiece;
        if (state.Selected is not { } recipe)
        {
            DrawPile(state.InputId, pieces, 1f, surface, 0f, WorkPieceSize, light, viewProj, ref atlasBound, sinceHit);
            return;
        }

        // The hit that finished a piece leaves the count at 0 and drops the piece: the next lump is set out whole and
        // still, and only that hit's bits still fly
        var finishing = state.Hits == 0 && sinceHit < Config.StationDisplayConfig.HitSeconds;
        if (state.InputCount <= 0 && !finishing) return;
        DrawPile(state.InputId, pieces - 1, 1f, surface + PoolAside, 0f, WorkPieceSize * 0.8f, light, viewProj,
            ref atlasBound, sinceHit);

        var spot = surface + ShapingSpot;
        var pose = finishing
            ? ClayShaping.At(0f, float.PositiveInfinity)
            : ClayShaping.At(ClayShaping.Progress(state.Hits, recipe.Hits, sinceHit), sinceHit);
        // The lump rides on top of the piece growing under it, so it sinks into the piece as it gives itself up
        var pieceTop = 0f;
        if (pose.PieceSize > 0f)
            pieceTop = DrawShape(recipe.ResultId, spot, pose.PieceSize, pose.Height, pose.Width, 0f, light, viewProj,
                ref atlasBound);
        if (state.InputCount > 0)
            DrawShape(recipe.InputId, spot + new Vector3(0f, pieceTop, 0f), pose.LumpSize, pose.Height, pose.Width, 0f,
                light, viewProj, ref atlasBound);
        var seed = cellSeed + (finishing ? recipe.Hits : state.Hits);
        for (var i = 0; i < Config.StationDisplayConfig.Bits; i++)
        {
            var bit = ClayShaping.BitAt(i, seed, sinceHit, pose.LumpSize * 0.5f);
            if (bit.Size <= 0f) continue;
            DrawShape(recipe.InputId, spot + bit.Offset, bit.Size, 1f, 1f, bit.Spin, light, viewProj, ref atlasBound);
        }
    }

    // One shape standing on `foot` at `size`, its height and width scaled by `height` and `width` and turned by `yaw`:
    // a block is its model, an item a face-up sprite, which a stretch lifts off the surface so the bounce reads from
    // above as well. Returns how far its top stands over `foot`.
    private float DrawShape(ushort id, Vector3 foot, float size, float height, float width, float yaw,
        EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound)
    {
        if (stations.BindStationMesh(id, ref atlasBound) is not { } mesh) return 0f;
        var across = size * width;
        var tall = size * height;
        Matrix4x4 placed;
        float top;
        if (ItemRegistry.IsItem(id))
        {
            var hop = MathF.Max(0f, height - 1f) * size;
            var rest = SpritePose.RestingLift(size) * height;
            placed = Matrix4x4.CreateScale(across, across, tall)
                     * SpritePose.LyingFaceUp(yaw)
                     * Matrix4x4.CreateTranslation(foot + new Vector3(0f, hop + rest, 0f));
            top = rest * 2f;
        }
        else
        {
            placed = Matrix4x4.CreateScale(across, tall, across)
                     * Matrix4x4.CreateRotationY(yaw)
                     * Matrix4x4.CreateTranslation(foot + new Vector3(0f, tall * 0.5f, 0f));
            top = tall * ModelTopShare(id);
        }
        owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
        mesh.Render();
        return top;
    }

    // How high a block's drawn model reaches, as a share of the size it is drawn at (1 for a full cube; a mold's tray
    // far less), so what rests on it rests on its top
    private float ModelTopShare(ushort id)
    {
        if (_modelTops.TryGetValue(id, out var share)) return share;
        share = 1f;
        if (BlockType.ById[id] is { BakedModel: not null } type)
        {
            var (quads, scale, center) = BlockCubeCache.WholeModel(type);
            var maxY = float.MinValue;
            foreach (var quad in quads)
            foreach (var position in quad.Positions)
                maxY = MathF.Max(maxY, position.Y);
            if (quads.Count > 0) share = MathUtils.Clamp01(0.5f + (maxY - center.Y) * scale);
        }
        _modelTops[id] = share;
        return share;
    }

    // A vat's liquid at its profile's height, the batch's hides floating in it, and the leather on its floor once done
    private void DrawVat(Vector3 cell, TanningVatManager.VatState state, Matrix4x4 viewProj, ref bool atlasBound)
    {
        if (state.IsEmpty || state.Profile is not { } profile) return;
        var light = owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f));
        var surface = cell + new Vector3(0.5f, profile.LiquidY, 0.5f);
        if (state.Water)
        {
            stations.BindAtlas(ref atlasBound);
            var liquid = Matrix4x4.CreateScale(VatInnerWidth) * Matrix4x4.CreateTranslation(surface);
            owner.SetDrawUniforms(liquid, liquid * viewProj, 1f, light);
            stations.VatLiquid(TanningRules.CanTan(state) || state.Progress > 0f).Render();
        }
        if (state.Hides > 0)
            DrawPile(state.InputId, state.Hides, 1f, surface, 0f, WorkPieceSize, light, viewProj, ref atlasBound);
        if (state.Leather > 0)
            DrawPile(state.Bath!.ResultId, state.Leather, 1f, cell + new Vector3(0.5f, VatFloorY, 0.5f), 0f, WorkPieceSize,
                light, viewProj, ref atlasBound);
    }

    // What hangs on a rack: each peg's item by its stem, the fresh one until it is dry and then what it became
    private void DrawRack(Vector3 cell, RackState rack, int facing, Matrix4x4 viewProj, ref bool atlasBound)
    {
        const float size = Config.DryingConfig.HungSize;
        var pegs = rack.Profile.Pegs[facing];
        var yaw = KilnRenderer.OpeningYaw(facing);
        var light = owner.LightAt(cell + new Vector3(0.5f, 1.2f, 0.5f));
        for (var i = 0; i < pegs.Length; i++)
        {
            var id = rack.ItemOn(i);
            if (id == 0 || stations.BindStationMesh(id, ref atlasBound) is not { } mesh) continue;
            var twist = yaw + (i % 2 == 0 ? 1f : -1f) * Config.DryingConfig.HungTwist;
            var hung = Matrix4x4.CreateScale(size) * SpritePose.HungByTheStem(twist)
                       * Matrix4x4.CreateTranslation(cell + pegs[i] - new Vector3(0f, size * 0.5f, 0f));
            owner.SetDrawUniforms(hung, hung * viewProj, 1f, light);
            mesh.Render();
        }
    }

    private void DrawPile(ushort id, int count, float topScale, Vector3 foot, float yaw, float pieceSize,
        EntityLightSample light, Matrix4x4 viewProj, ref bool atlasBound, float sinceHit = float.PositiveInfinity)
    {
        if (count <= 0 || id == 0 || stations.BindStationMesh(id, ref atlasBound) is not { } mesh) return;

        var isItem = ItemRegistry.IsItem(id);
        var rise = 0f;
        for (var i = 0; i < count; i++)
        {
            var size = pieceSize * (i == count - 1 ? topScale : 1f);
            if (size <= 0f) break;
            // A tool's hit jolts the pile: each piece jumps, spread flat by the blow and knocked askew
            var jolt = WorkHitJolt.At(sinceHit, i);
            var twist = yaw + (i % 2 == 0 ? 1f : -1f) * StackTwist * (i % 3) + jolt.Twist;
            var across = size * (1f + jolt.Spread);
            var height = size * (1f - jolt.Spread);
            var placed = isItem
                ? Matrix4x4.CreateScale(across)
                  * SpritePose.LyingFaceUp(twist)
                  * Matrix4x4.CreateTranslation(
                      foot + new Vector3(0f, rise + jolt.Lift + SpritePose.RestingLift(size), 0f))
                : Matrix4x4.CreateScale(across, height, across)
                  * Matrix4x4.CreateRotationY(twist)
                  * Matrix4x4.CreateTranslation(foot + new Vector3(0f, rise + jolt.Lift + height * 0.5f, 0f));
            owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
            mesh.Render();
            rise += isItem
                ? SpritePose.HalfThickness(size, SpritePose.ItemSpriteFrame) * 2f + SpritePose.RestingClearance
                : size;
        }
    }
}
