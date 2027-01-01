using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Graphics;
using VoxelEngine.Lod;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Settings;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Bells;
using VoxelEngine.Simulation.Doors;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering;

/// <summary>
/// The depth-only sun shadow passes run first each frame: the near cascade with the chunk,
/// entity and player casters, the far cascade with the chunk casters and the non-buried LOD
/// regions, each chunk set through one indirect draw of the CHUNK_DRAW shadow program. The far
/// maps are drawn a share a frame, as <see cref="FarShadowMaps"/> asks. The
/// cascades, both shadow programs and the chunk-draw ring stay owned by
/// <see cref="RenderManager"/>, and <see cref="FrameLighting"/> places the cascades' light
/// boxes. Render thread only.
/// </summary>
internal sealed class ShadowPass
{
    private readonly GL _gl;
    private readonly RenderManager _owner;

    // The CHUNK_DRAW shadow program's uniform locations, resolved once by the constructor.
    private int _locChunkShadowViewProj;
    private int _locChunkShadowDrawBase;
    private int _locChunkShadowTime;
    private int _locChunkShadowSway;
    private int _locChunkShadowWind;
    private int _locChunkShadowWindOffset;
    private int _locChunkShadowOpaque;
    // The plain shadow program's switch to the instanced mob and falling cube casters, and the casters gathered for it
    private readonly int _locShadowInstanced;
    private readonly EntityInstanceBatch _mobCasters = new();

    // The near cascade only: which chunk casters can reach a texel any consumer samples this frame.
    // A far map is sampled for many frames (FarShadowMaps), so its whole box is drawn, never receiver-culled.
    private readonly ShadowCasterCull _nearCull = new();

    // The chunks a cascade's culls keep, ordered nearest the light first (SortTowardLight), and each one's light depth
    private readonly List<Chunk> _casterChunks = new();
    private float[] _casterDepths = new float[256];

    // Below High Shadow Quality the chunk casters' alpha test samples the atlas through this sampler: the atlas's own
    // filtering without the anisotropy. Seen from the sun most faces are grazing, so the anisotropic fetch of every leaf
    // and fringe texel cost about a third of the near cascade; without it a grazing leaf face reads a coarser mip of its
    // holes, which moves the speckle inside a canopy's shadow, not its outline (PERF F43).
    private readonly uint _casterSampler;

    private FrameLighting Lighting => _owner.Lighting;
    private TextureUnits Units => _owner.Units;
    private RenderTargets Targets => _owner.Targets;
    private MobPasses Mobs => _owner.Mobs;
    private PlayerPasses Players => _owner.Players;
    private GpuPassTimer GpuTimer => _owner.GpuTimer;

    internal ShadowPass(GL gl, RenderManager owner)
    {
        _gl = gl;
        _owner = owner;
        _locChunkShadowViewProj = _owner.ChunkShadowShader.GetUniformLocation("uViewProj");
        _locChunkShadowDrawBase = _owner.ChunkShadowShader.GetUniformLocation("uDrawBase");
        _locChunkShadowTime = _owner.ChunkShadowShader.GetUniformLocation("uTime");
        _locChunkShadowSway = _owner.ChunkShadowShader.GetUniformLocation("uSwayStrength");
        _locChunkShadowWind = _owner.ChunkShadowShader.GetUniformLocation("uWind");
        _locChunkShadowWindOffset = _owner.ChunkShadowShader.GetUniformLocation("uWindOffset");
        _locChunkShadowOpaque = _owner.ChunkShadowShader.GetUniformLocation("uOpaqueCasters");
        _locShadowInstanced = _owner.ShadowShader.GetUniformLocation("uInstanced");

        _gl.CreateSamplers(1, out _casterSampler);
        _gl.SamplerParameter(_casterSampler, SamplerParameterI.MinFilter, (int)GLEnum.NearestMipmapLinear);
        _gl.SamplerParameter(_casterSampler, SamplerParameterI.MagFilter, (int)GLEnum.Nearest);
        _gl.SamplerParameter(_casterSampler, SamplerParameterI.WrapS, (int)GLEnum.Repeat);
        _gl.SamplerParameter(_casterSampler, SamplerParameterI.WrapT, (int)GLEnum.Repeat);
        _gl.SamplerParameter(_casterSampler, (SamplerParameterF)GLEnum.TextureMaxAnisotropy, 1f);
    }

