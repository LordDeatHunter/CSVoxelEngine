using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Graphics;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Collapse;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.WorldGen.Dens;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// The loose-object draws of the entity pass: the floating item drops, the thrown items in
/// flight, primed blocks, falling sand and gravel, the mining debris, the blocks a collapsing tower
/// throws off and the toppling trees. Each
/// Draw* core takes its own view-projection and a mirror flag, so the water mirror redraws the
/// same objects through them. Owns no GL resource: the world program and the item and block
/// caches stay owned by <see cref="RenderManager"/>. Render thread only.
/// </summary>
internal sealed class ObjectPasses
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    private TextureUnits Units => _owner.Units;

    // The drops the camera pass draws this frame (reused; cleared after the draw so it holds no drop between frames)
    private readonly List<ItemDrop> _visibleDrops = new(256);

    // The falling cubes or debris chips being drawn, one instanced draw per mesh
    private readonly EntityInstanceBatch _cubes = new();

    // A drop's draw stays inside this box about its position, with room for a stuck thrown weapon's model and its
    // offset tip
    private const float DropCullRadius = 3f;

    internal ObjectPasses(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
    }

    /// <summary>
    /// Draws the floating item drops, each spinning about its own center and pulsing in scale.
    /// Block drops draw their atlas cube; pure items (see <see cref="Item"/>) draw their
    /// extruded sprite with its own texture bound (the shader's sampler just reads unit 0).
    /// Only the drops inside the view frustum and the chunk render radius are drawn: drops never expire, so a long
    /// session (fluids washing out plants as chunks stream in) can hold thousands, nearly all out of sight.
    /// </summary>
    internal void RenderItemDrops(Camera camera, IReadOnlyList<ItemDrop> drops)
    {
        if (camera == null || drops.Count == 0) return;
        var frustum = camera.GetViewFrustum();
        var eye = camera.RenderEye;
        const float maxDistance = StreamingConfig.ChunkRadius * Chunk.Size;
        var extent = new Vector3(DropCullRadius);
        _visibleDrops.Clear();
        foreach (var drop in drops)
        {
            if (Vector3.DistanceSquared(drop.Position, eye) > maxDistance * maxDistance) continue;
            if (!frustum.IntersectsAABB(drop.Position - extent, drop.Position + extent)) continue;
            _visibleDrops.Add(drop);
        }
        if (_visibleDrops.Count > 0) DrawItemDrops(_visibleDrops, camera.GetViewProjection(), mirror: false);
        _visibleDrops.Clear();
    }

    internal void DrawItemDrops(IReadOnlyList<ItemDrop> drops, in Matrix4x4 viewProj, bool mirror)
    {
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);

        // Only an item sprite ever takes unit 0 away from the atlas, so the atlas is rebound
        // when one actually did rather than once per drop. Unit 1 (the shadow map) never
        // changes in here.
        var atlasBound = true;

        foreach (var drop in drops)
        {
            Mesh? mesh;
            if (ItemRegistry.TryGet(drop.BlockId) is { } item and not BlockItem)
            {
                var frame = item.Animation == ItemAnimationMode.Loop
                    ? item.FrameAt(_owner.Lighting.Time, 0f)
                    : FluidLayer.FrameOf(drop.Instance);
                if (!_owner.ItemMeshes.TryGetShape(drop.BlockId, out mesh, out var itemTexture, frame)) continue;
                Units.BindUnit(0, TextureTarget.Texture2DArray, itemTexture);
                atlasBound = false;
            }
            else
            {
                if (!atlasBound)
                {
                    _owner.BindEntityTextures(mirror);
                    atlasBound = true;
                }

                mesh = _owner.BlockCubes.Get(drop.BlockId);
                if (mesh == null) continue;
            }

            // A stuck one keeps the pose and size it flew with, quivers about its buried tip as it bites, and is lit
            // from its tail, which is outside whatever it is stuck in
            if (drop.IsStuck)
            {
                var shown = drop.ShownHeading;
                var stuck = Matrix4x4.CreateScale(ThrownProjectile.ScaleOf(drop.BlockId))
                            * ThrownProjectile.AlignedRotation(shown)
                            * Matrix4x4.CreateTranslation(drop.Position
                                + (drop.StuckHeading - shown) * ThrownProjectile.TipReach(drop.BlockId));
                _owner.SetDrawUniforms(stuck, stuck * viewProj, 1f,
                    _owner.LightAt(drop.Position - drop.StuckHeading * ThrownProjectile.TipReach(drop.BlockId)));
                mesh.Render();
                continue;
            }

            // The shape is centered on its own origin, so it spins in place; a pile draws more copies the more it holds
            // (ItemDrop.PileCopies), each at a fixed offset and turn within the same spin, so it reads as a heap and
            // never jitters
            var light = _owner.LightAt(drop.Position);
            var copies = Math.Min(ItemDrop.PileCopies(drop.Count), StackCopyOffsets.Length);
            for (var k = 0; k < copies; k++)
            {
                var (offset, turn) = StackCopyOffsets[k];
                var model = Matrix4x4.CreateScale(drop.Scale)
                            * Matrix4x4.CreateRotationY(turn)
                            * Matrix4x4.CreateTranslation(offset * drop.Scale)
                            * Matrix4x4.CreateRotationY(drop.Spin)
                            * Matrix4x4.CreateTranslation(drop.ShownPosition);
                _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
                mesh.Render();
            }
        }
    }

    // Where a pile's copies sit in its spin frame, in units of the drop's size, and how far each is turned about the
    // vertical: the first is the drop itself, each further copy joins as the pile grows (ItemDrop.PileCopies), the
    // first ones around the base and the last on top
    private static readonly (Vector3 Offset, float Turn)[] StackCopyOffsets =
    [
        (Vector3.Zero, 0f),
        (new Vector3(0.55f, 0.1f, 0.3f), 0.5f),
        (new Vector3(-0.4f, 0.15f, -0.45f), -0.4f),
        (new Vector3(-0.3f, 0.2f, 0.55f), 1.1f),
        (new Vector3(0.1f, 0.75f, -0.05f), -0.9f),
    ];

    internal void RenderThrown(Camera camera, IReadOnlyList<ThrownProjectile> thrown)
    {
        if (camera == null || thrown.Count == 0) return;
        DrawThrown(thrown, camera.GetViewProjection(), mirror: false);
    }

    /// <summary>Draws the webshot bow's temporary webs (<see cref="TempWebs"/>): the cobweb's cross model in each web's
    /// pose (<see cref="TempWebs.Pose"/>, off its cell's grid and spreading open), lit where it stands.</summary>
    internal void RenderTempWebs(Camera camera, IReadOnlyList<TempWebs.View> webs)
    {
        if (camera == null || webs.Count == 0) return;
        var mesh = _owner.BlockCubes.Get(SpiderDenStamp.Cobweb);
        if (mesh == null) return;
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(false);
        var viewProj = camera.GetViewProjection();
        for (var i = 0; i < webs.Count; i++)
        {
            var model = TempWebs.Pose(webs[i]);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(webs[i].Cell + new Vector3(0.5f)));
            mesh.Render();
        }
    }

    internal void DrawThrown(IReadOnlyList<ThrownProjectile> thrown, in Matrix4x4 viewProj, bool mirror)
    {
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);

        var atlasBound = true;

        foreach (var projectile in thrown)
        {
            Mesh? mesh;
            var renderId = projectile.RenderId;
            if (ItemRegistry.IsItem(renderId))
            {
                if (!_owner.ItemMeshes.TryGetThrown(renderId, out mesh, out var itemTexture)) continue;
                Units.BindUnit(0, TextureTarget.Texture2DArray, itemTexture);
                atlasBound = false;
            }
            else
            {
                if (!atlasBound)
                {
                    _owner.BindEntityTextures(mirror);
                    atlasBound = true;
                }

                mesh = _owner.BlockCubes.Get(renderId);
                if (mesh == null) continue;
            }

            var model = Matrix4x4.CreateScale(projectile.Scale)
                        * projectile.Orientation
                        * Matrix4x4.CreateTranslation(projectile.Position);

            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(projectile.Position));
            mesh.Render();
        }
    }

    /// <summary>
    /// Draws the primed blocks at full block size and the lit sticks as their items' lit sprites, strobing white through
    /// uFlash as their fuses burn down. Leaves uFlash at 0 so the other world draws stay textured.
    /// </summary>
    internal void RenderExplosives(Camera camera, ExplosionManager explosions)
    {
        if (camera == null) return;
        if (explosions.Primed.Count > 0) DrawPrimed(explosions.Primed, camera.GetViewProjection(), mirror: false);
        if (explosions.Sticks.Count > 0) DrawSticks(explosions.Sticks, camera.GetViewProjection(), mirror: false);
    }

    internal void DrawSticks(IReadOnlyList<LitStick> sticks, in Matrix4x4 viewProj, bool mirror)
    {
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);
        foreach (var stick in sticks)
        {
            if (!_owner.ItemMeshes.TryGetLit(stick.ItemId, out var mesh, out var texture)) continue;
            Units.BindUnit(0, TextureTarget.Texture2DArray, texture);
            var model = Matrix4x4.CreateScale(LitStick.Size) * stick.Orientation
                                                             * Matrix4x4.CreateTranslation(stick.ShownPosition);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(stick.ShownPosition));
            _owner.WorldShader.SetUniform(_owner.LocFlash, stick.WhiteFlash);
            mesh.Render();
        }
        _owner.WorldShader.SetUniform(_owner.LocFlash, 0f);
    }

    internal void DrawPrimed(IReadOnlyList<PrimedBlock> primed, in Matrix4x4 viewProj, bool mirror)
    {
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);

        var drewFlash = false;

        foreach (var block in primed)
        {
            var mesh = _owner.BlockCubes.Get(block.BlockId);
            if (mesh == null) continue;

            // The cube is centered on its own origin, so it scales about its center
            var model = Matrix4x4.CreateScale(block.Scale)
                        * Matrix4x4.CreateTranslation(block.Position);

            var light = _owner.LightAt(block.Position);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, light);
            _owner.WorldShader.SetUniform(_owner.LocFlash, block.WhiteFlash);
            mesh.Render();
            _owner.Stations.Barrels.DrawLit(block, model, light, viewProj);
            drewFlash = true;
        }

        // uFlash is a frame constant for every other pass, and the translucent water pass runs
        // after the entities, so put it back rather than tinting whatever draws next.
        if (drewFlash)
            _owner.WorldShader.SetUniform(_owner.LocFlash, 0f);
    }

    /// <summary>
    /// Draws the falling sand/gravel cubes the camera can see at full block size. Unlike primed blocks there is no
    /// flash or swell, so the cubes of one block are one instanced draw however many are in the air.
    /// </summary>
    internal void RenderFallingBlocks(Camera camera, IReadOnlyList<FallingBlock> falling)
    {
        if (camera == null || falling.Count == 0) return;
        DrawFallingBlocks(falling, camera.GetViewProjection(), mirror: false);
    }

    internal void DrawFallingBlocks(IReadOnlyList<FallingBlock> falling, in Matrix4x4 viewProj, bool mirror)
    {
        // The mirror's clipped projection makes no frustum to test against, and its list is short already
        var frustum = new Frustum(viewProj);
        var half = new Vector3(0.5f);
        foreach (var block in falling)
        {
            if (!mirror && !frustum.IntersectsAABB(block.Position - half, block.Position + half)) continue;
            var mesh = _owner.BlockCubes.Get(block.BlockId);
            if (mesh == null) continue;

            // The cube is centered on its own origin, like the primed blocks above
            var model = Matrix4x4.CreateTranslation(block.Position);
            var light = _owner.LightAt(block.Position);
            _cubes.Add(mesh, _owner.AtlasTexture, light.Glows, new EntityInstance
            {
                Model = model, Mvp = model * viewProj, LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, 1f),
            });
        }
        DrawCubes(mirror);
    }

    /// <summary>
    /// Draws the live mining debris as small cubes textured as the block they broke off
    /// from (dust chips as its surface, <see cref="DebrisLook"/>). Each cube spins and tumbles about its center and fades through the world
    /// shader's alpha, like the item drops but smaller and never collected.
    /// </summary>
    internal void RenderBlockDebris(Camera camera, IReadOnlyList<BlockDebris> debris)
    {
        if (camera == null || debris.Count == 0) return;

        var viewProj = camera.GetViewProjection();
        foreach (var cube in debris)
        {
            var mesh = cube.Look switch
            {
                DebrisLook.Surface => _owner.BlockCubes.GetSurface(cube.BlockId),
                DebrisLook.Droplet or DebrisLook.Fragment => _owner.BlockCubes.GetDroplet(cube),
                DebrisLook.Color => _owner.BlockCubes.GetColorChip(),
                _ => _owner.BlockCubes.GetTinted(cube.BlockId),
            };
            if (mesh == null) continue;

            var model = cube.ModelMatrix;
            var light = _owner.LightAt(cube.Position);
            // One cached cube per block id serves every cell, so a tinted chip's color rides
            // its record (white for an untinted block, whose mesh sets no bit 4)
            _cubes.Add(mesh, _owner.AtlasTexture, light.Glows, new EntityInstance
            {
                Model = model, Mvp = model * viewProj,
                LightAlpha = new Vector4(light.Sun, light.Block, light.Tint, MathUtils.Clamp01(cube.Alpha)),
                Look = new Vector4(0f, cube.DrawTint.X - 1f, cube.DrawTint.Y - 1f, cube.DrawTint.Z - 1f),
            });
        }
        DrawCubes(mirror: false);
    }

    // Draws the cubes gathered in the batch, one instanced draw per mesh, and empties it
    private void DrawCubes(bool mirror)
    {
        if (_cubes.GroupCount == 0) return;
        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);
        _owner.SetInstanced(true);
        for (var i = 0; i < _cubes.GroupCount; i++)
        {
            _owner.SetDrawEmissive(_cubes.StateOf(i).Glows);
            _cubes.DrawGroup(i, _owner.EntityInstances);
        }
        _owner.SetInstanced(false);
        _cubes.Clear();
    }

    /// <summary>
    /// Draws the blocks a collapsing tower throws off (<see cref="CollapseDebris"/>): whole cubes of the block that fell,
    /// tumbling and rolling about their centers, at full opacity until they burst into chips. Untinted, like the
    /// tower's own blocks, so <c>uBiomeTint</c> stays the white <see cref="RenderBlockDebris"/> leaves it at.
    /// </summary>
    internal void RenderCollapseDebris(Camera camera, IReadOnlyList<CollapseDebris> debris)
    {
        if (camera == null || debris.Count == 0) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        foreach (var block in debris)
        {
            var mesh = _owner.BlockCubes.GetTinted(block.BlockId);
            if (mesh == null) continue;

            var model = Matrix4x4.CreateScale(block.Size)
                        * Matrix4x4.CreateFromQuaternion(block.Orientation)
                        * Matrix4x4.CreateTranslation(block.Position);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(block.Position));
            mesh.Render();
        }
    }

    /// <summary>
    /// Draws the ground a boss's blow heaves (<see cref="GroundHeave"/>): a copy of each heaving block raised
    /// over the real one, a hair narrower so its sides never fight a neighbor's or the real block's faces. A block that
    /// has barely left the ground is skipped, since its copy would fight the real top face.
    /// </summary>
    internal void RenderGroundHeave(Camera camera, GroundHeave heave)
    {
        if (camera == null || heave.Blocks.Count == 0) return;

        _owner.WorldShader.Use();
        _owner.BindWorldTextures();

        var viewProj = camera.GetViewProjection();
        var narrow = Matrix4x4.CreateScale(0.996f, 1f, 0.996f);
        var blocks = heave.Blocks;
        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];
            var lift = heave.LiftOf(block);
            if (lift < JuiceConfig.SlamHeaveMinDrawLift) continue;
            var mesh = _owner.BlockCubes.GetTinted(block.BlockId);
            if (mesh == null) continue;

            var center = block.Center + new Vector3(0f, lift, 0f);
            var model = narrow * Matrix4x4.CreateTranslation(center);
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(center));
            // A grass copy takes its column's tint, like a break chip (RenderBlockDebris)
            _owner.WorldShader.SetUniform(_owner.LocBiomeTint, block.Tint);
            mesh.Render();
        }
        _owner.WorldShader.SetUniform(_owner.LocBiomeTint, Vector3.One);
    }

    /// <summary>
    /// Draws a felled tree swinging around its base. The mesh uploads on first sight (GL is
    /// only legal on this thread); an empty mesh means nothing visible was collected.
    /// </summary>
    internal void RenderTopplingTree(Camera camera, TopplingTree tree)
    {
        if (camera == null || tree == null) return;
        DrawTopplingTree(tree, camera.GetViewProjection(), mirror: false);
    }

    internal void DrawTopplingTree(TopplingTree tree, in Matrix4x4 viewProj, bool mirror)
    {
        tree.EnsureMesh(_gl);

        _owner.WorldShader.Use();
        _owner.BindEntityTextures(mirror);

        foreach (var part in tree.Parts)
        {
            if (part.Meshes.Count == 0) continue;

            var model = part.Model;
            _owner.SetDrawUniforms(model, model * viewProj, 1f, _owner.LightAt(part.LightPoint));
            foreach (var mesh in part.Meshes)
                mesh.Render();
        }
    }
}
