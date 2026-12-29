using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Stations;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.Simulation.Ingots;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The station draws of the entity pass: the food cooking on a campfire, every quern's spinning
/// top and waiting input, what a kiln holds (the crucible bowl, its molten pool, the charge
/// still melting, the stored fuel and the ember bed of a lit hearth) and what sits in a mold's pocket. Owns the quern-top and
/// crucible meshes and the molten quads it draws; the world program and the item and block
/// caches stay owned by <see cref="RenderManager"/>. Render thread only.
/// </summary>
internal sealed class StationPasses : IDisposable
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    // The quern's spinning plate and handle, built from the top quads of its baked model
    // (see QuernRenderer): the chunk only meshes the base, so this entity completes it.
    private Mesh? _quernTop;

    // Where a quern's input lies on that top, read off the same quads (QuernRenderer.InputSeat)
    private QuernRenderer.Seat _quernSeat;

    // The crucible bowl standing in a kiln's opening, built from the crucible item's baked model
    // (see CrucibleItem): it is an item, so nothing meshes it into a chunk.
    private Mesh? _crucibleMesh;

    // One flat liquid quad per molten material, tinted with the material's color and built on
    // first sight. Both the crucible's pool and a mold's fill draw it, scaled and lifted.
    private readonly Dictionary<byte, Mesh> _moltenQuads = new();

    // The glowing coals on a lit hearth: one flat quad wearing the ember tile, built on first sight. A kiln, an
    // alloy furnace and a bloomery (SmithingPasses) all draw it, scaled to their hearth.
    private Mesh? _emberQuad;
    private Mesh? _elementQuad;

    // A tanning vat's liquid: the still-water tile (plain water) and the mud tile (the brown tanning liquor, once a
    // batch tans; tinting the blue water brown only darkens it to black), each one flat quad built on first sight.
    // SmithingPasses draws them.
    private Mesh? _vatWater;
    private Mesh? _vatLiquor;

    private TextureUnits Units => _owner.Units;

    /// <summary>The logs standing on tree stumps, whole or split in two halves.</summary>
    internal StumpLogPass StumpLogs { get; }

    /// <summary>The big machines being built and the ghost of the next.</summary>
    internal BuildingSitePass BuildingSites { get; }

    /// <summary>The campfires' charred and crumbling sticks.</summary>
    internal CharredStickPass CharredSticks { get; }

    /// <summary>What hangs on the drying racks.</summary>
    internal DryingRackPass Racks { get; }

    /// <summary>The milk running from the animals being milked.</summary>
    internal MilkJetPass MilkJets { get; }

    /// <summary>The moving parts of the power blocks and machines.</summary>
    internal PowerPartPasses PowerParts { get; }

    /// <summary>The alembics' gas and the orbs on the orb tables.</summary>
    internal ArcanaWorksPass ArcanaWorks { get; }

    /// <summary>The Lost Gardens' murals, dials and sign stones.</summary>
    internal GardenPanelPass GardenPanels { get; }

    /// <summary>Whether anything a station at <paramref name="cell"/> draws can reach into the view:
    /// <paramref name="reach"/> is how far its props stand out of that cell.</summary>
    internal static bool InView(in Frustum frustum, Vector3 cell, float reach = StationDisplayConfig.CellReach) =>
        frustum.IntersectsAABB(cell - new Vector3(reach), cell + new Vector3(1f + reach));

    /// <summary>
    /// The mesh an item or block id draws as in a station pass, binding the texture it samples:
    /// an item's own sprite texture, or the world atlas - a no-op while that is already bound,
    /// so a run of block results never rebinds. Null when the id has no mesh.
    /// </summary>
    internal Mesh? BindStationMesh(ushort id, ref bool atlasBound)
    {
        if (ItemRegistry.IsItem(id))
        {
            if (!_owner.ItemMeshes.TryGet(id, out var itemMesh, out var itemTexture)) return null;
            Units.BindUnit(0, TextureTarget.Texture2DArray, itemTexture);
            atlasBound = false;
            return itemMesh;
        }

        BindAtlas(ref atlasBound);
        return _owner.BlockCubes.Get(id);
    }

    /// <summary>Rebinds the world atlas after an item mesh left its own texture on unit 0.</summary>
    internal void BindAtlas(ref bool atlasBound)
    {
        if (atlasBound) return;
        _owner.BindWorldTextures();
        atlasBound = true;
    }

    internal StationPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _quernTop = BuildQuernTopMesh();
        _crucibleMesh = BuildCrucibleMesh();
        StumpLogs = new StumpLogPass(gl, owner, this);
        BuildingSites = new BuildingSitePass(gl, owner);
        CharredSticks = new CharredStickPass(gl, owner);
        Racks = new DryingRackPass(gl, owner, this);
        MilkJets = new MilkJetPass(owner, this);
        PowerParts = new PowerPartPasses(gl, owner);
        ArcanaWorks = new ArcanaWorksPass(gl, owner);
        GardenPanels = new GardenPanelPass(gl, owner);
    }

    /// <summary>
    /// The quern's spinning top as a standalone mesh: the plate and handle quads above the
    /// air gap of its baked model (see <see cref="QuernRenderer"/>), centered on the origin
    /// so the render pass can yaw it about the cell center. Like the other content errors,
    /// a quern that baked with no top quads fails fast here rather than rendering half.
    /// </summary>
    private Mesh BuildQuernTopMesh()
    {
        var model = ContentRegistry.RequireBlock("quern").BakedModel
            ?? throw new InvalidOperationException("Block 'quern' has no baked model.");
        var top = new List<BakedQuad>();
        foreach (var quad in model.Quads)
            if (QuernRenderer.IsTopQuad(quad))
                top.Add(quad);
        if (top.Count == 0)
            throw new InvalidOperationException(
                "Block 'quern' baked with no top quads above the spinning split; check its model's air gap.");
        _quernSeat = QuernRenderer.InputSeat(top, StationDisplayConfig.QuernInputMinAcross);
        return Primitives.CreateBlockModel(_gl, top);
    }

    internal void RenderCampfireCooking(Camera camera, CampfireManager campfires)
    {
        if (camera == null || campfires == null) return;

        var drew = false;
        var atlasBound = true;
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var (cell, slot, itemId, _, _) in campfires.CookingView())
        {
            if (!InView(frustum, cell)) continue;
            if (!drew)
            {
                _owner.WorldShader.Use();
                _owner.BindWorldTextures();
                drew = true;
            }

            var mesh = BindStationMesh(itemId, ref atlasBound);
            if (mesh == null) continue;

            var isItem = ItemRegistry.IsItem(itemId);
            var scale = ItemDrop.Size * (isItem ? 1.5f : 1f);
            var offset = CampfireManager.SlotOffsets[slot % CampfireManager.SlotOffsets.Length];
            var yaw = MathF.Atan2(offset.X, offset.Z);
            // Food item sprites lie face-down on the fire with their bottom toward the fire's center, so each
            // slot's yaw points from its offset back to the middle of the cell. A block is a solid cube and
            // sits upright, resting on the fire (its mesh is centered, so it lifts by half its size).
            var placed = Matrix4x4.CreateScale(scale)
                        * (isItem ? SpritePose.LyingFaceDown(yaw) : Matrix4x4.CreateRotationY(yaw))
                        * Matrix4x4.CreateTranslation(cell + new Vector3(0.5f, isItem ? 0f : scale * 0.5f, 0.5f) + offset);

            _owner.SetDrawUniforms(placed, placed * viewProj, 1f, _owner.LightAt(cell + new Vector3(0.5f)));
            mesh.Render();
        }
    }

    /// <summary>
    /// Draws every touched quern's spinning top yawed about its cell center, plus its waiting
    /// input lying flat on the grinding surface and turning with it (<see cref="QuernRenderer.InputSeat"/>).
    /// The chunk holds only the base (see <see cref="QuernRenderer"/>), so this entity is what completes the quern — at rest
    /// angle it sits exactly where the static model would. Tops skip the shadow pass, like
    /// the campfire food below.
    /// </summary>
    internal void RenderQuerns(Camera camera, QuernManager querns)
    {
        if (camera == null || querns == null || !querns.HasAny || _quernTop == null) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (cell, angle, inputId) in querns.QuernView())
        {
            if (!InView(frustum, cell)) continue;
            // The top mesh is centered on its own origin, so it yaws in place
            var center = cell + new Vector3(0.5f, 0.5f, 0.5f);
            var model = Matrix4x4.CreateRotationY(angle) * Matrix4x4.CreateTranslation(center);
            // One sample per quern, shared by the plate and the input lying on it
            var light = _owner.LightAt(center);
            // The input of the quern before may have left its item texture bound
            BindAtlas(ref atlasBound);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
            _quernTop.Render();

            if (inputId == 0) continue;

            var mesh = BindStationMesh(inputId, ref atlasBound);
            if (mesh == null) continue;

            // Lying on the grinding surface in the top's own frame, so it rides round with the stone and the handle; a
            // sprite face-up, a block a cube standing on it
            var isItem = ItemRegistry.IsItem(inputId);
            var across = _quernSeat.Across * (isItem ? 1f : StationDisplayConfig.QuernBlockInputScale);
            var lift = isItem ? SpritePose.RestingLift(across) : across * 0.5f;
            var placed = Matrix4x4.CreateScale(across)
                        * (isItem ? SpritePose.LyingFaceUp(_quernSeat.Yaw) : Matrix4x4.CreateRotationY(_quernSeat.Yaw))
                        * Matrix4x4.CreateTranslation(_quernSeat.Surface - new Vector3(0.5f) + new Vector3(0f, lift, 0f))
                        * model;
            _owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
            mesh.Render();
        }
    }

    /// <summary>
    /// Draws every ingot pile: each ingot uses its native cast model (see <see cref="IngotPileConfig"/>),
    /// three side by side with a gap in each layer, every layer turned 90 degrees from the one below. The chunk meshes
    /// nothing for a pile block. Skips the shadow pass, like the quern tops.
    /// </summary>
    internal void RenderIngotPiles(Camera camera, IngotPileManager piles)
    {
        if (camera == null || piles == null || !piles.HasAny) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (cell, ingots) in piles.View())
        {
            if (!InView(frustum, cell)) continue;
            var center = cell + new Vector3(0.5f, 0f, 0.5f);
            var light = _owner.LightAt(cell + new Vector3(0.5f, 0.5f, 0.5f));
            for (var i = 0; i < ingots.Count; i++)
            {
                if (ItemRegistry.TryGet(ingots[i]) is not { IngotBlockId: not 0 } item) continue;
                BindAtlas(ref atlasBound);
                var mesh = _owner.BlockCubes.Get(item.IngotBlockId);
                if (mesh == null) continue;

                var layer = i / IngotPileConfig.PerLayer;
                var slot = i % IngotPileConfig.PerLayer - IngotPileConfig.PerLayer / 2;
                var model = Matrix4x4.CreateTranslation(0f, IngotPileConfig.IngotHeight * (layer + 0.5f),
                                slot * (IngotPileConfig.IngotWidth + IngotPileConfig.Gap))
                            * Matrix4x4.CreateRotationY(layer % 2 * MathF.PI / 2f)
                            * Matrix4x4.CreateTranslation(center);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                mesh.Render();
            }
        }
    }

    // The bone pile's model, built on first sight: it belongs to no block, since a pile is not one
    private Mesh? _bonePileMesh;

    private Mesh BuildBonePileMesh()
    {
        var model = ModelBaker.Bake(ContentRegistry.ModelFiles!.Resolve("block/skeleton_pile"));
        return Primitives.CreateBlockModel(_gl, model);
    }

    // Reused per frame: the tower's bone pile spots
    private readonly List<Vector3> _pileSpots = [];

    /// <summary>
    /// Draws every battle tower bone pile (entities lying at free positions on the floors, not blocks): the skeleton pile
    /// block's model at each spot, turned by a hash of the spot so a floor's piles do not all face one way. Skips the
    /// shadow pass, like the other station draws.
    /// </summary>
    internal void RenderBonePiles(Camera camera, TowerManager towers)
    {
        if (camera == null || towers == null) return;
        _pileSpots.Clear();
        towers.CollectPileSpots(_pileSpots);
        if (_pileSpots.Count == 0) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();
        var mesh = _bonePileMesh ??= BuildBonePileMesh();

        var viewProj = camera.GetViewProjection();
        var maxDistanceSquared = BonePileDrawDistance * BonePileDrawDistance;
        var frustum = new Frustum(viewProj);
        foreach (var spot in _pileSpots)
        {
            if (!InView(frustum, spot)) continue;
            if (Vector3.DistanceSquared(spot, camera.Position) > maxDistanceSquared) continue;
            var yaw = (uint)(spot.X * 1031f + spot.Z * 2053f) % 628u / 100f;
            var model = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(spot + new Vector3(0f, 0.5f, 0f));
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(spot + new Vector3(0f, 0.5f, 0f)));
            mesh.Render();
        }
    }

    private const float BonePileDrawDistance = 96f;

    /// <summary>
    /// The crucible bowl a kiln holds, as a standalone mesh: the chunk meshes only the kiln's
    /// brickwork, so the vessel standing in its opening is an entity draw like the quern's top.
    /// </summary>
    private Mesh BuildCrucibleMesh()
    {
        var model = ContentRegistry.RequireItem("crucible").BakedModel
            ?? throw new InvalidOperationException(
                "Item 'crucible' has no baked model; its JSON must name one under model.");
        return Primitives.CreateBlockModel(_gl, model);
    }

    /// <summary>
    /// The flat liquid quad of one molten material, built on first sight and kept for the run.
    /// Every pool of that material — in a crucible or in a mold — draws this one mesh.
    /// </summary>
    private Mesh MoltenQuad(MoltenMaterial material)
    {
        if (_moltenQuads.TryGetValue(material.Id, out var mesh)) return mesh;
        // The tint is authored in sRGB and multiplies the decoded lava tile, so decode it too
        var c = material.Color.ToVector4();
        var lin = ColorSpace.SrgbToLinear(new Vector3(c.X, c.Y, c.Z));
        mesh = Primitives.CreateFlatQuad(_gl, Rgba.FromFloat(lin.X, lin.Y, lin.Z, c.W), UvRect.Tile(material.Tile));
        _moltenQuads[material.Id] = mesh;
        return mesh;
    }

    /// <summary>
    /// Draws the ember bed of a lit hearth: ember quads laid side by side over <paramref name="size"/> (across
    /// the opening, then into it; <see cref="KilnRenderer.EmberGrid"/> keeps each near
    /// <see cref="KilnRenderer.EmberTileSize"/>, so a wide hearth is not one stretched tile), turned to the
    /// structure's <paramref name="yaw"/> and centered on <paramref name="center"/>, self-lit and faded to
    /// <paramref name="alpha"/>. The world atlas must be bound.
    /// </summary>
    internal void DrawEmberBed(Vector3 center, Vector2 size, float yaw, float alpha, Matrix4x4 viewProj)
    {
        _emberQuad ??= GlowQuad("ember_bed");
        DrawGlowBed(_emberQuad, center, size, yaw, alpha, viewProj);
    }

    private Mesh GlowQuad(string tile) =>
        Primitives.CreateFlatQuad(_gl, Rgba.FromFloat(1f, 1f, 1f, 1f), UvRect.Tile(TextureAtlas.TileOf(tile)));

    private void DrawGlowBed(Mesh quad, Vector3 center, Vector2 size, float yaw, float alpha, Matrix4x4 viewProj)
    {
        var (columns, rows) = KilnRenderer.EmberGrid(size);
        for (var row = 0; row < rows; row++)
        for (var column = 0; column < columns; column++)
        {
            var model = KilnRenderer.EmberTile(center, size, yaw, column, row);
            _owner.SetDrawUniforms(model, model * viewProj, alpha, EntityLightSample.SelfLit);
            quad.Render();
        }
    }

    /// <summary>
    /// Draws what a kiln holds inside its opening: the crucible bowl, the molten pool rising in
    /// it, the lump of solid charge still waiting to melt over its rim, and the stored fuel
    /// lying on the hearth. The pool's height comes from
    /// <see cref="KilnManager.DisplayMoltenMl"/>, which carries the fraction of the melt tick in
    /// flight, so the surface rises smoothly instead of stepping once per chunk melted; the lump
    /// is its complement (<see cref="KilnManager.DisplayPendingMl"/> through
    /// <see cref="KilnRenderer.PendingStack"/>), so what the pool gains the top lump loses. The pool
    /// holds every molten metal together, tinted as <see cref="KilnManager.PoolMaterial"/>.
    /// </summary>
    internal void RenderKilns(Camera camera, KilnManager kilns)
    {
        if (camera == null || kilns == null || !kilns.HasAny || _crucibleMesh == null) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (anchor, facing, state) in kilns.KilnView())
        {
            if (!InView(frustum, anchor, StationDisplayConfig.StructureReach)) continue;
            BindAtlas(ref atlasBound);
            var layout = state.Profile.Layout;

            // One sample per kiln, at its mouth (KilnLayout.MouthLocal)
            var light = _owner.LightAt(layout.ToWorld(anchor, facing, layout.MouthLocal));

            if (state.Lit)
            {
                // An electric furnace glows by the coils in its floor, not by embers
                var bed = state.Profile.Electric
                    ? _elementQuad ??= GlowQuad("heating_element_hot")
                    : _emberQuad ??= GlowQuad("ember_bed");
                DrawGlowBed(bed, layout.ToWorld(anchor, facing, layout.EmberLocal), layout.EmberSize,
                    KilnRenderer.OpeningYaw(facing), 1f, viewProj);
            }

            // A smeltery's own basin is drawn as the crucible bowl on its pedestal
            if (KilnManager.HoldsMetal(state))
            {
                // CreateBlockModel centers a cell's model on the origin, so lift by half a block
                // to put the bowl's floor back on the hearth. The bowl is symmetric: no yaw.
                var bowl = layout.ToWorld(anchor, facing, layout.CrucibleLocal);
                var model = Matrix4x4.CreateTranslation(bowl + new Vector3(0f, 0.5f, 0f));
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                _crucibleMesh.Render();

                DrawMoltenPool(bowl, KilnManager.DisplayMoltenMl(state), KilnManager.PoolMaterial(state),
                    KilnManager.CrucibleCapacityOf(state), viewProj);

                // The waiting charge stacked over the rim and facing the opening, each piece as the metal it
                // melts into (KilnManager.PendingPile); only the top one, the unit melting, shrinks into the pool
                var foot = layout.ToWorld(anchor, facing, layout.PendingLocal);
                var lumpYaw = KilnRenderer.OpeningYaw(facing);
                var rise = 0f;
                var pile = KilnManager.PendingPile(state);
                for (var i = 0; i < pile.Count; i++)
                {
                    var (inputId, scale) = pile[i];
                    if (BindStationMesh(inputId, ref atlasBound) is not { } lump) continue;
                    var size = KilnRenderer.PendingSize * scale;
                    var flat = ItemRegistry.IsItem(inputId);
                    // Item sprites lie flat, face-up, in a tight pile; blocks stay cubes stacked on each other
                    var placed = flat
                        ? Matrix4x4.CreateScale(size)
                            * SpritePose.LyingFaceUp(lumpYaw + i * 0.35f)
                            * Matrix4x4.CreateTranslation(foot + new Vector3(0f, rise + SpritePose.RestingLift(size), 0f))
                        : Matrix4x4.CreateScale(size)
                            * Matrix4x4.CreateRotationY(lumpYaw + i * 0.6f)
                            * Matrix4x4.CreateTranslation(foot + new Vector3(0f, rise + size * 0.5f, 0f));
                    _owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
                    lump.Render();
                    rise += flat
                        ? SpritePose.HalfThickness(size, SpritePose.ItemSpriteFrame) * 2f + SpritePose.RestingClearance
                        : size * KilnRenderer.PendingStackStep;
                }
            }

            // The bake chamber's charges lie on the hearth floor beside the bowl: what waits to bake on one side,
            // what is baked on the other
            DrawBakeStack(state.Bake.InputId, state.Bake.InputCount, layout.ToWorld(anchor, facing, layout.BakeLocal(baked: false)),
                KilnRenderer.OpeningYaw(facing), light, viewProj, ref atlasBound);
            DrawBakeStack(state.Bake.ResultId, state.Bake.ResultCount, layout.ToWorld(anchor, facing, layout.BakeLocal(baked: true)),
                KilnRenderer.OpeningYaw(facing), light, viewProj, ref atlasBound);

            if (state.Fuel <= 0 || state.FuelItemId == 0 || !StationFuel.IsSolid(state.FuelItemId)) continue;

            var fuelIsItem = ItemRegistry.IsItem(state.FuelItemId);
            var fuelMesh = BindStationMesh(state.FuelItemId, ref atlasBound);
            if (fuelMesh == null) continue;

            // The stored units lie in rows on the hearth floor (KilnLayout.FuelSlotLocal); sprites lie face-up
            // on it, cubes stand on it, both turned to the opening.
            var yaw = KilnRenderer.OpeningYaw(facing);
            var orient = fuelIsItem
                ? SpritePose.LyingFaceUp(yaw)
                : Matrix4x4.CreateRotationY(yaw);
            var lift = fuelIsItem
                ? SpritePose.RestingLift(KilnRenderer.FuelSize)
                : KilnRenderer.FuelSize * 0.5f;
            for (var i = 0; i < state.Fuel; i++)
            {
                var placed = Matrix4x4.CreateScale(KilnRenderer.FuelSize)
                            * orient
                            * Matrix4x4.CreateTranslation(
                                layout.ToWorld(anchor, facing, layout.FuelSlotLocal(i, state.Fuel))
                                + new Vector3(0f, lift, 0f));
                _owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
                fuelMesh.Render();
            }
        }
    }

    /// <summary>
    /// Draws the molten pool of every crucible standing on the ground (<see cref="StandingCrucibleManager"/>): the
    /// chunk mesh draws the bowl or bucket itself (standing on its cell's floor), so this adds only the
    /// pool, at the height and tint a kiln draws it at. A world fluid in a bucket is part of its block's model.
    /// </summary>
    internal void RenderStandingCrucibles(Camera camera, StandingCrucibleManager crucibles)
    {
        if (camera == null || crucibles == null || !crucibles.HasAny) return;
        _owner.WorldShader.Use();
        _owner.BindWorldTextures();
        var viewProj = camera.GetViewProjection();
        var frustum = new Frustum(viewProj);
        foreach (var ((x, y, z), stack) in crucibles.View())
        {
            if (stack.Item is not { CrucibleCapacityMl: > 0 } || !InView(frustum, new Vector3(x, y, z))) continue;
            var contents = stack.Get<CrucibleComponent>();
            DrawMoltenPool(new Vector3(x + 0.5f, y, z + 0.5f), contents.MoltenMl, contents.MostMoltenMaterial,
                stack.Item.CrucibleCapacityMl, viewProj, stack.Item.CrucibleHandle ? PoolBowl.Bucket : PoolBowl.Crucible);
        }
    }

    // The molten pool of a crucible bowl whose floor center is bowl: ml of metal tinted as material, risen to its share
    // of the vessel's capacity. It glows on its own, as the flat quad's baked light always meant
    private void DrawMoltenPool(Vector3 bowl, float ml, byte material, int capacityMl, Matrix4x4 viewProj,
        PoolBowl? shape = null)
    {
        if (capacityMl <= 0 || ml <= 0f) return;
        DrawCruciblePool(Matrix4x4.CreateTranslation(bowl), ml / capacityMl, material, 1f, viewProj, shape);
    }

    /// <summary>
    /// The molten pool of a crucible bowl, in the bowl's own frame <paramref name="bowl"/> (its floor center at the
    /// origin, as a kiln, the ground or a hand holds it): <paramref name="material"/> risen <paramref name="fill01"/> of
    /// the way up, self-lit when hot (<see cref="LiquidLight"/>), at <paramref name="alpha"/>. The world atlas must be
    /// bound.
    /// </summary>
    internal void DrawCruciblePool(in Matrix4x4 bowl, float fill01, byte material, float alpha, Matrix4x4 viewProj,
        PoolBowl? shape = null)
    {
        if (fill01 <= 0f || alpha <= 0f || ContentRegistry.MoltenMaterialById(material) is not { } molten) return;
        var pool = shape ?? PoolBowl.Crucible;
        var liquid = Matrix4x4.CreateScale(pool.Width) * Matrix4x4.CreateTranslation(0f, pool.HeightAt(fill01), 0f) * bowl;
        _owner.SetDrawUniforms(liquid, liquid * viewProj, alpha, LiquidLight(molten, bowl.Translation));
        MoltenQuad(molten).Render();
    }

    /// <summary>Draws the flat surface of a liquid lying in a station's trough: <paramref name="size"/> across x and z of
    /// the station's frame, turned by <paramref name="yaw"/> about its center <paramref name="at"/>. The world atlas must
    /// be bound.</summary>
    internal void DrawLiquidSurface(Vector3 at, Vector2 size, float yaw, byte material, Matrix4x4 viewProj)
    {
        if (ContentRegistry.MoltenMaterialById(material) is not { } liquid) return;
        var surface = Matrix4x4.CreateScale(size.X, 1f, size.Y) * Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(at);
        _owner.SetDrawUniforms(surface, surface * viewProj, 1f, LiquidLight(liquid, at + new Vector3(0f, 0.5f, 0f)));
        MoltenQuad(liquid).Render();
    }

    // Molten metal is its own light source; a cold liquid (latex) is lit by the world like anything else
    private EntityLightSample LiquidLight(MoltenMaterial liquid, Vector3 at) =>
        liquid.Hot ? EntityLightSample.SelfLit : _owner.LightAt(at);

    /// <summary>
    /// The molten stream a crucible pours from <paramref name="lip"/> into a mold at <paramref name="end"/>, falling along
    /// <see cref="PourPose.StreamPoint"/>'s arc, in <paramref name="material"/>'s molten color, self-lit when hot. While the pour
    /// runs (<paramref name="flowing"/>) the stream reaches <paramref name="share"/> of the way down from the lip; once it
    /// stops it is cut off at the lip and only the last <paramref name="share"/> is still falling into the mold. It sways
    /// a little with <paramref name="time"/> and is <paramref name="width"/> blocks thick. The world atlas must be bound.
    /// </summary>
    internal void DrawPourStream(Vector3 lip, Vector3 end, float share, bool flowing, byte material, float time,
        Matrix4x4 viewProj, float width = PourConfig.StreamWidth)
    {
        if (share <= 0f || ContentRegistry.MoltenMaterialById(material) is not { } molten) return;
        var quad = MoltenQuad(molten);
        var light = LiquidLight(molten, lip);
        var from = flowing ? 0f : 1f - share;
        var to = flowing ? share : 1f;
        var sway = MathF.Sin(time * MathF.Tau * PourConfig.StreamWobbleHz);
        var previous = PourPose.StreamPoint(lip, end, from, sway);
        for (var i = 1; i <= PourConfig.StreamSegments; i++)
        {
            var next = PourPose.StreamPoint(lip, end, MathUtils.Lerp(from, to, i / (float)PourConfig.StreamSegments), sway);
            DrawMoltenColumn(quad, previous, next, width, light, viewProj);
            previous = next;
        }
    }

    // A bake stack: up to KilnRenderer.MaxBakeShown units of one id piled at foot, sprites lying flat face-up one on another,
    // blocks as cubes stacked straight up, all turned to the opening
    private void DrawBakeStack(ushort id, int count, Vector3 foot, float yaw, EntityLightSample light, Matrix4x4 viewProj,
        ref bool atlasBound)
    {
        if (id == 0 || count <= 0 || BindStationMesh(id, ref atlasBound) is not { } mesh) return;
        const float size = KilnRenderer.BakeSize;
        var flat = ItemRegistry.IsItem(id);
        // Blocks stack at their own height, so quarter-high molds lie on one another
        var step = flat
            ? SpritePose.HalfThickness(size, SpritePose.ItemSpriteFrame) * 2f + SpritePose.RestingClearance
            : size * BlockType.ById[id]!.Hitboxes.Max(box => box.Max.Y);
        var lift = flat ? SpritePose.RestingLift(size) : size * 0.5f;
        var orient = flat ? SpritePose.LyingFaceUp(yaw) : Matrix4x4.CreateRotationY(yaw);
        for (var i = 0; i < Math.Min(count, KilnRenderer.MaxBakeShown); i++)
        {
            var placed = Matrix4x4.CreateScale(size) * orient
                         * Matrix4x4.CreateTranslation(foot + new Vector3(0f, lift + step * i, 0f));
            _owner.SetDrawUniforms(placed, placed * viewProj, 1f, light);
            mesh.Render();
        }
    }

    /// <summary>
    /// Draws what sits in a mold's pocket: the molten pool rising as it is poured, then
    /// dissolving into the finished cast's sprite as it cools. The two alphas come from
    /// <see cref="CastingRenderer"/> and always sum to 1, so the cross-fade reads as one
    /// dissolve over the whole cooling time rather than a cut. The liquid is drawn after the
    /// sprite because it lies above it.
    /// </summary>
    internal void RenderCastings(Camera camera, CastingManager castings)
    {
        if (camera == null || castings == null || !castings.HasAny) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var atlasBound = true;

        var frustum = new Frustum(viewProj);
        foreach (var (cell, materialId, fill01, cool01, done, resultId, faucetStream) in castings.CastingView())
        {
            if (!InView(frustum, cell)) continue;
            var resultIsItem = ItemRegistry.IsItem(resultId);
            var pocket = CastingRenderer.PocketFor(!resultIsItem);
            if (done || cool01 > 0f)
            {
                var mesh = BindStationMesh(resultId, ref atlasBound);
                if (mesh == null) continue;

                // The cast lies face-up in the pocket, filling it; a block result stands in its basin as large as
                // it is once placed
                var sprite = resultIsItem
                    ? Matrix4x4.CreateScale(CastingRenderer.ResultSize)
                      * SpritePose.LyingFaceUp(0f)
                      * Matrix4x4.CreateTranslation(cell + new Vector3(0.5f, CastingRenderer.ResultY, 0.5f))
                    : BlockInPocket(resultId, pocket) * Matrix4x4.CreateTranslation(cell);

                _owner.SetDrawUniforms(sprite, sprite * viewProj, done ? 1f : CastingRenderer.ResultAlpha(cool01),
                    _owner.LightAt(cell + new Vector3(0.5f)));
                mesh.Render();
            }

            if (done || fill01 <= 0f) continue;
            if (ContentRegistry.MoltenMaterialById(materialId) is not { } material) continue;

            BindAtlas(ref atlasBound);
            var liquid = Matrix4x4.CreateScale(pocket.Width)
                        * Matrix4x4.CreateTranslation(cell + new Vector3(0.5f,
                            pocket.LiquidHeightAt(fill01), 0.5f));
            // Self-lit when hot, like the kiln's pool
            _owner.SetDrawUniforms(liquid, liquid * viewProj, CastingRenderer.LiquidAlpha(cool01),
                LiquidLight(material, cell + new Vector3(0.5f)));
            MoltenQuad(material).Render();

            if (faucetStream)
                DrawFaucetStream(cell, pocket.LiquidHeightAt(fill01), material, viewProj);
        }

        // Leave the shared alpha uniform where every other entity pass expects it
        _owner.SetDrawAlpha(1f);
    }

    // How each block result stands in its basin, in the cell, read off its model once
    private readonly Dictionary<ushort, Matrix4x4> _blockResults = new();

    private Matrix4x4 BlockInPocket(ushort id, CastingRenderer.Pocket pocket)
    {
        if (_blockResults.TryGetValue(id, out var placed)) return placed;
        var (min, max) = BlockCubeCache.MeshBounds(BlockType.ById[id]!);
        var (scale, y) = pocket.Rest(min, max);
        return _blockResults[id] = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(0.5f, y, 0.5f);
    }

    /// <summary>
    /// The molten stream a faucet over a mold pours: a thin column from the faucet's spout
    /// (<see cref="CastingRenderer.FaucetSpoutY"/> up in the cell over the mold) down to the pool's surface, drawn as the
    /// metal's molten quad stood upright four ways round, so it reads from any side, lit like the pool.
    /// </summary>
    private void DrawFaucetStream(Vector3 cell, float liquidY, MoltenMaterial material, Matrix4x4 viewProj)
    {
        var top = 1f + CastingRenderer.FaucetSpoutY;
        if (top <= liquidY) return;
        DrawMoltenColumn(MoltenQuad(material), cell + new Vector3(0.5f, top, 0.5f), cell + new Vector3(0.5f, liquidY, 0.5f),
            CastingRenderer.FaucetStreamWidth, LiquidLight(material, cell + new Vector3(0.5f)), viewProj);
    }

    // A square column of molten metal from one point to another, width across: the metal's flat quad stood up along
    // the column (its Z onto the column's axis), pushed out to the column's skin and turned to each of its four sides,
    // so it reads from any side, in the pool's light
    private void DrawMoltenColumn(Mesh quad, Vector3 from, Vector3 to, float width, EntityLightSample light,
        Matrix4x4 viewProj)
    {
        var axis = to - from;
        var length = axis.Length();
        if (length <= 1e-5f) return;
        var along = axis / length;
        var across = Vector3.Cross(Vector3.UnitZ, along);
        across = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : Vector3.UnitX;
        // The column's own frame: x across it, y along it, z the third way round
        var third = Vector3.Cross(across, along);
        var frame = new Matrix4x4(
            across.X, across.Y, across.Z, 0f,
            along.X, along.Y, along.Z, 0f,
            third.X, third.Y, third.Z, 0f,
            0f, 0f, 0f, 1f) * Matrix4x4.CreateTranslation((from + to) * 0.5f);
        for (var turn = 0; turn < 4; turn++)
        {
            var side = Matrix4x4.CreateScale(width, 1f, length)
                       * Matrix4x4.CreateRotationX(-MathF.PI / 2f)
                       * Matrix4x4.CreateTranslation(0f, 0f, width * 0.5f)
                       * Matrix4x4.CreateRotationY(turn * MathF.PI / 2f)
                       * frame;
            _owner.SetDrawUniforms(side, side * viewProj, 1f, light);
            quad.Render();
        }
    }

    /// <summary>The flat liquid quad of a tanning vat: plain water, or the brown tanning liquor once its batch tans.
    /// Built on first sight and kept for the run; the world atlas must be bound.</summary>
    internal Mesh VatLiquid(bool liquor)
    {
        if (liquor)
            return _vatLiquor ??= LiquidQuad("mud");
        return _vatWater ??= LiquidQuad("water_still");
    }

    private Mesh LiquidQuad(string tile) =>
        Primitives.CreateFlatQuad(_gl, Rgba.FromFloat(1f, 1f, 1f, 1f), UvRect.Tile(TextureAtlas.TileOf(tile)));

    /// <summary>Frees the quern top, the crucible bowl, the ember quad, the vat liquids and every molten quad built so
    /// far, in the order the renderer always freed them.</summary>
    public void Dispose()
    {
        _quernTop?.Dispose();
        _crucibleMesh?.Dispose();
        _bonePileMesh?.Dispose();
        _emberQuad?.Dispose();
        _elementQuad?.Dispose();
        _vatWater?.Dispose();
        _vatLiquor?.Dispose();
        foreach (var quad in _moltenQuads.Values)
            quad.Dispose();
        _moltenQuads.Clear();
        StumpLogs.Dispose();
        BuildingSites.Dispose();
        Racks.Dispose();
        PowerParts.Dispose();
        ArcanaWorks.Dispose();
        GardenPanels.Dispose();
    }
}
