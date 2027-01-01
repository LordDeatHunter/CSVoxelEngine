using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using VoxelEngine.Content;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Magic.Book;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using VoxelEngine.Rendering;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.UI;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.DevStudio;

/// <summary>
/// A minimal standalone renderer for DevStudio: content registry, block atlas, the
/// world shader and the player/item meshes, without the game's chunk and LOD geometry pools
/// (which would allocate hundreds of megabytes to draw one model). Player and held-item
/// matrices come straight from <see cref="PlayerModel"/> and <see cref="RenderManager.PoseHeldItem"/>,
/// so the pose matches the game; lighting is fixed daylight so the transform is easy to read.
/// The ENTITIES tab draws an <see cref="EntityPreviewState"/> part by part
/// (<see cref="RenderEntity"/>), the TREES section a <see cref="TreePreviewState"/>'s ground and grown tree
/// (<see cref="TreeMeshes"/>) and the MACHINES section its block (<see cref="MachineSceneRenderer"/>).
/// </summary>
public sealed class DebugSceneRenderer : IDisposable
{
    private static readonly Vector3 SunDirection = Vector3.Normalize(new Vector3(0.45f, 0.8f, 0.35f));
    private static readonly Vector3 SunColor = new(1f, 0.96f, 0.88f);
    private static readonly Vector3 Ambient = new(0.42f, 0.45f, 0.52f);
    private static readonly Vector3 FogColor = new(0.3f, 0.6f, 0.9f);
    // Texels less opaque than this are cut out of everything but a blended draw
    private const float AlphaCutoff = 0.5f;
    private static readonly Vector3[] NoPoints = new Vector3[8];

    private readonly GL _gl;
    private readonly Shader _world;
    private readonly uint _atlasTexture;
    private readonly SheetUniforms _sheets;
    private uint _dummyColor;
    private uint _dummyShadow;
    private uint _whiteTex;
    private Mesh? _stringRod;
    private Mesh? _lineRod;
    private Mesh? _hookRod;
    // The glide mode's glider, loaded when it is first drawn
    // The opened gliders drawn so far, by whether they are parachutes
    private readonly Dictionary<bool, (Mesh Mesh, uint Texture)> _gliders = [];
    // A wound bandage's plates: one unit cube per shade
    private readonly Dictionary<Rgba, Mesh> _wrapPlates = new();

    /// <summary>The bait drawn on a held fishing rod's hook (DEV_STUDIO_BAIT), 0 for a bare hook.</summary>
    internal ushort RodBait { get; set; }
    private readonly float _lavaLayer;
    private readonly PlayerFigures _figures;
    private readonly BlockCubeCache _blockCubes;
    private readonly ItemMeshCache _itemMeshes;
    // The debugger renders straight into display space, so the trail keeps its sRGB color undecoded.
    private readonly SliceTrailRenderer _sliceTrail;
    private readonly int _locModel;
    private readonly int _locMvp;
    private readonly int _locAlpha;
    private readonly int _locAlphaCutoff;
    private readonly int[] _locPointPos;
    private readonly int[] _locPointColor;
    // Resolved in the ctor body after ContentRegistry.Load: a field initializer would run first,
    // against an empty registry.
    private readonly ushort _flintId;
    // Entity rigs, built the first time the ENTITIES tab shows each one.
    private readonly Dictionary<(string Type, int Variant), EntityPreview> _entityPreviews = new();

    // One entity's per-part meshes (ordinal-sorted names, index-aligned), rig and skin.
    private sealed record EntityPreview(RigSkeleton Skeleton, Mesh[] Parts, Matrix4x4[] Pose, uint Texture);

    // The TREES section's meshes
    private readonly TreeMeshes _trees;
    // The MACHINES section's block: its meshes, embers and gas
    private readonly MachineSceneRenderer _machine;
    private readonly WhipPreviewRenderer _whips;
    // The STATUES tab's figure with its whole and its cracked skin, and the plinth of the shown sign
    private EntityPreview? _statue;
    private uint _crackedStatue;
    private (ushort Block, Mesh Mesh)? _plinth;

    public PlayerRig Rig { get; }
    public UIRenderer Ui { get; }