    /// <summary>Deletes the caster sampler; <see cref="RenderManager.Dispose"/> calls it.</summary>
    internal void Dispose() => _gl.DeleteSampler(_casterSampler);

    /// <summary>
    /// Depth-only passes that fill both shadow cascades. The near pass renders every caster
    /// inside the near light box: opaque chunk meshes, primed blocks, falling blocks, slimes,
    /// goblins (<paramref name="goblins"/>), the chests (<paramref name="chestChunks"/>, posed by <paramref name="chestLids"/>), toppling trees and the player. The far pass then renders only the opaque chunk casters
    /// inside the far box - entities are sub-texel at that range - plus every non-buried LOD
    /// region (<paramref name="lodRegions"/>) it holds, drawn with opaque foliage so the LOD
    /// ring is shadowed by its own hills and canopy out to the far box. Both run first each frame,
    /// before anything draws to the scene target; water never casts. Only the share of the far casters that is due
    /// (<see cref="FarShadowMaps.Due"/>, decided by <see cref="FrameLighting"/>) is drawn in a frame and confirmed with
    /// <see cref="FarShadowMaps.MarkDrawn"/>, every caster in the far box in its turn, with no receiver cull, so a finished
    /// map stays valid for any later view. Only the near cascade's chunk casters are culled to
    /// those whose light-space footprint can reach a texel any consumer samples this frame
    /// (<see cref="ShadowCasterCull"/>: the camera pyramid, plus the mirror's whenever it may
    /// render, unbounded along the sun), which leaves every sampled texel bit-identical; entity
    /// casters stay culled to the near box only.
    /// <paramref name="chunks"/> describes <see cref="ChunkManager.Renderable"/>, a superset of the
    /// casters: water-only and buried chunks are in it and are skipped here (<see cref="ChunkCullTable.MayCast"/>). The chunk casters that
    /// survive the culls are drawn with a single <c>glMultiDrawElementsIndirect</c> per cascade
    /// through <see cref="ChunkDrawBatch"/> (<see cref="DrawChunkCasters"/>); primed blocks, falling
    /// blocks and trees keep the plain program. It times itself as the <c>shadowNear</c> and
    /// <c>shadowFar</c> profiler rows (CPU and GPU), split where the far cascade starts, because
    /// TIME_ELAPSED ranges cannot nest; both brackets wrap the whole body after the one early
    /// return, so no range is ever left open.
    /// </summary>
    internal void RenderShadows(Camera camera, ChunkCullTable chunks,
        IReadOnlyList<PrimedBlock> primed, IReadOnlyList<FallingBlock> falling, IEnumerable<TopplingTree> trees,
        PlayerModel? player = null, IReadOnlyList<Slime>? slimes = null,
        IReadOnlyList<LodRegion>? lodRegions = null, IReadOnlyList<Goblin>? goblins = null,
        IReadOnlyList<RiggedMob>? hellMobs = null,
        IReadOnlyList<RiggedMob>? skyMobs = null, IReadOnlyList<Sandworm>? sandworms = null,
        IReadOnlyList<RiggedMob>? skeletons = null, IReadOnlyList<RiggedMob>? skeletonKings = null,
        IReadOnlyList<RiggedMob>? caveMobs = null, IReadOnlyList<RiggedMob>? gardenBosses = null,
        IReadOnlyList<RiggedMob>? forestEnts = null,
        IReadOnlyList<RiggedMob>? gardenMobs = null, IReadOnlyList<RiggedMob>? wildlife = null,
        IReadOnlyList<RiggedMob>? dummies = null,
        IReadOnlyList<Chunk>? chestChunks = null, ChestLids? chestLids = null,
        IReadOnlyList<DoorSwing>? doorSwings = null, IReadOnlyList<BellSwing>? bellSwings = null,
        PowerPartScene? parts = null)
    {
        // The dry strength, not the wet-faded one: submerged, the caustics and the sun shafts
        // still sample this map even though the world diffuse has stopped using it.
        if (camera == null || Lighting.ShadowStrengthDry <= 0f) return;

        FrameProfiler.Begin(ProfileSection.ShadowNear);
        GpuTimer.BeginGpuPass(ProfileSection.ShadowNear);

        // The near kernel's diagonal taps mirror the shader's uShadowSoftness <= 0 branch; the far
        // cascade is read with one tap.
        BeginReceivers(_nearCull, _owner.NearShadow, pcfKernel: LightingConfig.ShadowSoftnessTexels > 0f, camera);

        var size = (uint)_owner.NearShadow.MapSize;

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _owner.NearShadow.Fbo);
        _gl.Viewport(0, 0, size, size);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        // No color is written, so blending would only cost fill rate
        _gl.Disable(EnableCap.Blend);