    public DebugSceneRenderer(GL gl)
    {
        _gl = gl;

        ContentRegistry.Load("assets");
        _atlasTexture = TextureAtlas.Build(gl, "assets/textures/blocks", srgb: false);
        ContentRegistry.BakeModels();
        _sheets = new SheetUniforms(gl, srgb: false);
        _flintId = ContentRegistry.RequireItem("flint").Id;

        _world = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/test-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/test-fragment.glsl"));
        _world.Use();
        _world.SetUniform("uTextureAtlas", 0);
        _sheets.Init(_world);
        _world.SetUniform("uShadowMap", 1);
        // The far cascade shares the dummy shadow texture on unit 1: same sampler type, so it
        // never lands on unit 0 beside the sampler2DArray atlas.
        _world.SetUniform("uShadowMapFar", 1);
        _world.SetUniform("uShadowMapFarNext", 1);
        _world.SetUniform("uReflectionMap", 2);
        _world.SetUniform("uSceneColor", 3);
        _world.SetUniform("uSceneDepth", 4);
        // An unset sampler2D defaults to unit 0, where the sampler2DArray atlas lives, and that
        // type clash fails the draw; unit 2 already holds a sampler2D. uCloudShadowStrength and
        // the uShore* values stay at their default 0, which keeps the cloud shadows and the shore waves off here.
        _world.SetUniform("uCloudShadowMap", 2);
        _world.SetUniform("uShoreMap", 2);
        _world.SetUniform("uShoreLevel", 2);
        _world.SetUniform("uOreSpecScale", SurfaceShadingConfig.OreSpecLinearScale);
        _world.SetUniform("uWetDarken", SurfaceShadingConfig.WetDarken);
        // The plain vertex path lights meshes from these per-draw uniforms (the game samples the
        // world through RenderManager.SetDrawUniforms). The debugger has no world, so it lights
        // everything like the old vertex defaults: full sun, no block light. Unset they would be 0,
        // i.e. night ambient.
        _world.SetUniform("uEntitySun", 1f);
        _world.SetUniform("uEntityBlock", 0f);
        _world.SetUniform("uEntityTint", 0);
        // The share of its lit color a body keeps (the magnifying glass dims chests with it): unset it is black
        _world.SetUniform("uLitShare", 1f);
        // The plain vertex path multiplies biome-tinted vertices (grass, leaves) by this per-draw
        // tint; unset it is black. The game writes the same white default in
        // RenderManager.InitWorldProgram.
        _world.SetUniform("uBiomeTint", Vector3.One);

        _locModel = _world.GetUniformLocation("uModel");
        _locMvp = _world.GetUniformLocation("uMVP");
        _locAlpha = _world.GetUniformLocation("uAlpha");
        _locAlphaCutoff = _world.GetUniformLocation("uAlphaCutoff");
        _locPointPos = _world.GetUniformArrayLocations("uPointPos", 8);
        _locPointColor = _world.GetUniformArrayLocations("uPointColor", 8);
        CreateDummyTextures();

        Rig = PlayerRig.FromBbmodel(BbmodelLoader.Load(RenderManager.PlayerModelPath));
        // Plain (not sRGB) textures: this renderer is not linear-lit, like its atlas
        _figures = new PlayerFigures(gl, Rig, srgb: false);
        _blockCubes = new BlockCubeCache(gl);
        _itemMeshes = new ItemMeshCache(gl, blockAtlas: _atlasTexture);
        _sliceTrail = new SliceTrailRenderer(gl, linearOutput: false);
        Ui = new UIRenderer(gl, _atlasTexture, _blockCubes, _itemMeshes, atlasIsSrgb: false);
        _trees = new TreeMeshes(gl);
        _machine = new MachineSceneRenderer(gl, this);
        _whips = new WhipPreviewRenderer(gl, this);
        _lavaLayer = ContentRegistry.RequireBlock("lava").Top;
    }

    public void Render(Matrix4x4 viewProj, Vector3 eyePos, float bodyYaw, float bodyPitch,
        PlayerModel player, ItemDisplayEditor editor, float time, Vector2D<int> size, bool firstPerson)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _gl.ClearColor(0.53f, 0.64f, 0.76f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.DepthMask(true);
        // The game's entity pass never culls; match it so no player face can vanish.
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        _world.Use();
        ApplyFrameUniforms(viewProj, eyePos, time, size);

        player.HoldingLantern = BlockType.ById[editor.SelectedId]?.Lantern == true;
        player.HoldingBow = editor.IsPureItem && ItemRegistry.TryGet(editor.SelectedId)?.Bow is not null;
        // First person is the game's framing: the head is not drawn and the body slides back so
        // the eye sits forward of the chest, which is also where the held item is anchored.
        var backOffset = firstPerson ? player.FirstPersonBack : 0f;
        BindWorldTextures();
        Figure.Drape(player, bodyPitch, ArmorLook.None);
        BindArray(0, Figure.Skin);
        var clearance = firstPerson
            ? NeckClearance.Shift(player, viewProj, eyePos, bodyYaw, bodyPitch, backOffset)
            : Vector3.Zero;
        foreach (var part in PlayerModel.BodyParts)
            DrawPart(part, viewProj, eyePos, bodyYaw, bodyPitch, player, backOffset, clearance);
        if (!firstPerson)
            foreach (var part in Figure.HeadParts)
                DrawPart(part, viewProj, eyePos, bodyYaw, bodyPitch, player, backOffset);

        DrawWrapStrip(viewProj, eyePos, bodyYaw, bodyPitch, player, backOffset);
        DrawHeldItem(viewProj, eyePos, bodyYaw, bodyPitch, player, editor, time, backOffset);
        DrawGlider(viewProj, eyePos, bodyYaw, bodyPitch, player, backOffset);
    }

    // The first registered glider or parachute over a body that holds one open (the glide and parachute modes), as the
    // game's glider pass draws it
    private void DrawGlider(Matrix4x4 viewProj, Vector3 eyePos, float bodyYaw, float bodyPitch, PlayerModel player,
        float backOffset)
    {
        if (!player.Glide.IsShown) return;
        var parachute = player.Glide.IsParachute;
        if (!_gliders.TryGetValue(parachute, out var glider))
        {
            var wing = ItemRegistry.All.OfType<GearItem>().Select(item => item.Info.Glide).FirstOrDefault(glide => glide?.Parachute == parachute);
            if (wing == null) return;
            var model = HeldModel.Load(wing.Model);
            // Plain (not sRGB) upload: this renderer is not linear-lit, like its atlas.
            _gliders[parachute] = glider = (PlayerRig.BuildTransformedMesh(_gl, model.Part, Matrix4x4.Identity),
                TextureLoader.Upload(_gl, model.TexturePixels, model.TextureWidth, model.TextureHeight));
        }
        BindArray(0, glider.Texture);
        Draw(glider.Mesh, player.GetGliderMatrix(eyePos, bodyYaw, backOffset, bodyPitch), viewProj);
    }

    /// <summary>
    /// Draws the previewed blade's slice trail additively over the scene <see cref="Render"/> just drew, at
    /// <paramref name="now"/> on the preview's own clock, with no distance fade, and leaves the world program
    /// bound again.
    /// </summary>
    public void RenderSliceTrail(SliceTrail trail, double now, Matrix4x4 viewProj, Vector3 cameraEye)
    {
        _sliceTrail.Render(trail, now, viewProj, cameraEye, 1000f, 2000f);
        _world.Use();
    }

    /// <summary>Draws the previewed whip's lash into the scene <see cref="Render"/> just drew.</summary>
    public void RenderLash(PlayerPreviewState state, Matrix4x4 viewProj, Vector3 cameraEye)
    {
        if (state.LashWhip is { } whip) _whips.Draw(state.Lash.Points, whip, cameraEye, viewProj);
    }

    /// <summary>
    /// Draws the entity <paramref name="state"/> previews, part by part, at the origin: each part
    /// from the state's <see cref="EntityPreviewState.PoseParts"/>, the flint in the hand when the
    /// rig has one, the item its entity file holds, and the hurt mode's hit-flash tint. Same frame setup as <see cref="Render"/>.
    /// </summary>
    public void RenderEntity(Matrix4x4 viewProj, Vector3 eyePos, EntityPreviewState state, float time,
        Vector2D<int> size)
    {
        BeginScene(viewProj, eyePos, time, size);
        if (state.Selected is not { } type) return;

        var preview = Preview(type, state.SelectedVariant);
        // The previewed mob's own pose on top of the clips (a goblin's lean, flinch, death fall and spawn pop,
        // a slime's squash) and where its feet are (a hopping slime travels).
        var feet = state.DrawOffset;
        var effect = state.BodyEffect();
        _world.SetUniform("uHitFlash", state.HitFlash);
        BindWorldTextures();
        BindArray(0, preview.Texture);
        state.PoseParts(preview.Skeleton, feet, preview.Pose);
        for (var i = 0; i < preview.Parts.Length; i++)
            Draw(preview.Parts[i], preview.Pose[i] * effect, viewProj);

        if (state.ShowsHeldStone && _itemMeshes.TryGet(_flintId, out var stone, out var stoneTex))
        {
            BindArray(0, stoneTex);
            var model = Matrix4x4.CreateScale(Goblin.HeldStoneScale)
                        * preview.Skeleton.HandAnchor(Goblin.HandPart, preview.Pose) * effect;
            Draw(stone, model, viewProj);
        }

        // The items the kind's entity file holds (the skeleton warrior's dagger, the chieftain's shield), as the
        // game's MobPasses draws them
        foreach (var item in type.Held)
        {
            if (!_itemMeshes.TryGetShape(item.ItemId, out var held, out var heldTex)) continue;
            BindArray(0, heldTex);
            Draw(held, item.Matrix(preview.Skeleton, preview.Pose) * effect, viewProj);
        }
        _world.SetUniform("uHitFlash", 0f);
    }