        _owner.ShadowShader.Use();
        // The depth texture is this pass's render target, so it must not stay bound to unit 1
        // while it draws: sampling and rendering the same texture is a feedback loop, and
        // drivers are free to return garbage for it. RenderManager.BindWorldTextures rebinds it
        // afterwards.
        Units.BindUnit(1, TextureTarget.Texture2D, 0);
        Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.AtlasTexture);
        _owner.ShadowShader.SetUniform("uTime", Lighting.Time);
        _owner.ShadowShader.SetUniform("uSwayStrength", GameSettings.LeafSway);
        _owner.ShadowShader.SetUniform("uWind", Lighting.WindDirection * SkyConfig.WindLean);
        _owner.ShadowShader.SetUniform("uWindOffset", Lighting.WindOffset);
        FloraPushUniforms.Apply(_owner.ShadowShader, _owner.FloraPush);

        var frustum = new Frustum(_owner.NearShadow.ViewProj);

        // The chunk casters go through the CHUNK_DRAW variant and one MultiDrawElementsIndirect;
        // the entity loops below keep the plain program, which is still bound above for them.
        _owner.ChunkShadowShader.Use();
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowTime, Lighting.Time);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowSway, GameSettings.LeafSway);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowWind, Lighting.WindDirection * SkyConfig.WindLean);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowWindOffset, Lighting.WindOffset);
        FloraPushUniforms.Apply(_owner.ChunkShadowShader, _owner.FloraPush);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowViewProj, _owner.NearShadow.ViewProj);
        DrawChunkCasters(chunks, frustum, _nearCull, camera.RenderEye, _owner.NearShadow.ViewProj);
        _owner.ShadowShader.Use();

        foreach (var block in primed)
        {
            var mesh = _owner.BlockCubes.Get(block.BlockId);
            if (mesh == null) continue;

            var model = Matrix4x4.CreateScale(block.Scale)
                        * Matrix4x4.CreateTranslation(block.Position);
            _owner.ShadowShader.SetUniform("uModel", model);
            _owner.ShadowShader.SetUniform("uLightMVP", model * _owner.NearShadow.ViewProj);
            mesh.Render();
        }

        // The mobs and the falling cubes are gathered into one batch and drawn instanced, one draw per part mesh and texture
        var mobZone = TraceRecorder.Zone("shadow.mobs");
        foreach (var block in falling)
            if (_owner.BlockCubes.Get(block.BlockId) is { } cube)
                AddCaster(cube, _owner.AtlasTexture, Matrix4x4.CreateTranslation(block.Position), frustum);
        if (slimes != null && Mobs.SlimeMesh is { } slimeMesh)
        {
            // Through the atlas, which the slime casters have always been alpha-tested against
            foreach (var slime in slimes)
                AddCaster(slimeMesh, _owner.AtlasTexture, MobPasses.SlimeTransform(slime), frustum);
        }

        if (goblins != null && goblins.Count > 0)
        {
            // On the goblin skin, like the player casters: cutout texels would otherwise be alpha-tested against the
            // atlas
            foreach (var goblin in goblins)
            {
                if (Mobs.RigOf(goblin.Type) is not { } goblinRig || !MayCast(goblin, goblinRig, frustum)) continue;
                AddRigCasters(goblin, goblinRig, frustum);

                // The flint in the hand casts too, on its own texture.
                if (goblin.Ammo <= 0 || !_owner.ItemMeshes.TryGet(Mobs.FlintId, out var stone, out var stoneTexture))
                    continue;
                AddCaster(stone, stoneTexture, MobPasses.HeldStone(goblinRig, goblin.PoseFor(goblinRig.Skeleton, Mobs.Frame)),
                    frustum);
            }
        }

        AddRealmCasters(hellMobs, frustum);
        AddRealmCasters(skyMobs, frustum);
        AddRealmCasters(skeletons, frustum);
        AddRealmCasters(skeletonKings, frustum);
        AddRealmCasters(caveMobs, frustum);
        AddRealmCasters(gardenBosses, frustum);
        AddRealmCasters(forestEnts, frustum);
        AddRealmCasters(gardenMobs, frustum);
        AddRealmCasters(wildlife, frustum);
        AddRealmCasters(dummies, frustum);
        AddSandwormCasters(sandworms, frustum);
        // The moving parts of the power blocks, which their chunks leave out, on the atlas like the chunk casters
        if (parts is { } scene)
            foreach (var (mesh, model, _) in _owner.Stations.PowerParts.Gather(scene, frustum, lit: false))
                AddCaster(mesh, _owner.AtlasTexture, model, frustum);
        // The track and the carts, drawn from their models on their own skins
        if (_owner.Rails.Scene is { } rail)
            foreach (var (mesh, skin, model) in _owner.Rails.Casters(rail, frustum, camera.Position))
                AddCaster(mesh, skin, model, frustum);
        // The electric wires near by
        if (_owner.Wires.Scene is { } wires)
            foreach (var (mesh, strand, model) in _owner.Wires.Casters(wires, frustum, camera.Position))
                AddCaster(mesh, strand, model, frustum);
        // The garden's statues, whose blocks cast only their plinths
        foreach (var piece in _owner.Statues.Gather(frustum, camera.Position))
            AddCaster(piece.Mesh, piece.Skin, piece.Model, frustum);
        // The skeletons on the museum pedestals, whose blocks cast only their plinths too
        foreach (var piece in _owner.Fossils.Gather(frustum))
            AddCaster(piece.Mesh, piece.Skin, piece.Model, frustum);
        DrawMobCasters();
        mobZone.Dispose();

        // The chests are no part of the chunk casters above: they are drawn from the chest model, lids as they stand
        if (chestChunks != null && chestLids != null && chestChunks.Count > 0)
            _owner.Chests.DrawCasters(chestChunks, chestLids, frustum, _owner.NearShadow.ViewProj);
        // ...nor are the doors that are mid-swing, which their chunks leave out until the panel arrives
        if (doorSwings is { Count: > 0 })
            _owner.Doors.DrawCasters(doorSwings, frustum, _owner.NearShadow.ViewProj);
        if (bellSwings is { Count: > 0 })
            _owner.Bells.DrawCasters(bellSwings, frustum, _owner.NearShadow.ViewProj);

        foreach (var tree in trees)
        {
            tree.EnsureMesh(_gl);
            foreach (var part in tree.Parts)
            {
                if (part.Meshes.Count == 0) continue;

                var model = part.Model;
                _owner.ShadowShader.SetUniform("uModel", model);
                _owner.ShadowShader.SetUniform("uLightMVP", model * _owner.NearShadow.ViewProj);
                foreach (var mesh in part.Meshes)
                    mesh.Render();
            }
        }

        // The oaks the sleeping ents pass for, whose leaves sway like the trees'
        foreach (var piece in _owner.EntOaks.Gather(frustum, camera.RenderEye))
        {
            _owner.ShadowShader.SetUniform("uModel", piece.Model);
            _owner.ShadowShader.SetUniform("uLightMVP", piece.Model * _owner.NearShadow.ViewProj);
            piece.Mesh.Render();
        }

        if (player != null && camera != null)
        {
            Players.LocalFigure.Drape(player, camera.Pitch, Players.LocalArmor);
            Units.BindUnit(0, TextureTarget.Texture2DArray, Players.LocalFigure.Skin);
            foreach (var part in PlayerModel.AllParts)
                DrawPlayerPartShadow(player, part, camera);
            Players.Gliders.RenderShadow(camera, player);
            Players.Whips.RenderShadow(camera, Players.LocalLash);
            Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.AtlasTexture);
        }

        // The far cascade: the same depth-only chunk casters into its own coarse maps, a share of them a frame.
        // The near timing range ends here and the far one starts: TIME_ELAPSED queries cannot
        // nest, so the two rows are consecutive, and both stay balanced on a frame with nothing due.
        GpuTimer.EndGpuPass(ProfileSection.ShadowNear);
        FrameProfiler.End(ProfileSection.ShadowNear);
        FrameProfiler.Begin(ProfileSection.ShadowFar);
        GpuTimer.BeginGpuPass(ProfileSection.ShadowFar);

        if (_owner.FarShadows.Due.Count > 0)
        {
            // Same feedback-loop guard as unit 1 above: this pass renders into the far maps.
            Units.BindUnit(RenderManager.FarShadowUnit, TextureTarget.Texture2D, 0);
            Units.BindUnit(RenderManager.FarShadowNextUnit, TextureTarget.Texture2D, 0);
            Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.AtlasTexture);
            for (var i = 0; i < _owner.FarShadows.Due.Count; i++)
                RenderFarShare(_owner.FarShadows.Due[i], chunks, lodRegions, camera.RenderEye);
            _owner.FarShadows.MarkDrawn();
        }

        // Back to the HDR scene target (which restores the viewport) and the blend state the
        // world passes expect
        Targets.BindSceneTarget();
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        GpuTimer.EndGpuPass(ProfileSection.ShadowFar);
        FrameProfiler.End(ProfileSection.ShadowFar);
    }

    /// <summary>
    /// Draws one share of a far map's casters through the view-proj it was placed with: the opaque chunks and the drawn LOD
    /// groups inside the far box whose turn it is, with no receiver cull, so the finished map serves any view. The leaves
    /// stand as they will at the map's own moment, or the shares of one map would disagree. No entity casters - they are
    /// sub-texel at this range, and skipping them keeps the pass to two indirect draws. The caller restores the scene
    /// target and the blend state.
    /// </summary>
    private void RenderFarShare(in FarShadowMaps.Share share, ChunkCullTable chunks, IReadOnlyList<LodRegion>? lodRegions,
        Vector3 eye)
    {
        var viewProj = share.Map.ViewProj;
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, share.Map.Fbo);
        _gl.Viewport(0, 0, (uint)share.Map.MapSize, (uint)share.Map.MapSize);
        if (share.Begins) _gl.Clear(ClearBufferMask.DepthBufferBit);
        _owner.ChunkShadowShader.Use();
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowViewProj, viewProj);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowTime, (float)share.Time);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowWind, Wind.Direction(share.Time) * SkyConfig.WindLean);
        _owner.ChunkShadowShader.SetUniform(_locChunkShadowWindOffset, Wind.Offset(share.Time, SkyConfig.WindGustSpeed));
        var farFrustum = new Frustum(viewProj);
        DrawChunkCasters(chunks, farFrustum, null, eye, viewProj, share);

        // The LOD ring casts into the far cascade only: the near box never reaches it. Only the groups that draw cast
        // (LodRegion.OpaqueRuns): a chunk volume a real chunk or a finer level stands in for casts from there. A caster
        // is always drawn at full alpha; the fade-in is TerrainPasses.RenderLod's alone.
        if (lodRegions != null)
        {
            _owner.ChunkShadowShader.SetUniform(_locChunkShadowOpaque, 1);
            var drawn = ShadowCascade.DrawnVolume(viewProj);
            var runs = 0;
            foreach (var region in lodRegions) runs += region.OpaqueRuns.Count;
            _owner.ChunkDraws.BeginPass(runs);

            for (var i = 0; i < lodRegions.Count; i++)
            {
                var region = lodRegions[i];
                if (!region.DrawsOpaque) continue;

                var min = region.BoundsMin;
                if (!share.Holds(min.X, min.Z)) continue;

                var max = region.BoundsMax;
                if (!farFrustum.IntersectsAABB(min, max)) continue;

                region.AddOpaqueDraws(_owner.ChunkDraws, 1f, drawn, null);
            }

            _owner.ChunkDraws.Draw(_owner.LodGeometry.Vao, _owner.ChunkShadowShader, _locChunkShadowDrawBase);
            _owner.ChunkShadowShader.SetUniform(_locChunkShadowOpaque, 0);
        }
    }

    // One realm's mobs (hell's, the sky's, the wildlife...) into the near cascade, each on its own kind's skin
    private void AddRealmCasters(IReadOnlyList<RiggedMob>? mobs, in Frustum frustum)
    {
        if (mobs == null) return;
        foreach (var mob in mobs)
        {
            if (Mobs.RigOf(mob.Type) is { } rig && MayCast(mob, rig, frustum)) AddRigCasters(mob, rig, frustum);
        }
    }

    // The sandworm segments into the near cascade, on the worm's own skin
    private void AddSandwormCasters(IReadOnlyList<Sandworm>? worms, in Frustum frustum)
    {
        if (worms == null || Mobs.SandwormRig is not { } rig) return;
        foreach (var worm in worms)
        {
            foreach (var (model, mesh, _) in Mobs.GatherSandwormParts(worm))
                AddCaster(rig.Meshes[mesh], rig.Texture, model, frustum);
        }
    }

    // Every part of one rigged mob into the near cascade on its skin, then the items its kind holds on their own sprite
    // textures (the cutout is alpha-tested)
    private void AddRigCasters(RiggedMob mob, RigMeshes rig, in Frustum frustum)
    {
        var parts = mob.PoseFor(rig.Skeleton, Mobs.Frame);
        for (var i = 0; i < rig.Meshes.Length; i++)
        {
            if (!mob.ShowsPart(rig.PartNames[i])) continue;
            var model = rig.PartMatrix(mob, parts, i, _owner.LightSource);
            var decay = mob.DecayOf(rig.PartNames[i]);
            AddCaster(rig.Meshes[i], rig.Texture, model, frustum, decay);
            if (Mobs.ArmorOn(mob, rig.PartNames[i]) is { } armor)
                AddCaster(armor.Mesh, armor.Texture, model, frustum, decay);
        }

        foreach (var item in mob.Type.Held)
        {
            if (!_owner.ItemMeshes.TryGetShape(item.ItemId, out var held, out var texture)) continue;
            AddCaster(held, texture, rig.HeldMatrix(mob, item, parts, held, _owner.LightSource), frustum,
                mob.DecayOf(item.Part));
        }

        if (mob is not AntleredOne { Afterlife: { } after }) return;
        foreach (var (plant, model, decay) in Mobs.SprigsOn(mob, after))
            AddCaster(plant, _owner.AtlasTexture, model, frustum, decay);
    }

    // One entity model mesh (a rig part, the slime body, a held item) into the mob caster batch when it may reach a
    // texel of the near cascade. Only the light MVP is recorded: the program reads uModel for leaf sway alone, and no
    // entity model vertex sways (Vertex.IsSwaying is a chunk mesher flag), so a stale uModel can never move one. A body
    // coming apart (decay) records its model too, for the heights its texels go by.
    private void AddCaster(Mesh mesh, uint texture, in Matrix4x4 model, in Frustum frustum, in BodyDecay decay = default)
    {
        if (!MayCast(model, mesh, frustum)) return;
        var caster = new EntityInstance { Mvp = model * _owner.NearShadow.ViewProj };
        if (decay.Dissolve > 0f)
        {
            caster.Model = model;
            caster.Rot(decay, mesh);
        }
        _mobCasters.Add(mesh, texture, glows: false, caster);
    }

    // The gathered mob casters, one instanced draw per (mesh, texture); the atlas goes back on unit 0 after them
    private void DrawMobCasters()
    {
        if (_mobCasters.GroupCount == 0) return;
        _owner.ShadowShader.SetUniform(_locShadowInstanced, 1);
        for (var i = 0; i < _mobCasters.GroupCount; i++)
        {
            Units.BindUnit(0, TextureTarget.Texture2DArray, _mobCasters.StateOf(i).Texture);
            _mobCasters.DrawGroup(i, _owner.EntityInstances);
        }
        _owner.ShadowShader.SetUniform(_locShadowInstanced, 0);
        _mobCasters.Clear();
        Units.BindUnit(0, TextureTarget.Texture2DArray, _owner.AtlasTexture);
    }

    // Whether an entity mesh drawn with model can write a near texel a receiver samples: inside the cascade's box and
    // past the receiver cull, the chunk casters' own exact tests on the mesh's world box
    private bool MayCast(in Matrix4x4 model, Mesh mesh, in Frustum frustum)
    {
        Frustum.WorldBox(model, mesh.BoundsMin, mesh.BoundsMax, out var min, out var max);
        return frustum.MayDrawBox(min, max) && _nearCull.MayShadowReceivers(min, max);
    }

    // The same of a whole rigged mob, before it is posed; the pieces of one falling apart are only tested one by one
    private bool MayCast(RiggedMob mob, RigMeshes rig, in Frustum frustum)
    {
        if (RigMeshes.Detached(mob, _owner.LightSource)) return true;
        Mobs.DrawBox(mob, rig, out var min, out var max);
        return frustum.MayDrawBox(min, max) && _nearCull.MayShadowReceivers(min, max);
    }

    /// <summary>
    /// Appends every opaque chunk caster that survives the mesh, burial, light-frustum and
    /// receiver (<paramref name="cull"/>) culls to one <see cref="ChunkDrawBatch"/> pass, nearest
    /// the light first by the cascade's <paramref name="viewProj"/> (<see cref="SortTowardLight"/>),
    /// and draws it with a single <c>glMultiDrawElementsIndirect</c>. A null <paramref name="cull"/>
    /// (a far map) keeps every caster in the frustum, and a <paramref name="share"/> only those whose turn it is.
    /// <c>_owner.ChunkShadowShader</c> must be bound with the cascade's view-proj already set.
    /// </summary>
    private void DrawChunkCasters(ChunkCullTable chunks, Frustum frustum, ShadowCasterCull? cull, Vector3 eye,
        in Matrix4x4 viewProj, FarShadowMaps.Share? share = null)
    {
        var zone = TraceRecorder.Zone("shadow.walk");
        _casterChunks.Clear();
        var planes = new FrustumLanes(frustum, Chunk.Size);
        for (var i = 0; i < chunks.Count; i += ChunkCullTable.Lanes)
        {
            var (x, y, z) = chunks.Corners(i);
            var kept = planes.Intersects(x, y, z);
            // A caster whose footprint reaches no texel any consumer samples cannot change the frame.
            if (cull != null) kept &= cull.MayShadowReceivers(x, y, z);
            for (var rows = chunks.Rows(i, kept, ChunkCullTable.Casts); rows != 0; rows &= rows - 1)
            {
                var chunk = chunks.Chunks[i + BitOperations.TrailingZeroCount(rows)];
                if (share is { } due && !due.Holds(chunk.WorldMin.X, chunk.WorldMin.Z)) continue;
                _casterChunks.Add(chunk);
            }
        }

        zone.Dispose();
        using (TraceRecorder.Zone("shadow.sort"))
            SortTowardLight(viewProj);

        zone = TraceRecorder.Zone("shadow.fill");
        // Up to two ranges a chunk (ChunkIndexRanges.ShadowRanges)
        _owner.ChunkDraws.BeginPass(_casterChunks.Count * 2);
        var fringeReach = FringeDistance.BlocksOf(GameSettings.FringeDistance);
        foreach (var chunk in _casterChunks)
        {
            // The shadow caster range: the depth-only merged quads stand in for the solid faces' visible ones
            // (ShadowCasterMesh); a chunk casts its leaf fringe fins only where the camera draws them (FringeDistance)
            var slice = chunk.OpaqueSlice!.Value;
            var fins = FringeDistance.ShowsFins(chunk.WorldMin, eye, fringeReach);
            var ranges = chunk.IndexRanges.ShadowRanges(fins, out var firstA, out var countA, out var firstB, out var countB);
            _owner.ChunkDraws.AddRange(slice, firstA, countA, chunk.WorldMin, 1f);
            if (ranges == 2 && countB > 0)
                _owner.ChunkDraws.AddRange(slice, firstB, countB, chunk.WorldMin, 1f);
        }

        zone.Dispose();
        // The atlas is on unit 0 for these draws only (the entity casters bind their own skins there)
        var cheap = !ShadowQualities.AnisotropicCasters(GameSettings.ShadowQuality);
        if (cheap) _gl.BindSampler(0, _casterSampler);
        _owner.ChunkDraws.Draw(_owner.OpaqueChunkGeometry.Vao, _owner.ChunkShadowShader, _locChunkShadowDrawBase);
        if (cheap) _gl.BindSampler(0, 0);
    }

    // Orders the gathered casters nearest the light first. A depth-only map does not depend on the draw order (each
    // texel keeps the nearest depth), but a fragment behind depth already written is rejected before it shades, so the
    // crowns and roofs going first spare the alpha test of the leaves and ground under them (PERF.md F48).
    private void SortTowardLight(in Matrix4x4 viewProj)
    {
        var count = _casterChunks.Count;
        if (_casterDepths.Length < count) _casterDepths = new float[Math.Max(count, _casterDepths.Length * 2)];
        for (var i = 0; i < count; i++)
        {
            var chunk = _casterChunks[i];
            // An orthographic light: clip z grows away from the light and needs no divide
            _casterDepths[i] = Vector4.Transform(new Vector4((chunk.WorldMin + chunk.WorldMax) * 0.5f, 1f), viewProj).Z;
        }

        _casterDepths.AsSpan(0, count).Sort(CollectionsMarshal.AsSpan(_casterChunks));
    }

    /// <summary>
    /// Starts <paramref name="cull"/> for <paramref name="cascade"/> this frame and adds every
    /// view that can sample it: the camera pyramid (the world program, the leaf backlight, the
    /// caustics and the rays/godrays marches) and the water mirror's whenever it may render. It
    /// serves the near cascade only: a far map is drawn from its whole box, since
    /// one culled to this frame's receivers would be stale for the next view.
    /// </summary>
    private static void BeginReceivers(ShadowCasterCull cull, ShadowCascade cascade, bool pcfKernel, Camera camera)
    {
        cull.Begin(cascade.ViewProj, cascade.MapSize, ShadowCasterCull.ReceiverReachTexels(pcfKernel),
            ShadowCasterCull.CasterReachBlocks);
        var projection = camera.GetProjectionMatrix();
        // Twice the far plane: headroom for the rays' and godrays' unprojection, which slides a
        // sky target along its view ray.
        var far = 2f * Camera.FarPlane;
        // RenderEye is Lighting.CameraPos, the marches' origin.
        cull.AddViewPyramid(camera.GetViewMatrix(), projection, far, camera.RenderEye);
        if (!ReflectionCull.MirrorMayRender(WorldGenerationConfig.WaterEnabled && GameSettings.WaterReflections,
                camera.RenderEye.Y, camera.IsEyeInWater))
            return;
        var mirrorView = ReflectionCull.MirrorView(camera.RenderEye, camera.ViewDirection,
            RenderManager.WaterPlaneY, out var mirroredEye, out _);
        cull.AddViewPyramid(mirrorView, projection, far, mirroredEye);
    }

    private void DrawPlayerPartShadow(PlayerModel player, string part, Camera camera)
    {
        var model = player.GetPartMatrix(part, camera.Position, camera.PlayerYaw, camera.Pitch);
        _owner.ShadowShader.SetUniform("uModel", model);
        _owner.ShadowShader.SetUniform("uLightMVP", model * _owner.NearShadow.ViewProj);
        Players.DrawPart(part, Players.LocalArmor, Players.LocalFigure, lit: false);
    }
}