    /// <summary>
    /// Draws the TREES tab: <paramref name="state"/>'s ground plane and grown tree
    /// (<see cref="TreeMeshes"/>). Same frame setup as <see cref="RenderEntity"/>.
    /// </summary>
    public void RenderTree(Matrix4x4 viewProj, Vector3 eyePos, TreePreviewState state, float time,
        Vector2D<int> size)
    {
        BeginScene(viewProj, eyePos, time, size);
        if (state.Selected is null) return;

        BindWorldTextures();
        foreach (var mesh in _trees.Of(state))
            Draw(mesh, Matrix4x4.Identity, viewProj);
    }

    /// <summary>
    /// Draws the MACHINES section's shown block (<see cref="MachineSceneRenderer"/>), standing on the origin. Same frame setup
    /// as <see cref="RenderEntity"/>.
    /// </summary>
    internal void RenderMachine(Matrix4x4 viewProj, Vector3 eyePos, MachinePreviewState state, float time,
        Vector2D<int> size)
    {
        BeginScene(viewProj, eyePos, time, size);
        _machine.Draw(state, viewProj, eyePos);
    }

    /// <summary>
    /// Draws the STATUES tab: the plinth its block draws and the figure over it, posed, cracked and holding as the game's
    /// <c>StatuePasses</c> has it (<see cref="StatueLook"/>), standing on the origin and facing -z.
    /// </summary>
    internal void RenderStatue(Matrix4x4 viewProj, Vector3 eyePos, StatuePreviewState state, float time, Vector2D<int> size)
    {
        BeginScene(viewProj, eyePos, time, size);
        var statue = _statue ??= BuildStatue();
        if (_plinth?.Block != state.Block && BlockType.ById[state.Block].BakedModel is { } plinth)
        {
            _plinth?.Mesh.Dispose();
            _plinth = (state.Block, Primitives.CreateBlockModel(_gl, plinth.Quads, center: Vector3.Zero));
        }

        BindWorldTextures();
        if (_plinth is { } shown) Draw(shown.Mesh, Matrix4x4.CreateTranslation(-0.5f, 0f, -0.5f), viewProj);

        var look = state.LookAt(time);
        if (state.HeldId != 0 && !ItemRegistry.IsItem(state.HeldId) && _blockCubes.Get(state.HeldId) is { } cube)
            Draw(cube, look.HeldMatrix(cube.BoundsMin, cube.BoundsMax, float.MaxValue), viewProj);
        if (ItemRegistry.IsItem(state.HeldId) && _itemMeshes.TryGetShape(state.HeldId, out var item, out var texture))
        {
            BindArray(0, texture);
            Draw(item, look.HeldMatrix(item.BoundsMin, item.BoundsMax, float.MaxValue), viewProj);
        }

        BindArray(0, look.IsCracked ? _crackedStatue : statue.Texture);
        statue.Skeleton.Pose(look.Pose, look.Root, statue.Pose);
        for (var i = 0; i < statue.Parts.Length; i++) Draw(statue.Parts[i], statue.Pose[i], viewProj);
    }

    private EntityPreview BuildStatue()
    {
        var figure = StatueModel.Figure;
        var byName = PlayerRig.BuildMeshes(_gl, figure);
        var skeleton = new RigSkeleton(figure);
        var meshes = Array.ConvertAll(skeleton.Names, name => byName[name]);
        _crackedStatue = TextureLoader.Upload(_gl, StatueModel.CrackedSkin(figure), figure.TextureWidth, figure.TextureHeight);
        return new EntityPreview(skeleton, meshes, new Matrix4x4[meshes.Length],
            TextureLoader.Upload(_gl, figure.TexturePixels, figure.TextureWidth, figure.TextureHeight));
    }

    private void DisposeStatue()
    {
        _plinth?.Mesh.Dispose();
        if (_statue == null) return;
        foreach (var mesh in _statue.Parts) mesh.Dispose();
        _gl.DeleteTexture(_statue.Texture);
        _gl.DeleteTexture(_crackedStatue);
    }

    // The frame setup every section but ITEMS shares.
    private void BeginScene(Matrix4x4 viewProj, Vector3 eyePos, float time, Vector2D<int> size)
    {
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
        _gl.ClearColor(0.53f, 0.64f, 0.76f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Lequal);
        _gl.DepthMask(true);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);

        _world.Use();
        ApplyFrameUniforms(viewProj, eyePos, time, size);
    }

    // One preview per (entity, variant), built on first use and kept until Dispose.
    private EntityPreview Preview(EntityType type, int variant)
    {
        variant = Math.Clamp(variant, 0, type.Variants.Count - 1);
        var key = (type.Name, variant);
        if (_entityPreviews.TryGetValue(key, out var cached)) return cached;

        var rig = PlayerRig.FromBbmodel(type.Variants[variant]);
        var byName = PlayerRig.BuildMeshes(_gl, rig);
        var skeleton = new RigSkeleton(rig);
        var meshes = Array.ConvertAll(skeleton.Names, name => byName[name]);
        // Plain (not sRGB) upload: this renderer is not linear-lit, like its atlas.
        var texture = TextureLoader.Upload(_gl, rig.TexturePixels, rig.TextureWidth, rig.TextureHeight);

        var preview = new EntityPreview(skeleton, meshes, new Matrix4x4[meshes.Length], texture);
        _entityPreviews[key] = preview;
        return preview;
    }

    private void DrawHeldItem(Matrix4x4 viewProj, Vector3 eyePos, float bodyYaw, float bodyPitch,
        PlayerModel player, ItemDisplayEditor editor, float time, float backOffset)
    {
        // Both hands on a ledge or a glider hold nothing else, as in the game (PlayerPasses)
        if (!editor.HasSelection || player.HidesHeld) return;

        player.HoldingLantern = BlockType.ById[editor.SelectedId]?.Lantern == true;
        player.HoldingBow = editor.IsPureItem && ItemRegistry.TryGet(editor.SelectedId)?.Bow is not null;
        // The shield guard mode carries the selection in the left hand, as a shield is in the game
        var offhand = player.HoldingOffhand;
        var hand = offhand ? player.GetOffhandAnchorMatrix(eyePos, bodyYaw, backOffset, bodyPitch)
            : player.GetHandAnchorMatrix(eyePos, bodyYaw, backOffset, bodyPitch);

        if (editor.IsPureItem && ItemRegistry.TryGet(editor.SelectedId) is { } type)
        {
            var frame = type.FrameAt(time, Compass.HeadingFromYaw(bodyYaw));
            if (!_itemMeshes.TryGetShape(editor.SelectedId, out var mesh, out var texture, frame, inHand: true)) return;

            BindArray(0, texture);
            var swing = offhand ? Vector3.Zero : player.HeldItemRotationOffset;
            var sprite = HeldItemPose.SpriteSpace(player, type, offhand);
            var model = Mining.IsPickaxe(type)
                ? PickaxeMotion.Held(player, player.GetPartMatrix(offhand ? "ForearmL" : "ForearmR", eyePos,
                    bodyYaw, bodyPitch, backOffset), editor.DisplayMatrix(), bodyYaw, bodyPitch, offhand,
                    editor.ItemHeldScale, editor.ItemGrip)
                : sprite * RenderManager.PoseHeldItem(hand, editor.DisplayMatrix(swing), editor.ItemHeldScale, editor.ItemGrip);
            if (player.Eating.Weight > 0f && player.ArmsSwapped == offhand)
                model = player.Eating.Held(hand, editor.DisplayMatrix(swing), bodyPitch, offhand,
                    editor.ItemHeldScale, editor.ItemGrip);
            if (player.Wrap.Weight > 0f && player.ArmsSwapped == offhand)
                model = player.Wrap.Held(hand, editor.DisplayMatrix(swing), editor.ItemHeldScale, editor.ItemGrip);
            var guard = player.GuardRotationOffset(offhand);
            if (guard != Vector3.Zero)
                model = HeldItemPose.Turned(model, sprite * RenderManager.PoseHeldItem(hand, editor.DisplayMatrix(swing + guard),
                    editor.ItemHeldScale, editor.ItemGrip), hand, editor.ItemGrip,
                    HeldItemPose.GuardGrip(player, offhand, editor.ItemGrip));
            if (type.ThrowAligned)
                model = HeldItemPose.Aimed(model, hand, player.ThrowAimWeight(offhand: false),
                    Vector3Utils.FromYawPitch(bodyYaw, bodyPitch), editor.ItemHeldScale * editor.Scale, editor.ItemGrip);
            if (type.Bow is { } bow)
                model = HeldItemPose.BowMatrix(player, bow, model, hand, eyePos, bodyYaw, bodyPitch, backOffset, offhand);
            // A crucible is carried level and tipped by its pour, as the game draws it (no stream without a world)
            if (!offhand && type is CrucibleItem)
                model = PourPose.Tipped(model, player.PourTarget, player.Pour.Tip(), out _, type.HangsInHand);
            // A bucket hangs from the fist by its bail, whatever its display says
            if (type.HangsInHand)
                model = HeldItemPose.SpriteMatrix(player, type, eyePos, bodyYaw, bodyPitch, backOffset, offhand);
            // The open book lies on the hand before the reader, as the game draws it (its page ink needs a world)
            if (HeldBook.IsAny(type))
                model = BookPose.MeshMatrix(player.Book.Frame(eyePos, bodyYaw, bodyPitch));
            if (player.BlossomOpen > 0f && type.HeldModel is { Petals.Count: > 0 } flower)
            {
                // A staff's blossom opens in the cast and channel modes, as in the game
                var (stem, petals) = _itemMeshes.Blossom(type.Id, flower);
                Draw(stem, model, viewProj);
                for (var i = 0; i < petals.Length; i++)
                    Draw(petals[i], flower.Petals[i].Opened(player.BlossomOpen) * model, viewProj);
            }
            else
            {
                Draw(mesh, model, viewProj);
            }
            if (type.Bow is { } strung)
                DrawBowString(viewProj, eyePos, bodyYaw, bodyPitch, player, strung, model, backOffset);
            if (type.Rod is { } rod)
                DrawRodLine(viewProj, rod, model, Vector3Utils.FromYawPitch(bodyYaw, 0f));
            return;
        }

        if (_blockCubes.Get(editor.SelectedId) is not { } cube || BlockType.ById[editor.SelectedId] is not { } block) return;
        BindWorldTextures();
        var blockModel = player.HoldingLantern ? HeldItemPose.LanternMatrix(hand, bodyYaw, editor.BlockHeldScale)
            : RenderManager.PoseHeldItem(hand, Matrix4x4.Identity,
                editor.BlockHeldScale * HeldItemPose.BlockSizeFactor(block), editor.BlockGrip);
        Draw(cube, blockModel, viewProj);
    }

    // The strip a wound bandage leaves on the forearm and its loose end, as the game's player pass draws them
    private void DrawWrapStrip(Matrix4x4 viewProj, Vector3 eyePos, float bodyYaw, float bodyPitch, PlayerModel player,
        float backOffset)
    {
        Span<WrapStrip.Plate> pieces = stackalloc WrapStrip.Plate[WrapStrip.MaxPieces];
        var count = WrapStrip.Pieces(player, armored: false, eyePos, bodyYaw, bodyPitch, backOffset, pieces);
        if (count == 0) return;
        if (_whiteTex == 0) _whiteTex = TextureLoader.Upload(_gl, [255, 255, 255, 255], 1, 1, srgb: true);
        BindArray(0, _whiteTex);
        var shades = WrapPalette.Of(player.Wrap.ItemId);
        for (var i = 0; i < count; i++)
        {
            var color = shades[pieces[i].Shade];
            if (!_wrapPlates.TryGetValue(color, out var mesh))
                mesh = _wrapPlates[color] = Primitives.CreateCube(_gl, 1f, color);
            Draw(mesh, pieces[i].Model, viewProj, player.Wrap.Opacity);
        }
    }

    // The held bow's string and, while it is drawn, the nocked arrow, as the game's player pass draws them
    private void DrawBowString(Matrix4x4 viewProj, Vector3 eyePos, float bodyYaw, float bodyPitch, PlayerModel player,
        BowProfile bow, in Matrix4x4 sprite, float backOffset)
    {
        var drawHand = player.GetHandAnchorMatrix(eyePos, bodyYaw, backOffset, bodyPitch);
        var (top, nock, bottom) = BowString.Points(bow, sprite, drawHand.Translation, player.Bow.DrawWeight());
        var thickness = BowString.Thickness(bow, sprite);
        if (_whiteTex == 0) _whiteTex = TextureLoader.Upload(_gl, [255, 255, 255, 255], 1, 1, srgb: true);
        _stringRod ??= Primitives.CreateCube(_gl, 1f, bow.StringColor);
        BindArray(0, _whiteTex);
        Draw(_stringRod, BowString.Segment(top, nock, thickness), viewProj);
        Draw(_stringRod, BowString.Segment(nock, bottom, thickness), viewProj);

        if (!player.BowCharge.HasValue || ItemRegistry.TryGet(bow.AmmoId) is not { } ammo
            || !_itemMeshes.TryGetShape(ammo.Id, out var mesh, out var texture, 0)) return;
        BindArray(0, texture);
        var aim = Vector3Utils.FromYawPitch(bodyYaw, bodyPitch);
        var rest = BowString.ArrowRest(bow, sprite);
        for (var i = 0; i < bow.Arrows; i++)
        {
            var beside = BowString.NockedOffset(bow, i, aim);
            Draw(mesh, BowString.NockedArrow(nock + beside, rest + beside, aim, ammo.Id, seated: bow.Fork), viewProj);
        }
    }

    // The held rod's line dangling from its tip with the hook and RodBait on it, as the game's player pass draws it
    private void DrawRodLine(Matrix4x4 viewProj, RodProfile rod, in Matrix4x4 sprite, Vector3 facing)
    {
        var tip = FishingLine.Tip(rod, sprite);
        var end = FishingLine.Dangle(tip);
        Span<Vector3> points = stackalloc Vector3[FishingLine.Segments + 1];
        FishingLine.Points(tip, end, FishingLine.Sag(tip, end, taut: false), points);
        var thickness = FishingLine.Thickness(rod, sprite);
        if (_whiteTex == 0) _whiteTex = TextureLoader.Upload(_gl, [255, 255, 255, 255], 1, 1, srgb: true);
        _lineRod ??= Primitives.CreateCube(_gl, 1f, rod.LineColor);
        _hookRod ??= Primitives.CreateCube(_gl, 1f, new Rgba(96, 100, 108));
        BindArray(0, _whiteTex);
        for (var i = 0; i < FishingLine.Segments; i++)
            Draw(_lineRod, BowString.Segment(points[i], points[i + 1], thickness), viewProj);
        var (shank, bend) = FishingLine.Hook(end, facing);
        Draw(_hookRod, shank, viewProj);
        Draw(_hookRod, bend, viewProj);
        if (RodBait == 0 || !_itemMeshes.TryGetShape(RodBait, out var mesh, out var texture, 0)) return;
        BindArray(0, texture);
        Draw(mesh, FishingLine.Bait(end, facing), viewProj);
    }

    private void DrawPart(string part, in Matrix4x4 viewProj, Vector3 eyePos, float yaw, float pitch,
        PlayerModel player, float backOffset, Vector3 clearance = default)
    {
        var model = NeckClearance.Apply(part, player.GetPartMatrix(part, eyePos, yaw, pitch, backOffset), clearance);
        if (_figures.BodyOf(Figure, part, ArmorLook.None) is { } body) Draw(body, model, viewProj);
        _world.SetUniform(_locAlphaCutoff, PlayerFigure.HoleAlpha);
        foreach (var layer in Figure.Layers)
        {
            if (!layer.Meshes.Parts.TryGetValue(part, out var mesh)) continue;
            BindArray(0, layer.Texture);
            Draw(mesh, model, viewProj);
            BindArray(0, Figure.Skin);
        }
        _world.SetUniform(_locAlphaCutoff, AlphaCutoff);
    }

    // The default character: the studio loads no settings, so its captures look the same on every machine
    private PlayerFigure Figure => _figures.Of(PlayerFigures.Local, GameSettings.Look);

    /// <summary>Draws a mesh with the world program and whatever texture is bound.</summary>
    internal void Draw(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj, float alpha = 1f)
    {
        _world.SetUniform(_locModel, model);
        _world.SetUniform(_locMvp, model * viewProj);
        _world.SetUniform(_locAlpha, alpha);
        mesh.Render();
    }

    /// <summary>Draws a mesh with its see-through texels blended over what is already drawn, writing no depth.</summary>
    internal void DrawBlended(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj)
    {
        _gl.DepthMask(false);
        _world.SetUniform(_locAlphaCutoff, 0f);
        Draw(mesh, model, viewProj);
        _world.SetUniform(_locAlphaCutoff, AlphaCutoff);
        _gl.DepthMask(true);
    }

    /// <summary>Draws a mesh that is its own light (an ember bed): full block light over the daylight.</summary>
    internal void DrawSelfLit(Mesh mesh, in Matrix4x4 model, in Matrix4x4 viewProj, float alpha)
    {
        _world.SetUniform("uEntityBlock", 1f);
        Draw(mesh, model, viewProj, alpha);
        _world.SetUniform("uEntityBlock", 0f);
    }

    /// <summary>Draws an item's world shape, leaving the world's own textures bound.</summary>
    internal void DrawItem(ushort itemId, in Matrix4x4 model, in Matrix4x4 viewProj)
    {
        if (!_itemMeshes.TryGetShape(itemId, out var mesh, out var texture)) return;
        BindArray(0, texture);
        Draw(mesh, model, viewProj);
        BindWorldTextures();
    }

    /// <summary>Binds the world program and textures again after a draw with another program.</summary>
    internal void ResumeWorld()
    {
        _world.Use();
        BindWorldTextures();
    }

    private void ApplyFrameUniforms(Matrix4x4 viewProj, Vector3 eyePos, float time, Vector2D<int> size)
    {
        _world.SetUniform("uTime", time);
        _world.SetUniform("uSunDir", SunDirection);
        _world.SetUniform("uSunColor", SunColor);
        _world.SetUniform("uSunIntensity", 1.2f);
        _world.SetUniform("uAmbient", Ambient);
        _world.SetUniform("uGroundAmbient", RenderManager.GroundAmbientOf(Ambient));
        _world.SetUniformArray3(_world.GetUniformArrayLocations("uBlockLightPalette", BlockLightPalette.MaxSlots),
            BlockLightPalette.Linear);
        _world.SetUniform("uTorchIntensity", 1.2f);
        _world.SetUniform("uFogColor", FogColor);
        _world.SetUniform("uFogNear", 200f);
        _world.SetUniform("uFogFar", 1800f);
        _world.SetUniform("uCameraPos", eyePos);
        _world.SetUniform("uNumPointLights", 0);
        _world.SetUniformArray3(_locPointPos, NoPoints);
        _world.SetUniformArray3(_locPointColor, NoPoints);
        _world.SetUniform("uSwayStrength", 0f);
        _world.SetUniform("uWind", new Vector2(1f, 0f));
        _world.SetUniform("uWindOffset", Vector2.Zero);
        _world.SetUniform("uLightViewProj", Matrix4x4.Identity);
        _world.SetUniform("uShadowStrength", 0f);
        _world.SetUniform("uShadowStrengthDry", 0f);
        _world.SetUniform("uShadowTexel", 1f / LightingConfig.ShadowMapSize);
        _world.SetUniform("uShadowWorldTexel",
            2f * LightingConfig.ShadowRadiusBlocks / LightingConfig.ShadowMapSize);
        // Harmless placeholders: uShadowStrength is 0 here, so SampleShadow never reads them.
        _world.SetUniform("uLightViewProjFar", Matrix4x4.Identity);
        _world.SetUniform("uLightViewProjFarNext", Matrix4x4.Identity);
        _world.SetUniform("uShadowWorldTexelFar",
            2f * LightingConfig.FarShadowRadiusBlocks / LightingConfig.FarShadowMapSize);
        _world.SetUniform("uShadowBiasScaleFar", 1f / (8f * LightingConfig.FarShadowRadiusBlocks));
        _world.SetUniform("uShadowSoftness", LightingConfig.ShadowSoftnessTexels);
        _world.SetUniform("uShadowNormalOffset", LightingConfig.ShadowNormalOffsetTexels);
        _world.SetUniform("uClipY", -1e9f);
        _world.SetUniform("uInvViewport", new Vector2(1f / Math.Max(1, size.X), 1f / Math.Max(1, size.Y)));
        _world.SetUniform("uInvViewProj", Matrix4x4.Invert(viewProj, out var inv) ? inv : Matrix4x4.Identity);
        _world.SetUniform("uUnderwater", 0f);
        _world.SetUniform("uReflValid", 0f);
        _world.SetUniform("uReflViewProj", Matrix4x4.Identity);
        _world.SetUniform("uFlash", 0f);
        _world.SetUniform("uHitFlash", 0f);
        _world.SetUniform(_locAlphaCutoff, AlphaCutoff);
        _world.SetUniform("uLodLeafColor", new Vector3(0.17f, 0.29f, 0.07f));
        _world.SetUniform("uLavaLayer", _lavaLayer);
    }

    internal void BindWorldTextures()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + 1);
        _gl.BindTexture(TextureTarget.Texture2D, _dummyShadow);
        for (var unit = 2; unit <= 4; unit++)
        {
            _gl.ActiveTexture(TextureUnit.Texture0 + unit);
            _gl.BindTexture(TextureTarget.Texture2D, _dummyColor);
        }
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _atlasTexture);
    }

    internal void BindArray(int unit, uint texture)
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, texture);
    }

    private unsafe void CreateDummyTextures()
    {
        _dummyColor = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _dummyColor);
        fixed (byte* white = new byte[] { 255, 255, 255, 255 })
        {
            _gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.Rgba8, 1, 1, 0,
                PixelFormat.Rgba, PixelType.UnsignedByte, white);
        }
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);

        // uShadowStrength is always 0 here, but the sampler has to be complete for the draw.
        _dummyShadow = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, _dummyShadow);
        _gl.TexImage2D(TextureTarget.Texture2D, 0, (int)InternalFormat.DepthComponent24, 1, 1, 0,
            PixelFormat.DepthComponent, PixelType.Float, null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToBorder);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToBorder);
        Span<float> border = [1f, 1f, 1f, 1f];
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureBorderColor, border);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareMode,
            (int)GLEnum.CompareRefToTexture);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureCompareFunc, (int)GLEnum.Lequal);
        _gl.BindTexture(TextureTarget.Texture2D, 0);
    }

    public void Dispose()
    {
        Ui.Dispose();
        _itemMeshes.Dispose();
        _blockCubes.Dispose();
        _sliceTrail.Dispose();
        _stringRod?.Dispose();
        _lineRod?.Dispose();
        _hookRod?.Dispose();
        foreach (var (gliderMesh, gliderTexture) in _gliders.Values)
        {
            gliderMesh.Dispose();
            _gl.DeleteTexture(gliderTexture);
        }
        foreach (var plate in _wrapPlates.Values) plate.Dispose();
        if (_whiteTex != 0) _gl.DeleteTexture(_whiteTex);
        _figures.Dispose();
        foreach (var preview in _entityPreviews.Values)
        {
            foreach (var mesh in preview.Parts) mesh.Dispose();
            _gl.DeleteTexture(preview.Texture);
        }
        _entityPreviews.Clear();
        _trees.Dispose();
        _machine.Dispose();
        _whips.Dispose();
        DisposeStatue();
        _world.Dispose();
        _sheets.Dispose();
        _gl.DeleteTexture(_dummyColor);
        _gl.DeleteTexture(_dummyShadow);
        GC.SuppressFinalize(this);
    }
}
