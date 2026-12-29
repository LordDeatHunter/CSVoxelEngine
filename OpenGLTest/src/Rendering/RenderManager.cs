using System;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using System.Numerics;
using Silk.NET.Maths;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;
using VoxelEngine.Graphics.Vulkan;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Footprints;
using VoxelEngine.Particles.LavaStirs;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Magic.Beams;
using VoxelEngine.Particles.Telegraphs;
using VoxelEngine.Player;
using VoxelEngine.Rendering.Actors;
using VoxelEngine.Rendering.Atmosphere;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Rendering.Overlays;
using VoxelEngine.Rendering.Overlays.Book;
using VoxelEngine.Rendering.ScreenSpace;
using VoxelEngine.Rendering.Shores;
using VoxelEngine.Settings;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering;

/// <summary>
/// The composition root of the frame's GL state. It creates every GL resource the world and the UI
/// draw with and frees it again, each in one fixed order (<see cref="LoadResources"/>,
/// <see cref="Dispose"/>); owns the world programs with their one-time
/// (<see cref="InitWorldProgram"/>) and per-frame (<see cref="ApplyFrameUniforms"/>,
/// <see cref="SetDrawUniforms"/>) uniforms and the shared resources: the atlases, the block and
/// item caches, the chunk and LOD geometry pools, the chunk draw batch, the shadow cascades and
/// the sky and particle renderers. The passes that draw with them are the components it builds,
/// exposed as internal properties (<see cref="Terrain"/>, <see cref="Lighting"/>, ...) and called
/// directly by <see cref="WorldRenderer"/> and Program. It also carries the static facade DevStudio
/// and the tests read. Render thread only.
/// </summary>
public class RenderManager : IDisposable
{
    public readonly GL gl;
    private Shader worldShader;
    private Shader selectionShader;
    private Shader breakShader;
    private Shader shadowShader;
    private Shader sunShader;
    private Shader moonShader;

    // The pooled chunk-draw variants of the two world programs: the same GLSL sources compiled
    // a second time with #define CHUNK_DRAW, so their vertex stage reads its per-draw origin and
    // fade alpha out of the ChunkInfo SSBO at uDrawBase + gl_DrawID instead of uModel/uMVP/uAlpha.
    // Every chunk pass runs through these; entities, LOD, drops, TNT and block pops keep the
    // plain programs and SetDrawUniforms.
    private const string ChunkDrawDefines = "#define CHUNK_DRAW";
    // The opaque chunk, LOD and mirror passes' variant: no fluid quad is ever in their meshes (FluidEmitter and the LOD
    // water sheets go to the translucent lists), so the fragment stage compiles without the water shading.
    private const string OpaqueChunkDefines = ChunkDrawDefines + "\n#define OPAQUE_ONLY";

    /// <summary>SSBO binding of the tile-material table. Binding 0 is ChunkDrawBatch's ChunkInfo.</summary>
    private const int MaterialSsboBinding = 1;

    /// <summary>Texture unit of <see cref="materialAtlas"/>. Units 0-4 are the world shader's
    /// existing samplers and 5 is the rays upsample's transient bind.</summary>
    private const int MaterialUnit = 6;

    /// <summary>Texture unit of the far shadow cascade's depth map. Units 0-4 are the tracked world
    /// set, 5 is the underwater-rays detour and 6 the material atlas; 7 is untracked like 6, so
    /// <see cref="TextureUnits.BindLazy"/> always rebinds it.</summary>
    internal const int FarShadowUnit = 7;

    /// <summary>Texture unit of the cloud-shadow coverage map (<see cref="CloudShadowTexture"/>).
    /// Units 0-4 are the tracked world set, 5 the underwater-rays detour, 6 the material atlas and
    /// 7 the far cascade. Unit 8 is bound ONCE in <see cref="LoadResources"/> and nothing else ever
    /// binds it, so <see cref="BindWorldTextures"/> does not rebind it; any future pass that binds a
    /// texture here must restore it or the cloud shadow silently samples the wrong texture.</summary>
    internal const int CloudShadowUnit = 8;

    /// <summary>Transient unit the display-space mixes read the target they draw into from: the
    /// selection face highlight (<see cref="SelectionPasses.RenderBlockSelection"/>) and the cloud layer
    /// (<see cref="SkyPasses.RenderClouds"/> and the mirror's clouds); bound only around those draws and
    /// unbound again.</summary>
    internal const int SceneReadUnit = 9;

    /// <summary>Texture units of the opaque pass's occlusion cull (<see cref="ChunkOcclusionCuller"/>):
    /// the scene depth while its pyramid is built (unbound again straight after) and the pyramid itself.
    /// Nothing else binds them.</summary>
    internal const int HizDepthUnit = 10, HizPyramidUnit = 11;

    /// <summary>Texture unit of the block atlas's emissive masks (<see cref="emissiveAtlas"/>), bound ONCE in
    /// <see cref="LoadResources"/> like the cloud-shadow map; nothing else binds it.</summary>
    private const int EmissiveAtlasUnit = 12;

    /// <summary>Texture unit of the per-draw emissive mask (an item sprite's or an entity skin's), bound by
    /// <see cref="SetDrawUniforms"/> when the draw's unit-0 texture has one (<see cref="EmissiveTextures"/>).</summary>
    private const int EmissiveMaskUnit = 13;

    /// <summary>Texture unit of the spritesheets' array (<see cref="_sheetAtlas"/>), bound ONCE in
    /// <see cref="LoadResources"/> like the emissive masks; nothing else binds it.</summary>
    private const int SheetAtlasUnit = 14;
    private uint _sheetAtlas;
    private ChunkWorldProgram _opaqueChunks;
    private ChunkWorldProgram _translucentChunks;
    private Shader chunkShadowShader;

    /// <summary>The shared vertex/index buffers every chunk's opaque mesh lives in.</summary>
    public ChunkGeometryPool OpaqueChunkGeometry { get; private set; }

    /// <summary>The shared vertex/index buffers every chunk's translucent (water/glass) mesh lives in.</summary>
    public ChunkGeometryPool TranslucentChunkGeometry { get; private set; }

    /// <summary>
    /// The shared vertex/index buffers every LOD region lives in — both a region's terrain shell
    /// AND its sea sheet. One pool covers both because a region's two meshes are born from one
    /// <c>LodMeshData</c> and freed together in one <c>LodRegion.Dispose</c>, so their lifetimes
    /// never diverge; the chunk pools' opaque/translucent split exists for a sizing reason
    /// (1024 MB vs 64 MB), not a correctness one, and does not transfer. See
    /// <see cref="ChunkGeometryPool.LodInitialUnits"/> for the sizing derivation.
    /// </summary>
    public ChunkGeometryPool LodGeometry { get; private set; }

    // The persistent-mapped indirect-command ring + ChunkInfo SSBO the chunk passes fill and
    // draw with one MultiDrawElementsIndirect each.
    private ChunkDrawBatch _chunkDraws;
    /// <summary>The instance records of the instanced entity draws (<see cref="EntityInstanceBatch"/>), rotating with
    /// <see cref="ChunkDraws"/>.</summary>
    internal EntityInstanceRing EntityInstances { get; private set; }
    private UIRenderer ui;
    private BlockCubeCache blockCubes;
    private ItemMeshCache itemMeshes;

    // The dev-studio and test facade over the passes' statics: DevStudio loads the same
    // player model and poses its preview with the same held-item numbers, and the tests place the
    // fire light with the same offset.
    /// <summary>Re-exports <see cref="PlayerPasses.PlayerModelPath"/> for DevStudio.</summary>
    public const string PlayerModelPath = PlayerPasses.PlayerModelPath;
    /// <summary>Re-exports <see cref="HeldItemPose.HeldItemScale"/> for DevStudio and its tests.</summary>
    public const float HeldItemScale = HeldItemPose.HeldItemScale;
    /// <summary>Re-exports <see cref="HeldItemPose.HeldItemGrip"/> for DevStudio and its tests.</summary>
    public static Vector3 HeldItemGrip => HeldItemPose.HeldItemGrip;
    /// <summary>Re-exports <see cref="HeldItemPose.HeldBlockScale"/> for DevStudio and its tests.</summary>
    public const float HeldBlockScale = HeldItemPose.HeldBlockScale;
    /// <summary>Re-exports <see cref="HeldItemPose.HeldBlockGrip"/> for DevStudio and its tests.</summary>
    public static Vector3 HeldBlockGrip => HeldItemPose.HeldBlockGrip;
    /// <summary>Re-exports <see cref="HeldItemPose.Pose"/> for DevStudio, whose preview
    /// poses the held item exactly as the game draws it.</summary>
    public static Matrix4x4 PoseHeldItem(Matrix4x4 hand, Matrix4x4 displayTransform, float scale,
        Vector3 grip) => HeldItemPose.Pose(hand, displayTransform, scale, grip);
    /// <summary>Re-exports <see cref="FrameLighting.FireLightOffset"/>, where a fire cell's warm point
    /// light sits inside it, for the tests.</summary>
    public static Vector3 FireLightOffset => FrameLighting.FireLightOffset;

    private uint textureAtlas;
    /// <summary>Index-parallel to <see cref="textureAtlas"/>: per-tile normal + metallic mask.</summary>
    private uint materialAtlas;
    /// <summary>Index-parallel to <see cref="textureAtlas"/>: per-tile emissive mask (red channel).</summary>
    private uint emissiveAtlas;
    // The emissive source the plain world program was last told (uEmissiveMode), and the mask bound
    // for it, so SetDrawUniforms only writes them when a draw changes them
    private int _drawEmissiveMode = -1;
    // The per-draw scalars the plain world program was last told, for the same reason: consecutive entity draws mostly
    // repeat them (one alpha a pass, one light per body), so only a change costs a glUniform call
    private float _drawAlpha = float.NaN;
    private float _drawSun = float.NaN;
    private float _drawBlock = float.NaN;
    private int _drawTint = -1;
    // The per-body look (hit flash, status tint, champion aura) the plain program was last told: nearly every body
    // draws with none, so a crowd of plain mobs costs no glUniform call for it
    private float _drawHitFlash = float.NaN;
    private Vector4 _drawStatusTint = new(float.NaN);
    private Vector4 _drawChampionAura = new(float.NaN);
    // The magnifying glass's look (uGold, uLitShare) the plain program was last told; only the chests set it
    private Vector4 _drawGold = new(float.NaN);
    private float _drawLitShare = float.NaN;
    // A 1x1 white mask: what a self-lit draw (EntityLightSample.Glows) glows through
    private uint _whiteMask;
    private uint _drawEmissiveMask;
    private int _locEmissiveMode;
    private int _locEmissiveStrength;
    private int _locInstanced;
    /// <summary>Per-tile (metallic, roughness, normalStrength) for the world shader, at
    /// <see cref="MaterialSsboBinding"/>. Zero while no tile is reflective.</summary>
    private uint materialSsbo;

    // The sun disc: one shared unit quad plus its sprite, oriented around the sky's sun direction
    // (FrameLighting.SkySunDir) every frame by SkyPasses.RenderSun, faded by FrameLighting.SunVisibility.
    private uint _sunTexture;
    private Mesh _sunQuad;

    // The moon disc (SkyPasses.RenderMoon): the sun's quad again, opposite the sun, with its own
    // sprite and the phase (MoonPhase) shaded over it; FrameLighting.MoonVisibility fades it.
    private uint _moonTexture;

    private uint _breakProgressTexture;

    // The cloud layer as one static, stitched mesh (see CloudRenderer), drawn translucent
    // after the water pass. Null until LoadResources builds it.
    private CloudRenderer? _clouds;

    // The cloud layer's baked coverage, sampled by the world shader's CloudShadow on unit 8.
    // Null until LoadResources builds it.
    private CloudShadowTexture? _cloudShadow;

    // The sky dome, one full-screen pass drawn before the sun disc (SkyPasses.RenderSky). Null
    // until LoadResources builds it; the clear color stands in for it until then.
    private SkyRenderer? _skyDome;

    // Damage reddening: one full-screen radial-gradient pass, drawn first inside the UI pass.
    // Null until LoadResources builds it.
    private DamageVignetteRenderer? _vignette;

    // Falling leaves: one dynamic billboard batch drawn in the entity pass, after the
    // cubes. Null until LoadResources builds it.
    private LeafParticleRenderer? _leaves;
    private FireParticleRenderer? _fire;
    private Overlays.BlockFireRenderer? _blockFire;
    private BubbleParticleRenderer? _bubbles;
    private Particles.LavaBubbles.LavaBubbleRenderer? _lavaBubbles;
    private FootprintRenderer? _footprints;
    private SliceTrailRenderer? _sliceTrails;
    private GroundMarkRenderer? _groundMarks;
    private SpellBeamRenderer? _spellBeams;
    private Effects.Tower.TowerBeamRenderer? _towerBeams;
    private Magic.Sprites.SpellSpriteRenderer? _spellSprites;
    private Magic.Sprites.SpellSpriteRenderer? _spriteParticles;

    // Entity healthbars: one five-heart billboard row above every live slime.
    // Null until LoadResources builds it.
    private EntityHealthbarRenderer? _healthbars;
    private DamageNumberRenderer? _damageNumbers;
    private NameTagRenderer? _nameTags;
    private SignTextRenderer? _signTexts;
    private PedestalPlateRenderer? _pedestalPlates;
    private DummySignRenderer? _dummySigns;
    private NoticePipRenderer? _noticePips;

    // Directional sun shadows: ShadowPass.RenderShadows fills _nearShadow's depth texture (a
    // depth-only FBO attachment, sampled as a comparison sampler on unit 1) through its ViewProj,
    // and every world draw hands both to test-fragment.glsl's SampleShadow. The cascade also
    // carries its own texel-stepped box center (ShadowCascade.StepCenter) from frame to frame.
    private readonly ShadowCascade _nearShadow =
        new(LightingConfig.ShadowRadiusBlocks, LightingConfig.ShadowMapSize);

    // The coarse far cascade (unit 7): chunk and LOD casters only, sampled by SampleShadow where the
    // near box fades out. Its own ShadowCascade, so it steps its own center on its own texel lattice.
    // The map is cached: FrameLighting re-renders it only when FarShadowReuse asks, and its ViewProj
    // is always the matrix the map holds, so the uLightViewProjFar upload samples it correctly.
    private readonly ShadowCascade _farShadow =
        new(LightingConfig.FarShadowRadiusBlocks, LightingConfig.FarShadowMapSize);

    // The sea surface the reflection mirrors across (a source cell's top), and the
    // per-frame clip that keeps below-plane geometry out of the reflection texture.
    // _clipY rides ApplyFrameUniforms into uClipY; -1e9 disables the discard.
    internal const float WaterPlaneY = WorldGenerationConfig.SeaLevel + FluidState.SourceHeight;
    private float _clipY = -1e9f;

    // The voxel block-light colors by palette slot, already linear: copied once from
    // BlockLightPalette in LoadResources, after ContentRegistry.Load has settled it
    private Vector3[] _blockLightPalette = [];
    private const float TorchIntensity = 1.2f;
    // Average opaque color of the leaves tile, uploaded as uLodLeafColor: far LOD crowns
    // sample the cutout leaf texture stretched over whole cells, so their transparent texels
    // fall back to this instead of discarding to sky.
    private Vector3 _lodLeafColor = new(0.17f, 0.29f, 0.07f);

    /// <summary>
    /// Where entity draws read their world light (<see cref="EntityLight.Sample"/>). Set per world,
    /// once that World exists, and cleared by <see cref="ForgetWorld"/> when it is torn down; null
    /// lights every draw at <see cref="EntityLightSample.Default"/>.
    /// </summary>
    public ChunkManager? LightSource { get; set; }

    /// <summary>
    /// Drops every reference this renderer and its passes hold into the current world: the light
    /// source, the per-frame chunk and region draw lists (<see cref="TerrainPasses.ForgetWorld"/>),
    /// the mirror's entity lists and the mirror itself, marked invalid so the next world renders a
    /// fresh one instead of reusing the old image (<see cref="ReflectionPass.ForgetWorld"/>), and the
    /// eased eye state (<see cref="FrameLighting.ForgetWorld"/>).
    /// Called by <c>World.SaveAndDispose</c> after the world freed its slices. The geometry pools,
    /// programs, caches and the <see cref="ChunkDrawBatch"/> stay alive for the next world, so a
    /// frame rendered before that world exists draws nothing stale. The logged unit counts are
    /// the leak check: after a clean teardown every pool reads 0. Render thread only.
    /// </summary>
    public void ForgetWorld()
    {
        LightSource = null;
        Terrain.ForgetWorld();
        Reflection.ForgetWorld();
        Lighting.ForgetWorld();
        EntOaks.ForgetWorld();

        Log.WriteLine($"World released: geometry in use opaque {OpaqueChunkGeometry.UsedUnits}, " +
                      $"translucent {TranslucentChunkGeometry.UsedUnits}, lod {LodGeometry.UsedUnits} units");
    }

    // The eye's depth below its own water surface (Camera.EyeWaterSurfaceY), read in BeginFrame for
    // the deep-water darkness (DeepWaterFog); 0 while the eye is dry or in lava
    private float _eyeWaterDepth;
    // That surface's world Y (sticky, so the fade out of the water keeps its plane)
    private float _eyeSurfaceY;

    // Hemispheric ambient: the sRGB-authored tint the sky ambient is multiplied by for a face
    // looking straight down (warmer and darker than the sky - light bounced off the ground).
    // Kept mild: ambient is all a shaded face gets, so a deep tint (0.62, 0.52, 0.42) turned
    // canopy undersides, overhangs and trunks murky next to the flat-ambient 28198cc look.
    private static readonly Vector3 GroundBounceTint = new(0.86f, 0.82f, 0.76f);
    private static readonly Vector3 GroundBounceTintLinear = ColorSpace.SrgbToLinear(GroundBounceTint);

    /// <summary>
    /// The ambient color a downward face sees, derived from the final sky ambient so the
    /// underwater and lava tints carry over to the ground bounce.
    /// </summary>
    public static Vector3 GroundAmbientOf(Vector3 skyAmbient) => skyAmbient * GroundBounceTintLinear;

    // World-shader uniform locations, resolved once in LoadResources. The first four are the
    // only uniforms a world draw still touches, so the per-draw cost is three (four for TNT,
    // five for a flashing slime) glUniform calls with no dictionary lookup in between; the arrays feed ApplyFrameUniforms.
    private int _locModel;
    private int _locMvp;
    private int _locAlpha;
    // uBiomeTint: the per-draw tint of a debris cube of a biome-tinted block.
    private int _locBiomeTint;
    private int _locEntitySun;
    private int _locEntityBlock;
    private int _locEntityTint;
    private int _locFlash;
    private int _locHitFlash;
    private int _locStatusTint;
    private int _locChampionAura;
    private int _locGold;
    private int _locLitShare;
    private int _locAlphaCutoff;
    private int[] _locPointPos = [];
    private int[] _locPointColor = [];
    private int[] _locBlockLightPalette = [];


    // The pass components this renderer builds and owns; WorldRenderer, Program and the other
    // passes call them directly.
    /// <summary>The per-pass GPU timer ring every render pass brackets itself with.</summary>
    internal GpuPassTimer GpuTimer { get; }

    // The Render Scale option's size pick, which the GPU timer feeds (BeginFrame applies it)
    private readonly RenderScaler _scaler = new();

    /// <summary>The one texture-unit binder every pass binds through; its
    /// <see cref="TextureUnitCache"/> must stay the only one.</summary>
    internal TextureUnits Units { get; }

    /// <summary>The viewport size and the render targets sized to it: the HDR scene target every
    /// world pass draws into, the water pass's scene copies and the half-res rays target.</summary>
    internal RenderTargets Targets { get; }

    /// <summary>The frame's light, sky, fog and eye state, computed once a frame by
    /// <see cref="FrameLighting.SetLighting"/> and read live by every pass.</summary>
    internal FrameLighting Lighting { get; }

    /// <summary>The sky passes: the dome, the sun and moon discs and the cloud layer.</summary>
    internal SkyPasses Sky { get; }

    /// <summary>The full-screen passes over the HDR scene: the tonemap resolve, the contact AO,
    /// the underwater sun shafts and the godrays.</summary>
    internal ScreenPasses Screen { get; private set; }

    /// <summary>The billboard draws of the entity pass: the mob healthbars, the floating damage
    /// numbers, the notice pips and the leaf, fire and bubble particles.</summary>
    internal BillboardPasses Billboards { get; }

    /// <summary>The selection pass's draws: the mining and placement pop, the selection outline
    /// with its face highlight and the crack overlay.</summary>
    internal SelectionPasses Selection { get; private set; }

    /// <summary>The structure a held book shows in the world: its outlines and its ghost blocks.</summary>
    internal GhostPass Ghost { get; private set; }
    internal ScanGlowPass ScanGlow { get; private set; }

    /// <summary>The station draws of the entity pass: the food on a campfire, the quern tops,
    /// what a kiln holds and the cast in a mold.</summary>
    internal StationPasses Stations { get; private set; }

    /// <summary>The iron works' draws of the entity pass: what a bloomery holds and the metal on an anvil.</summary>
    internal SmithingPasses Smithing { get; private set; }

    /// <summary>The loose-object draws of the entity pass: the item drops, thrown items, primed
    /// TNT, falling blocks, mining debris and toppling trees; the water mirror reuses their
    /// Draw* cores.</summary>
    internal ObjectPasses Objects { get; }

    /// <summary>The pieces of the blocks that just broke; owns their uploaded geometry.</summary>
    internal CrumblePasses Crumble { get; private set; }

    /// <summary>The player draws: the local body, the held item and the remote players; owns
    /// the player rig, its palette texture and its part meshes.</summary>
    internal PlayerPasses Players { get; private set; }

    /// <summary>The mob draws: the slimes and the goblins; owns the slime mesh and skin and the
    /// goblin rig, its part meshes and its skin.</summary>
    internal MobPasses Mobs { get; private set; }

    /// <summary>The chest draws: the shared chest model's base and lid for every chest cell, each on its
    /// block's skin.</summary>
    internal ChestPasses Chests { get; private set; }

    /// <summary>The track, the carts and the ghost of the next span (<see cref="RailPasses"/>).</summary>
    internal RailPasses Rails { get; private set; }

    /// <summary>The electric wires and the one the player would hang next (<see cref="WirePasses"/>).</summary>
    internal WirePasses Wires { get; private set; }

    /// <summary>The insects of the swarms weapons call (<see cref="SwarmPass"/>).</summary>
    internal SwarmPass Swarms { get; private set; }

    /// <summary>The figures of the garden's statues, standing and falling to pieces (<see cref="StatuePasses"/>).</summary>
    internal StatuePasses Statues { get; private set; }

    /// <summary>The skeletons on the museum pedestals (<see cref="FossilPasses"/>).</summary>
    internal FossilPasses Fossils { get; private set; }

    /// <summary>The oaks the sleeping forest ents pass for (<see cref="EntOakPasses"/>).</summary>
    internal EntOakPasses EntOaks { get; private set; }

    /// <summary>The swinging doors' draws: each door that is mid-swing as one turning panel.</summary>
    internal DoorPasses Doors { get; private set; }

    /// <summary>The struck bells' draws: each bell that is swinging.</summary>
    internal BellPasses Bells { get; private set; }

    /// <summary>The Lost Gardens' draws: gates and vines that move, and the small keys.</summary>
    internal GardenPass Garden { get; private set; }

    /// <summary>The root channels of the Lost Gardens: their turning tiles, their root and their water.</summary>
    internal ChannelPass Channels { get; private set; }
    internal FluidSplashPass FluidSplashes { get; private set; }

    /// <summary>The shores round the eye and the waves on them; updated before <see cref="BeginFrame"/>.</summary>
    internal ShorePass Shores { get; private set; }

    /// <summary>What the waves spill over the land.</summary>
    internal ShoreSheetPass ShoreSheets { get; private set; }

    /// <summary>The slab that seals a burial chamber, while it slides.</summary>
    internal SealSlabPass SealSlab { get; private set; }

    /// <summary>The depth-only sun shadow passes: the near and far cascades' casters; owns the
    /// CHUNK_DRAW shadow program's uniform locations.</summary>
    internal ShadowPass Shadows { get; private set; }

    /// <summary>The terrain passes: the far LOD, the opaque chunks and the translucent chunk and
    /// LOD water draws, plus the once-a-frame water cull; the water mirror shares its scratch
    /// lists.</summary>
    internal TerrainPasses Terrain { get; }

    /// <summary>The planar water mirror: its render target, the mirrored world and entity
    /// draws and the temporal reuse that skips a re-render when nothing moved.</summary>
    internal ReflectionPass Reflection { get; }

    /// <summary>The UI hand-off: the HUD, chat, tooltip and player-list passes over the finished
    /// frame, and the world-less menu and loading frames.</summary>
    internal UiPasses UiPasses { get; }

    /// <summary>The UI pass's renderer; the input components hit-test clicks against its last layout.</summary>
    internal UIRenderer Ui => ui;

    // Live views of resources this renderer owns, for the pass components.
    internal CloudRenderer? Clouds => _clouds;
    internal CloudShadowTexture? CloudShadow => _cloudShadow;
    internal ShadowCascade NearShadow => _nearShadow;
    internal ShadowCascade FarShadow => _farShadow;

    /// <summary>
    /// Moves whenever the far shadow cascade's caster set may have changed: any opaque chunk
    /// upload or free, any LOD region upload or free and any change of the LOD groups that draw
    /// (<see cref="ChunkGeometryPool.ContentVersion"/>). A water-only remesh also frees and
    /// re-uploads its chunk's opaque slice and so moves it, a known over-invalidation; the
    /// translucent pool never casts and is not counted. Main thread only.
    /// </summary>
    internal int FarCasterVersion => unchecked(OpaqueChunkGeometry.ContentVersion + LodGeometry.ContentVersion);
    internal SkyRenderer? SkyDome => _skyDome;
    internal Shader SunShader => sunShader;
    internal Shader MoonShader => moonShader;
    internal uint SunTexture => _sunTexture;
    internal Mesh SunQuad => _sunQuad;
    internal uint MoonTexture => _moonTexture;
    internal uint AtlasTexture => textureAtlas;
    internal LeafParticleRenderer? Leaves => _leaves;
    internal FireParticleRenderer? Fire => _fire;
    internal Overlays.BlockFireRenderer? BlockFire => _blockFire;
    internal BubbleParticleRenderer? Bubbles => _bubbles;
    internal Particles.LavaBubbles.LavaBubbleRenderer? LavaBubbles => _lavaBubbles;

    internal FootprintRenderer? Footprints => _footprints;
    /// <summary>This frame's splash ripples for the water shader; packed before <see cref="BeginFrame"/>.</summary>
    internal RippleField WaterRipples { get; } = new();

    /// <summary>This frame's lava disturbances, packed for the world programs (<see cref="LavaStirUniforms"/>).</summary>
    internal LavaStirField LavaStirs { get; } = new();

    /// <summary>This frame's bodies that push plants aside, for the world and shadow programs (<see cref="FloraPushUniforms"/>).</summary>
    internal FloraPushField FloraPush { get; } = new();

    /// <summary>This frame's struck forcefield, for the world programs (<see cref="ForcefieldUniforms"/>).</summary>
    internal ForcefieldHit StruckForcefield { get; set; } = ForcefieldHit.None;

    /// <summary>The tower that trembles this frame, for the chunk programs (<c>Tremble</c> in test-vertex.glsl).</summary>
    internal Effects.Tower.TowerTremble TremblingTower { get; set; } = Effects.Tower.TowerTremble.None;
    internal SliceTrailRenderer? SliceTrails => _sliceTrails;
    internal GroundMarkRenderer? GroundMarks => _groundMarks;
    internal SpellBeamRenderer? SpellBeams => _spellBeams;
    internal Effects.Tower.TowerBeamRenderer? TowerBeams => _towerBeams;
    internal Magic.Sprites.SpellSpriteRenderer? SpellSprites => _spellSprites;
    internal Magic.Sprites.SpellSpriteRenderer? SpriteParticles => _spriteParticles;
    internal EntityHealthbarRenderer? Healthbars => _healthbars;
    internal DamageNumberRenderer? DamageNumbers => _damageNumbers;
    internal NameTagRenderer? NameTags => _nameTags;
    internal SignTextRenderer? SignTexts => _signTexts;

    /// <summary>The writing on the museum pedestals' plates, or null without a font.</summary>
    internal PedestalPlateRenderer? PedestalPlates => _pedestalPlates;
    internal DummySignRenderer? DummySigns => _dummySigns;
    internal NoticePipRenderer? NoticePips => _noticePips;
    internal Shader WorldShader => worldShader;
    internal Shader SelectionShader => selectionShader;
    internal Shader BreakShader => breakShader;
    internal uint BreakProgressTexture => _breakProgressTexture;
    internal int LocBiomeTint => _locBiomeTint;
    internal ItemMeshCache ItemMeshes => itemMeshes;
    internal BlockCubeCache BlockCubes => blockCubes;
    internal int LocFlash => _locFlash;
    internal Shader ShadowShader => shadowShader;
    internal Shader ChunkShadowShader => chunkShadowShader;
    internal ChunkDrawBatch ChunkDraws => _chunkDraws;
    /// <summary>The opaque chunk pass's Hi-Z occlusion cull (<see cref="TerrainPasses.RenderWorld"/>).</summary>
    internal ChunkOcclusionCuller Occlusion { get; private set; }
    /// <summary>The CHUNK_DRAW world program of the opaque chunk, LOD and mirror passes (<c>OPAQUE_ONLY</c>).</summary>
    internal ChunkWorldProgram OpaqueChunks => _opaqueChunks;
    /// <summary>The CHUNK_DRAW world program of the translucent pass (water, glass), with no cutout.</summary>
    internal ChunkWorldProgram TranslucentChunks => _translucentChunks;
    internal float ClipY { get => _clipY; set => _clipY = value; }
    internal DamageVignetteRenderer? Vignette => _vignette;

    /// <summary>The machine this context runs on (<see cref="HardwareProbe"/>), read once at construction.</summary>
    internal HardwareInfo Hardware { get; }

    private readonly IWindow _window;
    // The Vulkan renderer behind gl; null while the window's own OpenGL context is
    private readonly VulkanBackend? _vulkan;

    /// <summary>Whether frames wait for the screen's refresh.</summary>
    internal bool VSync
    {
        get => _vulkan?.Window.VSync ?? _window.VSync;
        set
        {
            if (_vulkan != null) _vulkan.Window.VSync = value;
            else _window.VSync = value;
        }
    }

    /// <summary>Shows the finished frame. An OpenGL window swaps its own buffers after the render event.</summary>
    internal void Present() => _vulkan?.Present();

    public RenderManager(IWindow window)
    {
        _window = window;
        _vulkan = window.API.API == ContextAPI.Vulkan ? new VulkanBackend(window) : null;
        gl = _vulkan?.Gl ?? window.CreateOpenGL();
        Units = new TextureUnits(gl);
        gl.Enable(GLEnum.DepthTest);
        gl.DepthFunc(GLEnum.Lequal);
        Targets = new RenderTargets(gl, this);
        Targets.OutputSize = window.FramebufferSize;
        Targets.ViewportSize = window.FramebufferSize;
        Lighting = new FrameLighting(this);
        Sky = new SkyPasses(gl, this);
        Billboards = new BillboardPasses(this);
        Objects = new ObjectPasses(gl, this);
        Terrain = new TerrainPasses(gl, this);
        Reflection = new ReflectionPass(gl, this);
        UiPasses = new UiPasses(gl, this);

        // Which GPU actually ran matters for every timing: a hybrid laptop happily renders
        // this on the iGPU unless told otherwise, and the numbers then mean nothing.
        Hardware = HardwareProbe.Read(gl);
        Log.WriteLine($"GPU: {Hardware.Renderer} | {Hardware.Vendor} | GL {gl.GetStringS(StringName.Version)} | {(Hardware.VramMb is { } mb ? $"{mb} MB" : "memory unknown")}");

        GpuTimer = new GpuPassTimer(gl, _scaler.OnFrameGpuMs);

        LoadResources();
    }

    private void LoadResources()
    {
        // Blocks, items, loot and models first: everything below (and the World that follows)
        // reads the tables this fills, and nothing in it touches GL or the atlas.
        ContentRegistry.Load("assets");

        var vs = FileUtils.ReadFile("assets/shaders/test-vertex.glsl");
        var fs = FileUtils.ReadFile("assets/shaders/test-fragment.glsl");
        var selectionVs = FileUtils.ReadFile("assets/shaders/selection-vertex.glsl");
        var selectionFs = FileUtils.ReadFile("assets/shaders/selection-fragment.glsl");
        var breakVs = FileUtils.ReadFile("assets/shaders/break-vertex.glsl");
        var breakFs = FileUtils.ReadFile("assets/shaders/break-fragment.glsl");
        var shadowVs = FileUtils.ReadFile("assets/shaders/shadow-vertex.glsl");
        var shadowFs = FileUtils.ReadFile("assets/shaders/shadow-fragment.glsl");
        var sunVs = FileUtils.ReadFile("assets/shaders/sun-vertex.glsl");
        var sunFs = FileUtils.ReadFile("assets/shaders/sun-fragment.glsl");

        // sRGB: the world samples linear albedo and the post pass tonemaps and re-encodes.
        textureAtlas = TextureAtlas.Build(gl, "assets/textures/blocks", srgb: true);
        // The average stands in for decoded atlas albedo on the far LOD, so decode it too.
        _lodLeafColor = ColorSpace.SrgbToLinear(
            LoadOpaqueAverage("assets/textures/blocks/trees/oak_leaves.png", _lodLeafColor));
        ContentRegistry.BakeModels();
        // After the bake, the first point that knows which tiles cutout blocks wear: their
        // box-filtered mips would average leaf alpha under the cutoff and thin canopies out.
        TextureAtlas.ApplyCutoutMips(gl, textureAtlas, BlockType.CutoutTiles(), LightingConfig.AlphaCutoff);
        // After the bake, because the material table is keyed by the tiles the bake resolves.
        materialAtlas = TextureAtlas.BuildMaterial(gl, "assets/textures/blocks_material");
        emissiveAtlas = TextureAtlas.BuildEmissive(gl, "assets/textures/blocks_emissive");
        _sheetAtlas = TextureAtlas.BuildSheets(gl, srgb: true);
        // Bound once for good (see EmissiveAtlasUnit); DSA, so the active unit is untouched
        gl.BindTextureUnit(EmissiveAtlasUnit, emissiveAtlas);
        gl.BindTextureUnit(SheetAtlasUnit, _sheetAtlas);
        _whiteMask = TextureLoader.Upload(gl, [255, 255, 255, 255], 1, 1);
        CreateMaterialBuffer();

        worldShader = new Shader(gl, vs, fs);
        // The same two sources again, with the chunk-draw variant switched on: everything a
        // chunk pass draws goes through these two programs (see ChunkDrawDefines).
        _opaqueChunks = new ChunkWorldProgram(new Shader(gl, vs, fs, OpaqueChunkDefines));
        _translucentChunks = new ChunkWorldProgram(new Shader(gl, vs, fs, ChunkDrawDefines));
        InitWorldProgram(worldShader);
        // The gold tint's floor: a plain-program uniform (chunks never take the tint), set once
        worldShader.SetUniform("uGoldFloor", ChestConfig.FilterGoldFloor);
        // uFlash is only ever non-zero for a primed-TNT draw, which never goes through a chunk program. The opaque
        // passes punch the leaf tiles' holes; the translucent one blends glass's faint interior instead of discarding
        // it away. All set once: nothing else on these programs ever writes them.
        InitChunkProgram(_opaqueChunks.Shader, LightingConfig.AlphaCutoff);
        InitChunkProgram(_translucentChunks.Shader, 0f);
        // The HDR target first, so every creator after it restores to the scene target it made.
        Targets.CreateHdrTarget();
        Reflection.CreateReflectionTarget();
        Targets.CreateSceneCopy();
        Targets.CreateRaysTarget();

        // Everything a world draw sets per draw, resolved once here (see SetDrawUniforms)
        _locModel = worldShader.GetUniformLocation("uModel");
        _locMvp = worldShader.GetUniformLocation("uMVP");
        _locAlpha = worldShader.GetUniformLocation("uAlpha");
        // Cache only: the white default is written in InitWorldProgram, where the program is
        // bound (SetUniform writes into whichever program is current, and the target creators
        // above have bound others by now).
        _locBiomeTint = worldShader.GetUniformLocation("uBiomeTint");
        _locEntitySun = worldShader.GetUniformLocation("uEntitySun");
        _locEntityBlock = worldShader.GetUniformLocation("uEntityBlock");
        _locEntityTint = worldShader.GetUniformLocation("uEntityTint");
        _locEmissiveMode = worldShader.GetUniformLocation("uEmissiveMode");
        _locEmissiveStrength = worldShader.GetUniformLocation("uEmissiveStrength");
        _locInstanced = worldShader.GetUniformLocation("uInstanced");
        _locFlash = worldShader.GetUniformLocation("uFlash");
        _locHitFlash = worldShader.GetUniformLocation("uHitFlash");
        _locStatusTint = worldShader.GetUniformLocation("uStatusTint");
        _locChampionAura = worldShader.GetUniformLocation("uChampionAura");
        _locGold = worldShader.GetUniformLocation("uGold");
        _locLitShare = worldShader.GetUniformLocation("uLitShare");
        _locAlphaCutoff = worldShader.GetUniformLocation("uAlphaCutoff");
        _locPointPos = worldShader.GetUniformArrayLocations("uPointPos", LightingConfig.MaxPointLights);
        _locPointColor = worldShader.GetUniformArrayLocations("uPointColor", LightingConfig.MaxPointLights);
        _locBlockLightPalette = worldShader.GetUniformArrayLocations("uBlockLightPalette", BlockLightPalette.MaxSlots);
        _blockLightPalette = BlockLightPalette.Linear.ToArray();

        selectionShader = new Shader(gl, selectionVs, selectionFs);
        breakShader = new Shader(gl, breakVs, breakFs);
        // The crack sprite is a single column of BreakOverlayFrames stacked 32x32 frames, so
        // each frame becomes its own array slice and no mip level bleeds a neighbor in.
        _breakProgressTexture = TextureLoader.LoadSpritesheet(gl, "assets/textures/environment/break_progress.png",
            1, PlayerConfig.BreakOverlayFrames, PlayerConfig.BreakOverlayFrames, srgb: true);
        breakShader.Use();
        breakShader.SetUniform("uBreakProgress", 0);
        breakShader.SetUniform("uOpacity", PlayerConfig.BreakOverlayOpacity);

        shadowShader = new Shader(gl, shadowVs, shadowFs);
        // The depth pass still samples the atlas, to punch the cutout tiles' holes
        shadowShader.Use();
        shadowShader.SetUniform("uTextureAtlas", 0);

        chunkShadowShader = new Shader(gl, shadowVs, shadowFs, ChunkDrawDefines);
        chunkShadowShader.Use();
        chunkShadowShader.SetUniform("uTextureAtlas", 0);
        Shadows = new ShadowPass(gl, this);
        CreateShadowMap();

        // The shared chunk and LOD geometry, and the ring the chunk passes build their draw
        // commands in. All four issue GL calls, so they belong here on the render thread; World
        // (and through it ChunkManager and Chunk.UpdateMesh, and LodManager) is handed the three
        // pools by Program.
        var (opaqueUnits, translucentUnits) = ChunkGeometryPool.InitialUnitsFor(Hardware.VramMb);
        OpaqueChunkGeometry = new ChunkGeometryPool(gl, opaqueUnits, "opaque");
        TranslucentChunkGeometry = new ChunkGeometryPool(gl, translucentUnits, "translucent");
        LodGeometry = new ChunkGeometryPool(gl, ChunkGeometryPool.LodInitialUnits, "lod")
        {
            // The near chunks come first
            MayGrow = _vulkan == null ? null : () => _vulkan.Memory.HasSpare,
        };
        Log.WriteLine($"Chunk geometry pools grow {(OpaqueChunkGeometry.IsSparse ? "in place (sparse)" : "by copying")}");
        _chunkDraws = new ChunkDrawBatch(gl);
        EntityInstances = new EntityInstanceRing(gl);
        Occlusion = new ChunkOcclusionCuller(gl, this);

        sunShader = new Shader(gl, sunVs, sunFs);
        sunShader.Use();
        sunShader.SetUniform("uSunTexture", 0);

        _sunTexture = TextureLoader.LoadFromFile(gl, "assets/textures/environment/sun.png", srgb: true);
        // The loader hard-codes Nearest for the block tiles; the 64px disc is scaled up a lot
        // on screen, so it needs Linear or its edge turns into a staircase.
        gl.BindTexture(TextureTarget.Texture2DArray, _sunTexture);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);
        _sunQuad = Primitives.CreateSquare(gl, 1f);
        // The moon rides the sun's quad and vertex shader, with its own sprite (Linear, like the sun's)
        moonShader = new Shader(gl, sunVs, FileUtils.ReadFile("assets/shaders/moon-fragment.glsl"));
        moonShader.Use();
        moonShader.SetUniform("uMoonTexture", 0);
        _moonTexture = TextureLoader.LoadFromFile(gl, "assets/textures/environment/moon.png", srgb: true);
        gl.BindTexture(TextureTarget.Texture2DArray, _moonTexture);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);
        _clouds = new CloudRenderer(gl, CloudShadowUnit);
        _cloudShadow = new CloudShadowTexture(gl);
        // Bound once for the whole run: nothing else ever touches unit 8 (see CloudShadowUnit).
        gl.ActiveTexture(TextureUnit.Texture0 + CloudShadowUnit);
        gl.BindTexture(TextureTarget.Texture2D, _cloudShadow.Handle);
        gl.ActiveTexture(TextureUnit.Texture0);
        _skyDome = new SkyRenderer(gl, CloudShadowUnit);
        Screen = new ScreenPasses(gl, this);
        _vignette = new DamageVignetteRenderer(gl);
        _leaves = new LeafParticleRenderer(gl);
        _fire = new FireParticleRenderer(gl);
        _blockFire = new Overlays.BlockFireRenderer(gl);
        _bubbles = new BubbleParticleRenderer(gl);
        _lavaBubbles = new Particles.LavaBubbles.LavaBubbleRenderer(gl);
        _footprints = new FootprintRenderer(gl);
        _sliceTrails = new SliceTrailRenderer(gl, linearOutput: true);
        _groundMarks = new GroundMarkRenderer(gl);
        _spellBeams = new SpellBeamRenderer(gl);
        _towerBeams = new Effects.Tower.TowerBeamRenderer(gl);
        _spellSprites = new Magic.Sprites.SpellSpriteRenderer(gl, new Magic.Sprites.SpellStripSet(ArcanaRegistry.Catalog));
        _spriteParticles = new Magic.Sprites.SpellSpriteRenderer(gl, new SpriteParticleStrips(SpriteParticleRegistry.All));
        _healthbars = new EntityHealthbarRenderer(gl);

        blockCubes = new BlockCubeCache(gl);
        itemMeshes = new ItemMeshCache(gl, srgb: true, blockAtlas: textureAtlas);
        // Item textures are uploaded lazily, on first sight, from inside the entity and UI passes,
        // and TextureLoader.Upload binds on whatever unit is live. UIRenderer shares this instance,
        // so one hook covers both callers.
        itemMeshes.GlStateChanged = Units.InvalidateTextureUnits;
        Stations = new StationPasses(gl, this);
        Smithing = new SmithingPasses(this, Stations);
        Players = new PlayerPasses(gl, this);
        Mobs = new MobPasses(gl, this);
        Chests = new ChestPasses(gl, this);
        Rails = new RailPasses(gl, this);
        Wires = new WirePasses(gl, this);
        Swarms = new SwarmPass(gl, this);
        Statues = new StatuePasses(gl, this);
        Fossils = new FossilPasses(gl, this);
        EntOaks = new EntOakPasses(gl, this);
        Doors = new DoorPasses(gl, this);
        Crumble = new CrumblePasses(gl, this);
        Bells = new BellPasses(gl, this);
        Garden = new GardenPass(gl, this);
        Channels = new ChannelPass(gl, this);
        FluidSplashes = new FluidSplashPass(gl, this);
        Shores = new ShorePass(gl);
        ShoreSheets = new ShoreSheetPass(gl, this);
        SealSlab = new SealSlabPass(gl, this);
        ui = new UIRenderer(gl, textureAtlas, blockCubes, itemMeshes, atlasIsSrgb: true);
        (ui.Menu.Character.Figures, ui.Menu.Character.Rig) = (Players.Figures, Players.PlayerRig);
        // The damage numbers and names are laid out from the HUD's font; without one there is nothing to draw
        if (ui.DisplayFont is { } font)
        {
            _damageNumbers = new DamageNumberRenderer(gl, font);
            _nameTags = new NameTagRenderer(gl, font);
            _signTexts = new SignTextRenderer(gl, font);
            _pedestalPlates = new PedestalPlateRenderer(gl, font);
            _dummySigns = new DummySignRenderer(gl, font);
            _noticePips = new NoticePipRenderer(gl, font);
        }
        Selection = new SelectionPasses(gl, this);
        Ghost = new GhostPass(gl, this);
        ScanGlow = new ScanGlowPass(gl);
        // Last, with every target and unit in place: the cloud draw's first-use cost lands here
        // rather than in the first frames (CloudRenderer.WarmUp restores what it touches).
        _clouds.WarmUp(Units, SceneReadUnit);
        // Everything above binds raw - the atlas build, the loader, the sun's filter tweak and
        // the three render targets - so nothing the cache thinks it knows survives load.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Uploads the per-tile material table (see <see cref="TileMaterials"/>) as an immutable SSBO
    /// the world fragment shader indexes by its existing <c>fLayer</c>. Nothing is created when no
    /// tile is reflective, which leaves <c>uMaterialCount</c> at 0 and switches the path off.
    /// </summary>
    private unsafe void CreateMaterialBuffer()
    {
        if (!TileMaterials.AnyMaterial) return;

        var data = TileMaterials.ToBufferData();
        materialSsbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, materialSsbo);
        fixed (float* ptr = data)
        {
            gl.BufferStorage(BufferStorageTarget.ShaderStorageBuffer,
                (nuint)(data.Length * sizeof(float)), ptr, BufferStorageMask.None);
        }
        // The table never changes after load, so one bind here holds for every pass and both
        // world programs; nothing else in the frame touches this binding point.
        gl.BindBufferBase(BufferTargetARB.ShaderStorageBuffer, MaterialSsboBinding, materialSsbo);
        gl.BindBuffer(BufferTargetARB.ShaderStorageBuffer, 0);
    }

    /// <summary>
    /// The world-program state that is settled once at load: the five sampler units, the sea
    /// surface, the initial reflection validity and the water model's tuning constants. Every
    /// world program (the plain one and the two CHUNK_DRAW variants) needs every one of them,
    /// because uniform values live in the program object, not in the GL context.
    /// </summary>
    private void InitWorldProgram(Shader program)
    {
        // SetUniform writes to the currently bound program, so bind first — otherwise
        // the sampler unit silently stays at its default.
        program.Use();
        program.SetUniform("uTextureAtlas", 0);
        program.SetUniform("uShadowMap", 1);
        // A sampler2DShadow left at the default unit 0 collides with the sampler2DArray atlas
        // there and fails at draw time.
        program.SetUniform("uShadowMapFar", FarShadowUnit);
        program.SetUniform("uReflectionMap", 2);
        program.SetUniform("uSceneColor", 3);
        program.SetUniform("uSceneDepth", 4);
        program.SetUniform("uMaterialAtlas", MaterialUnit);
        program.SetUniform("uEmissiveAtlas", EmissiveAtlasUnit);
        program.SetUniform("uEmissiveMask", EmissiveMaskUnit);
        SheetUniforms.Init(program, SheetAtlasUnit);
        program.SetUniform("uEmissiveMode", 1);
        program.SetUniform("uCloudShadowMap", CloudShadowUnit);
        program.SetUniform("uCloudHeight", SkyConfig.CloudHeight);
        program.SetUniform("uCloudField", SkyConfig.CloudFieldSize);
        // Doubles as the switch for the whole reflective path: left at 0 the shader never reads
        // the material buffer, which is what keeps the DevStudio (same shaders, no buffer)
        // and a world with no reflective tiles safe.
        program.SetUniform("uMaterialCount", materialSsbo != 0 ? TileMaterials.ByLayer.Length : 0);
        program.SetUniform("uOreSpecScale", SurfaceShadingConfig.OreSpecLinearScale);
        // Ore grains sparkling now and then in the sun: dot, plus, ring (OreGlint)
        program.SetUniform("uOreGlint", SurfaceShadingConfig.OreGlintStrength);
        program.SetUniform("uOreGlintShape", new Vector4(SurfaceShadingConfig.OreGlintGrainMask,
            SurfaceShadingConfig.OreGlintDensity, SurfaceShadingConfig.OreGlintActiveShare,
            SurfaceShadingConfig.OreGlintWhiteMix));
        program.SetUniform("uOreGlintPeriod",
            new Vector2(SurfaceShadingConfig.OreGlintPeriodMinSeconds, SurfaceShadingConfig.OreGlintPeriodMaxSeconds));
        program.SetUniform("uOreGlintFade",
            new Vector2(SurfaceShadingConfig.OreGlintFadeNearBlocks, SurfaceShadingConfig.OreGlintFadeFarBlocks));
        // The snow glints key off the snow block's own tile; strength 0 (a program that never sets
        // it, like the DevStudio's) leaves the term off whatever slice that is.
        program.SetUniform("uSnowLayer", (float)ContentRegistry.RequireBlock("snow").Top);
        program.SetUniform("uSnowSparkle", SurfaceShadingConfig.SnowSparkleStrength);
        program.SetUniform("uSnowSparkleDensity", SurfaceShadingConfig.SnowSparkleDensity);
        // Leaves lit through from behind (LeafBacklight); strength 0 (the DevStudio) leaves it off
        program.SetUniform("uLeafBacklight", SurfaceShadingConfig.LeafBacklightStrength);
        program.SetUniform("uLeafBacklightPower", SurfaceShadingConfig.LeafBacklightPower);
        program.SetUniform("uLeafBacklightReach", SurfaceShadingConfig.LeafBacklightReachBlocks);
        program.SetUniform("uLeafBacklightTint", ColorSpace.SrgbToLinear(SurfaceShadingConfig.LeafBacklightTint));
        // Bands rolling over the grass tops with the wind (GrassShimmer); 0 strength leaves it off
        program.SetUniform("uGrassShimmer", SurfaceShadingConfig.GrassShimmerStrength);
        program.SetUniform("uGrassShimmerWavelength", SurfaceShadingConfig.GrassShimmerWavelengthBlocks);
        program.SetUniform("uGrassShimmerFadeNear", SurfaceShadingConfig.GrassShimmerFadeNearBlocks);
        program.SetUniform("uGrassShimmerFadeFar", SurfaceShadingConfig.GrassShimmerFadeFarBlocks);
        // Wind ripples on the "windRipples" tiles' up faces (SandRipple); 0 strength leaves them off
        program.SetUniform("uSandRipple", SurfaceShadingConfig.SandRippleStrength);
        program.SetUniform("uSandRippleLayers", SandRipple.Layers(BlockType.Types.Values));
        program.SetUniform("uSandRippleReach", SandRipple.Reach(BlockType.Types.Values));
        program.SetUniform("uSandRippleShape", new Vector4(SurfaceShadingConfig.SandRippleWavelengthBlocks,
            SurfaceShadingConfig.SandRippleStossShare, SurfaceShadingConfig.SandRippleMeanderBlocks,
            SurfaceShadingConfig.SandRippleAmbientShare));
        program.SetUniform("uSandRippleWind", SurfaceShadingConfig.SandRippleWind);
        program.SetUniform("uSandRippleFade",
            new Vector2(SurfaceShadingConfig.SandRippleFadeNearBlocks, SurfaceShadingConfig.SandRippleFadeFarBlocks));
        // The ice tile's sky sheen and sun highlight (IceGlint); 0 strength leaves both off
        program.SetUniform("uIceLayer", (float)ContentRegistry.RequireBlock("ice").Top);
        program.SetUniform("uIceGlint", SurfaceShadingConfig.IceGlintStrength);
        program.SetUniform("uIceShine", SurfaceShadingConfig.IceGlintShine);
        program.SetUniform("uIceSheen", SurfaceShadingConfig.IceSheenStrength);
        // Glass blocks and panes share the glass tile; their grazing sky tint (GlassSheen)
        program.SetUniform("uGlassLayer", (float)ContentRegistry.RequireBlock("glass").Top);
        program.SetUniform("uGlassSheen", SurfaceShadingConfig.GlassSheenStrength);
        ForcefieldUniforms.Init(program);
        program.SetUniform("uReflValid", 0f);
        // The water model's tuning constants never change at runtime, so they go up once here
        // instead of riding ApplyFrameUniforms every frame.
        program.SetUniform("uWaterNormalScale", WaterRenderConfig.WaterNormalScale);
        program.SetUniform("uWaterRefractStrength", WaterRenderConfig.WaterRefractStrength);
        program.SetUniform("uWaterWindowRefract", WaterRenderConfig.WaterWindowRefractScale);
        program.SetUniform("uWaterUnderMirror", WaterRenderConfig.WaterUnderMirror);
        program.SetUniform("uWaterUnderHaze", new Vector4(WaterRenderConfig.WaterUnderTint, WaterRenderConfig.WaterUnderHaze));
        program.SetUniform("uWaterUnderGrazeRefract", WaterRenderConfig.WaterUnderGrazeRefract);
        program.SetUniform("uOceanFogShade", new Vector3(WaterRenderConfig.OceanFogShadeDown,
            WaterRenderConfig.OceanFogShadeUp, WaterRenderConfig.OceanFogShadeSpan));
        program.SetUniform("uWaterAbsorb", WaterRenderConfig.WaterAbsorb);
        program.SetUniform("uWaterFilm", new Vector2(WaterRenderConfig.WaterFilmStrength, WaterRenderConfig.WaterFilmUnderShare));
        program.SetUniform("uWaterScatter", ColorSpace.SrgbToLinear(WaterRenderConfig.WaterScatter));
        program.SetUniform("uThrownDepth", WaterRenderConfig.ThrownDepthBlocks);
        program.SetUniform("uWaterCausticStrength", WaterRenderConfig.WaterCausticStrength);
        program.SetUniform("uWetDarken", SurfaceShadingConfig.WetDarken);
        program.SetUniform("uWaterFancyNear", WaterRenderConfig.WaterFancyNearBlocks);
        program.SetUniform("uWaterFancyFar", WaterRenderConfig.WaterFancyFarBlocks);
        program.SetUniform("uWaterFlowStretch", WaterRenderConfig.WaterFlowStretch);
        program.SetUniform("uWaterFlowScroll", WaterRenderConfig.WaterFlowScrollSpeed);
        program.SetUniform("uWaterFlowPeriod", WaterRenderConfig.WaterFlowPeriod);
        program.SetUniform("uWaterFallScroll", WaterRenderConfig.WaterFallScrollSpeed);
        program.SetUniform("uWaterFallStreak", WaterRenderConfig.WaterFallStreakStrength);
        program.SetUniform("uWaterFoamWidth", WaterRenderConfig.WaterFoamWidthBlocks);
        program.SetUniform("uWaterFoamStrength", WaterRenderConfig.WaterFoamStrength);
        program.SetUniform("uWaterFoamColor", ColorSpace.SrgbToLinear(WaterRenderConfig.WaterFoamColor));
        RippleUniforms.Init(program);
        ShorePass.Init(program);
        LavaStirUniforms.Init(program);
        // Hashed sun sparkles on the waves (WaterGlitter); 0 strength leaves them off
        program.SetUniform("uWaterGlitter", WaterRenderConfig.WaterGlitterStrength);
        program.SetUniform("uWaterGlitterCells", WaterRenderConfig.WaterGlitterCellsPerBlock);
        program.SetUniform("uWaterGlitterDensity", WaterRenderConfig.WaterGlitterDensity);
        program.SetUniform("uWaterGlitterTilt", WaterRenderConfig.WaterGlitterTiltRadians);
        program.SetUniform("uWaterGlitterRate", WaterRenderConfig.WaterGlitterRate);
        program.SetUniform("uWaterGlitterFade",
            new Vector2(WaterRenderConfig.WaterGlitterFadeNearBlocks, WaterRenderConfig.WaterGlitterFadeFarBlocks));
        program.SetUniform("uFluidSun", new Vector2(SurfaceShadingConfig.FluidSunStrength,
            SurfaceShadingConfig.FluidSunRadiusRadians));
        program.SetUniform("uFluidSunRipple",
            new Vector2(SurfaceShadingConfig.WaterSunRipple, SurfaceShadingConfig.OilSunRipple));
        program.SetUniform("uWaterLayer", (float)ContentRegistry.RequireBlock("water").Top);
        program.SetUniform("uLavaLayer", (float)ContentRegistry.RequireBlock("lava").Top);
        program.SetUniform("uLavaNormalScale", SurfaceShadingConfig.LavaNormalScale);
        program.SetUniform("uLavaCatchLight", SurfaceShadingConfig.LavaCatchLightStrength);
        program.SetUniform("uLavaCatchPower", SurfaceShadingConfig.LavaCatchLightPower);
        program.SetUniform("uLavaPulse", SurfaceShadingConfig.LavaPulseStrength);
        program.SetUniform("uLavaBloom", PostProcessConfig.LavaBloomShare);
        program.SetUniform("uOilLayer", (float)ContentRegistry.RequireBlock("oil").Top);
        program.SetUniform("uOilEdgeColor", ColorSpace.SrgbToLinear(SurfaceShadingConfig.OilEdgeColor));
        program.SetUniform("uOilEdgeDepth", SurfaceShadingConfig.OilEdgeDepthBlocks);
        program.SetUniform("uOilSheen", SurfaceShadingConfig.OilSheenStrength);
        program.SetUniform("uOilNormalScale", SurfaceShadingConfig.OilNormalScale);
        program.SetUniform("uOilCatchLight", SurfaceShadingConfig.OilCatchLightStrength);
        program.SetUniform("uOilCatchPower", SurfaceShadingConfig.OilCatchLightPower);
        program.SetUniform("uRestoringLayer", (float)ContentRegistry.RequireBlock("restoring_water").Top);
        program.SetUniform("uRestoringColor", ColorSpace.SrgbToLinear(SurfaceShadingConfig.RestoringColor));
        program.SetUniform("uRestoringLight", ColorSpace.SrgbToLinear(SurfaceShadingConfig.RestoringLight));
        program.SetUniform("uRestoringLook", new Vector3(SurfaceShadingConfig.RestoringMilk,
            SurfaceShadingConfig.RestoringGlow, SurfaceShadingConfig.RestoringBloom));
        program.SetUniform("uLodLeafColor", _lodLeafColor);
        // The plain path's per-draw biome tint (break debris) must read as white for every
        // other draw, GLSL's zero default would draw a flagged vertex black; the chunk program
        // has no such uniform and -1 is a silent no-op.
        program.SetUniform("uBiomeTint", Vector3.One);
        program.SetUniform("uWaterPlaneY", WaterPlaneY);
        program.SetUniform("uWaterSsrSteps", WaterRenderConfig.WaterSsrSteps);
        program.SetUniform("uWaterSsrStepStart", WaterRenderConfig.WaterSsrStepStart);
        program.SetUniform("uWaterSsrStepGrowth", WaterRenderConfig.WaterSsrStepGrowth);
        program.SetUniform("uWaterSsrThickness", WaterRenderConfig.WaterSsrThickness);
        program.SetUniform("uWaterSsrPlaneNear", WaterRenderConfig.WaterSsrPlaneNear);
        program.SetUniform("uWaterSsrPlaneFar", WaterRenderConfig.WaterSsrPlaneFar);
        program.SetUniform("uWaterSsrMode", 0f);
    }

    /// <summary>
    /// Averages a tile's opaque texels to 0..1, falling back to
    /// <paramref name="fallback"/> when none qualify.
    /// </summary>
    private static Vector3 LoadOpaqueAverage(string path, Vector3 fallback)
    {
        using var stream = System.IO.File.OpenRead(path);
        var image = StbImageSharp.ImageResult.FromStream(stream, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        long r = 0, g = 0, b = 0;
        var n = 0;
        for (var i = 0; i + 3 < image.Data.Length; i += 4)
        {
            if (image.Data[i + 3] < 128) continue;
            r += image.Data[i];
            g += image.Data[i + 1];
            b += image.Data[i + 2];
            n++;
        }
        return n == 0 ? fallback : new Vector3(r / (n * 255f), g / (n * 255f), b / (n * 255f));
    }

    /// <summary>
    /// Sets a uniform that has to hold on every world program (the plain one and the two CHUNK_DRAW
    /// variants) but is not part of <see cref="ApplyFrameUniforms"/> — the reflection state, which
    /// <see cref="ReflectionPass.RenderReflection"/> writes at three points in the frame. Water is drawn through
    /// the translucent chunk program, so a value pushed to only some of them shows up as a missing
    /// reflection. Leaves <c>worldShader</c> bound, like ApplyFrameUniforms.
    /// </summary>
    internal void SetWorldUniform(string name, float value)
    {
        foreach (var chunks in (ReadOnlySpan<ChunkWorldProgram>)[_opaqueChunks, _translucentChunks])
        {
            chunks.Shader.Use();
            chunks.Shader.SetUniform(name, value);
        }

        worldShader.Use();
        worldShader.SetUniform(name, value);
    }

    /// <inheritdoc cref="SetWorldUniform(string, float)"/>
    internal void SetWorldUniform(string name, in Matrix4x4 value)
    {
        foreach (var chunks in (ReadOnlySpan<ChunkWorldProgram>)[_opaqueChunks, _translucentChunks])
        {
            chunks.Shader.Use();
            chunks.Shader.SetUniform(name, value);
        }

        worldShader.Use();
        worldShader.SetUniform(name, value);
    }

    /// <summary>
    /// Allocates both shadow cascades' maps (<see cref="ShadowCascade.Create"/>), then restores
    /// the scene target and resets the texture-unit tracking the raw binds went around.
    /// </summary>
    private void CreateShadowMap()
    {
        _nearShadow.Create(gl);
        _farShadow.Create(gl);

        // Back to the scene target (the HDR FBO once it exists, framebuffer 0 before that).
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, Targets.HdrFbo);
        gl.BindTexture(TextureTarget.Texture2D, 0);
        // Raw binds inside Create, and the cascades' depth textures are brand-new names.
        Units.InvalidateTextureUnits();
    }

    /// <summary>The window's framebuffer was resized: the render size follows it at the current render scale.</summary>
    public void SetViewport(Vector2D<int> size)
    {
        Targets.OutputSize = size;
        gl.Viewport(size);
        ResizeTargets(RenderScaler.RenderSize(size, _scaler.Scale()));
    }

    // Puts the frame's render scale into effect: a new render size reallocates the targets
    private void ApplyRenderScale()
    {
        var size = RenderScaler.RenderSize(Targets.OutputSize, _scaler.Scale());
        if (size != Targets.ViewportSize)
            ResizeTargets(size);
    }

    // Sizes every render-size target to size (each creator recreates only when its own size changed)
    private void ResizeTargets(Vector2D<int> size)
    {
        Targets.ViewportSize = size;
        // The HDR target first, so the creators after it restore to the resized scene target.
        Targets.CreateHdrTarget();
        Reflection.CreateReflectionTarget();
        Targets.CreateSceneCopy();
        Targets.CreateRaysTarget();
        Targets.CreateUpscaleTarget();
        // Belt-and-braces: each creator already invalidates on its own recreate path, but a
        // resize is rare enough that a second reset costs nothing and cannot be forgotten.
        Units.InvalidateTextureUnits();
    }

    /// <summary>
    /// Exactly once a frame, before any pass appends to it: the chunk draw ring rolls onto its next slot and waits on
    /// the fence that says the GPU is done reading it. Call it outside every <see cref="GpuPassTimer"/> range: the wait
    /// flushes, so a range already open would start on the GPU and then count its idle time until the next commands
    /// arrive, which reads as GPU work exactly when the CPU is the limit (and feeds the Auto render scale).
    /// </summary>
    internal void WaitForFrameSlot()
    {
        _chunkDraws.BeginFrame();
        // Right after it: the chunk ring's fence wait is what frees the instance ring's slot too
        EntityInstances.BeginFrame();
        Mobs.BeginFrame();
        RelieveMemory();
    }

    private const long RelieveMilliseconds = 1000;
    private long _relieveAt;

    // While the card is short of memory the pools give back what they do not use, once a second. An OpenGL driver moves
    // memory out of the card by itself, so only Vulkan needs it
    private void RelieveMemory()
    {
        if (_vulkan == null || Environment.TickCount64 < _relieveAt) return;
        _relieveAt = Environment.TickCount64 + RelieveMilliseconds;
        if (!_vulkan.Memory.IsShort) return;
        OpaqueChunkGeometry.Trim();
        TranslucentChunkGeometry.Trim();
        LodGeometry.Trim();
    }

    /// <summary>The geometry pools' used and held memory, and what the Vulkan renderer holds in all, for the debug log.</summary>
    internal string DescribeMemory()
    {
        static string Of(ChunkGeometryPool pool) => $"{ChunkGeometryPool.Megabytes(pool.UsedUnits)}/{ChunkGeometryPool.Megabytes(pool.CapacityUnits)}";
        return $"gpu-memory geometry opaque {Of(OpaqueChunkGeometry)} translucent {Of(TranslucentChunkGeometry)} lod {Of(LodGeometry)} MB"
               + (_vulkan == null ? "" : $" | {_vulkan.Memory.Describe()}");
    }

    /// <summary>
    /// Binds and clears the HDR scene target (color to the flat sky fallback, and depth) and leaves the GL state the world
    /// passes expect; <see cref="WorldRenderer"/> paints the sky (<see cref="SkyPasses.RenderSceneSky"/>).
    /// </summary>
    public void BeginFrame(Camera? camera)
    {
        ApplyRenderScale();
        // The once-a-frame hard reset for the texture-unit cache: the UI pass, the particle
        // renderers and anything that rebuilt a GL texture ran since the last one.
        Units.InvalidateTextureUnits();
        Targets.BindSceneTarget();
        gl.ClearColor(Lighting.SkyColor.X, Lighting.SkyColor.Y, Lighting.SkyColor.Z, 1f);
        gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        // The glow buffer is off the draw buffers here (the world passes switch it on), so the clear
        // above left it alone
        Targets.ClearGlow();

        worldShader.Use();
        worldShader.SetUniform(_locAlphaCutoff, LightingConfig.AlphaCutoff);
        _eyeWaterDepth = camera is { IsEyeInWater: true, IsEyeInMurk: false }
            ? camera.EyeWaterSurfaceY - camera.RenderEye.Y
            : 0f;
        _eyeSurfaceY = camera?.EyeWaterSurfaceY ?? 0f;
        ApplyFrameUniforms();
        gl.Enable(EnableCap.Blend);
        // The world passes rely on straight alpha blending for the fluid mesh and the chunk
        // fade-in. Set it here rather than inheriting whatever the last UI pass left behind.
        gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
    }

    /// <summary>
    /// Binds the world textures for a world draw: the atlas on unit 0, the near shadow map on
    /// unit 1, the reflection texture on unit 2, the scene color/depth copies on units 3
    /// and 4, the material atlas on unit 6 and the far shadow map on unit 7. Unit 0 is left active on the way out, because <see cref="ObjectPasses.RenderItemDrops"/>
    /// binds an item's own texture assuming that; the trailing unconditional
    /// <see cref="TextureUnits.ActiveUnit"/> call is what upholds that postcondition now that the five binds
    /// themselves may skip their selects.
    /// <para>PERF_TODO R5: this runs ~18x a frame, most of them back-to-back inside the entity
    /// pass, and it used to cost 10 GL calls every time. A replay whose five bindings all still
    /// match costs 0; the dominant entity-pass case - unit 0 swapped away to an item sprite and
    /// back - costs 1.</para>
    /// </summary>
    internal void BindWorldTextures()
    {
        Units.BindLazy(1, TextureTarget.Texture2D, _nearShadow.DepthTex);
        Units.BindLazy(2, TextureTarget.Texture2D, Reflection.ReflTex);
        Units.BindLazy(3, TextureTarget.Texture2D, Targets.SceneColorTex);
        Units.BindLazy(4, TextureTarget.Texture2D, Targets.SceneDepthTex);
        Units.BindLazy(0, TextureTarget.Texture2DArray, textureAtlas);
        Units.BindLazy(MaterialUnit, TextureTarget.Texture2DArray, materialAtlas);
        Units.BindLazy(FarShadowUnit, TextureTarget.Texture2D, _farShadow.DepthTex);
        Units.ActiveUnit(0);
    }

    /// <summary>
    /// <see cref="BindWorldTextures"/> for a draw into the water mirror: identical, except that
    /// unit 2 is bound to 0 instead of the mirror's own texture (<see cref="ReflectionPass.ReflTex"/>).
    /// While the mirror's framebuffer is the draw target that texture must not be bound, or the
    /// draw is a rendering feedback loop (see the unit-2 unbind at the top of
    /// <see cref="ReflectionPass.RenderReflection"/>'s real-render path). Same postcondition:
    /// unit 0 is left active.
    /// </summary>
    private void BindWorldTexturesForMirror()
    {
        Units.BindLazy(1, TextureTarget.Texture2D, _nearShadow.DepthTex);
        Units.BindLazy(2, TextureTarget.Texture2D, 0);
        Units.BindLazy(3, TextureTarget.Texture2D, Targets.SceneColorTex);
        Units.BindLazy(4, TextureTarget.Texture2D, Targets.SceneDepthTex);
        Units.BindLazy(0, TextureTarget.Texture2DArray, textureAtlas);
        Units.BindLazy(MaterialUnit, TextureTarget.Texture2DArray, materialAtlas);
        Units.BindLazy(FarShadowUnit, TextureTarget.Texture2D, _farShadow.DepthTex);
        Units.ActiveUnit(0);
    }

    /// <summary>The world-texture bind an entity draw core uses: the mirror-safe one while it
    /// draws into the water mirror, the ordinary one otherwise.</summary>
    internal void BindEntityTextures(bool mirror)
    {
        if (mirror) BindWorldTexturesForMirror();
        else BindWorldTextures();
    }

    /// <summary>
    /// Pushes every world-shader uniform that is constant for the whole frame onto *every* world
    /// program — the plain one and the two CHUNK_DRAW variants the chunk passes draw through, each
    /// with its own copy of every uniform. Called once per frame from <see cref="BeginFrame"/> —
    /// uniform values live in the program object and survive any number of <c>UseProgram</c>
    /// switches, so the selection, break, sun and UI shaders running in between do not disturb
    /// these and every later world pass in the frame inherits them. Everything it reads is final
    /// by then: <see cref="FrameLighting.SetLighting"/> (including <c>_nearShadow.ViewProj</c>) runs before
    /// <see cref="BeginFrame"/>, and nothing in a world pass writes these fields.
    /// <c>uFlash</c>/<c>uHitFlash</c>/<c>uStatusTint</c>/<c>uChampionAura</c>/<c>uGold</c>/<c>uLitShare</c> are entity-only
    /// (primed TNT / hurt, status-affected or champion mobs, chests under a magnifying glass), so they are reset on the plain program alone.
    /// Leaves <c>worldShader</c> bound, which is what every caller assumes.
    /// </summary>
    internal void ApplyFrameUniforms()
    {
        foreach (var chunks in (ReadOnlySpan<ChunkWorldProgram>)[_opaqueChunks, _translucentChunks])
        {
            chunks.Shader.Use();
            ApplyFrameUniformsTo(chunks.Shader, chunks.LocPointPos, chunks.LocPointColor, chunks.LocBlockLightPalette);
        }

        worldShader.Use();
        ApplyFrameUniformsTo(worldShader, _locPointPos, _locPointColor, _locBlockLightPalette);
        worldShader.SetUniform(_locFlash, 0f);
        SetDrawLook(0f, Vector4.Zero, Vector4.Zero);
        SetDrawFilter(Vector4.Zero, 1f);
    }

    /// <summary><see cref="InitWorldProgram"/> for a CHUNK_DRAW variant, plus the two uniforms only a chunk program
    /// holds for good: no TNT flash, and its pass's cutout.</summary>
    private void InitChunkProgram(Shader program, float alphaCutoff)
    {
        InitWorldProgram(program);
        program.SetUniform("uFlash", 0f);
        program.SetUniform("uAlphaCutoff", alphaCutoff);
    }

    /// <summary>The body of <see cref="ApplyFrameUniforms"/>, run once per world program.
    /// <paramref name="program"/> must already be bound.</summary>
    private void ApplyFrameUniformsTo(Shader program, int[] locPointPos, int[] locPointColor, int[] locBlockLightPalette)
    {
        program.SetUniform("uTime", Lighting.Time);
        program.SetUniform("uSunDir", Lighting.SunDir);
        program.SetUniform("uSunColor", Lighting.SunColor);
        program.SetUniform("uSunIntensity", Lighting.SunIntensity);
        program.SetUniform("uAmbient", Lighting.Ambient);
        // Derived here, not in FrameLighting.SetLighting, which returns early on every dry frame
        program.SetUniform("uGroundAmbient", GroundAmbientOf(Lighting.Ambient));
        program.SetUniform("uRealmGlow", Lighting.RealmGlow);
        program.SetUniform("uCaveWaterGlow", Lighting.CaveWaterGlow);
        program.SetUniform("uCaveFoliage", Lighting.CaveFoliage);
        program.SetUniform("uNightVision", Lighting.NightVisionLight);
        program.SetUniform("uSkyFloor", Lighting.SkyFloor);
        program.SetUniform("uSkyFloorRise", LayerClimate.SkyFloorRise);
        program.SetUniformArray3(locBlockLightPalette, _blockLightPalette);
        program.SetUniform("uTorchIntensity", TorchIntensity);
        program.SetUniform("uFogColor", Lighting.FogColor);
        program.SetUniform("uFogNear", Lighting.FogNear);
        program.SetUniform("uFogFar", Lighting.FogFar);
        program.SetUniform("uFogHazeFar", Lighting.HazeFar);
        program.SetUniform("uFogHazeShare", LightingConfig.FogHazeShare);
        // The dome's palette, so the fog samples the sky behind each fragment (SkySample).
        program.SetUniform("uSkyZenith", Lighting.Sky.Zenith);
        program.SetUniform("uSkyHorizon", Lighting.Sky.Horizon);
        program.SetUniform("uSkyGlow", Lighting.Sky.Glow);
        program.SetUniform("uSkyShape", SkyPalette.Shape);
        program.SetUniform("uSkyDeep", Lighting.Sky.Deep);
        program.SetUniform("uFogWet", Lighting.FogWet);
        program.SetUniform("uCameraPos", Lighting.CameraPos);
        program.SetUniform("uNumPointLights", Lighting.PointCount);
        program.SetUniform("uFireLightStart", Lighting.FireLightStart);
        program.SetUniform("uFireLightRange", LightingConfig.FireLightRange);
        program.SetUniformArray3(locPointPos, Lighting.PointPos);
        program.SetUniformArray3(locPointColor, Lighting.PointColors);
        program.SetUniform("uSwayStrength", GameSettings.LeafSway);
        // uWind carries the leaf lean in its length (direction * WindLean), see test-vertex.glsl
        program.SetUniform("uWind", Lighting.WindDirection * SkyConfig.WindLean);
        program.SetUniform("uWindOffset", Lighting.WindOffset);
        // The water look rides here (not the one-time init) so the settings sliders act live.
        program.SetUniform("uWaterNormalScale", GameSettings.WaterWaves);
        program.SetUniform("uWaterRefractStrength", GameSettings.WaterRefraction);
        program.SetUniform("uWaterCausticStrength", GameSettings.WaterCaustics);
        RippleUniforms.Apply(program, WaterRipples);
        Shores.Apply(program);
        LavaStirUniforms.Apply(program, LavaStirs);
        FloraPushUniforms.Apply(program, FloraPush);
        ForcefieldUniforms.Apply(program, StruckForcefield);
        TremblingTower.Apply(program);
        program.SetUniform("uLightViewProj", _nearShadow.ViewProj);
        program.SetUniform("uShadowStrength", Lighting.ShadowStrength);
        program.SetUniform("uShadowTexel", 1f / LightingConfig.ShadowMapSize);
        program.SetUniform("uShadowWorldTexel", _nearShadow.WorldTexel);
        program.SetUniform("uShadowSoftness", LightingConfig.ShadowSoftnessTexels);
        program.SetUniform("uShadowNormalOffset", LightingConfig.ShadowNormalOffsetTexels);
        program.SetUniform("uShadowBiasTexels", LightingConfig.ShadowBiasTexels);
        program.SetUniform("uShadowBiasScale", _nearShadow.BiasScale);
        // With the far cascade off (Shadow Quality Low) every fragment falls past the far map's depth range, so its
        // fade is 0 and only the near cascade shadows
        program.SetUniform("uLightViewProjFar", Lighting.FarCascadeOn ? _farShadow.ViewProj : ShadowCascade.NeverSampled);
        program.SetUniform("uShadowWorldTexelFar", _farShadow.WorldTexel);
        program.SetUniform("uShadowBiasScaleFar", _farShadow.BiasScale);
        // Cloud shadows track the drawn clouds: the same clock (Lighting.TimeD, window time plus
        // Program.timeOffset) CloudRenderer.Render drifts the mesh by. Rides the frame (not the
        // one-time init) so turning the clouds off in the settings takes their shadows with them.
        program.SetUniform("uCloudShadowStrength",
            GameSettings.CloudOpacity > 0f ? SkyConfig.CloudShadowStrength : 0f);
        program.SetUniform("uCloudDrift", CloudCopies.Drift(Lighting.TimeD, SkyConfig.CloudFieldSize));
        program.SetUniform("uClipY", _clipY);
        // The water pass reads the scene copies by screen uv and unprojects their depth; both
        // describe the real eye, so the reflection pass (which draws no water) can ignore them.
        program.SetUniform("uInvViewport",
            new Vector2(1f / Math.Max(1, Targets.ViewportSize.X), 1f / Math.Max(1, Targets.ViewportSize.Y)));
        program.SetUniform("uInvViewProj", Lighting.InvViewProj);
        program.SetUniform("uSceneViewProj", Lighting.SceneViewProj);
        program.SetUniform("uShadowStrengthDry", Lighting.ShadowStrengthDry);
        program.SetUniform("uUnderwater", Lighting.EyeInMurk ? 0f : MathUtils.SmoothStep(Lighting.UnderwaterT));
        // The wet fog darkens and loses red with the eye's depth (DeepWaterFog), eased in with the
        // underwater tint; nothing in lava, whose fog is its own red glow
        program.SetUniform("uDeepWaterDim",
            Lighting.EyeInMurk ? Vector3.Zero : Lighting.DeepWaterDim(_eyeWaterDepth) * MathUtils.SmoothStep(Lighting.UnderwaterT));
        // What the path-aware underwater fog needs (UnderwaterPath): the eye's own water surface, the
        // fog range of the air above it, and the open-water weight that shades the ocean fog
        program.SetUniform("uEyeSurfaceY", _eyeSurfaceY);
        program.SetUniform("uDryFog", new Vector3(Lighting.DryFogNear, Lighting.DryFogFar, Lighting.DryHazeFar));
        program.SetUniform("uOpenWater", Lighting.OpenWaterAmount);
    }

    /// <summary>
    /// Everything a single world draw has to say: its model matrix (the vertex shader needs it
    /// for world positions and normals), its full MVP and its fade alpha. Exactly three
    /// <c>glUniform</c> calls through cached locations — the rest of the world shader's state
    /// was uploaded once by <see cref="ApplyFrameUniforms"/>.
    /// Entity draws only: chunks and LOD regions both go through <see cref="ChunkDrawBatch"/>,
    /// where a uniform could not vary between the sub-draws of one multi-draw anyway.
    /// <paramref name="light"/> is the world light the draw is lit by (the plain variant ignores
    /// the vertices' baked sun/block/tint). This is the only writer of <c>uEntitySun</c>/<c>uEntityBlock</c>/<c>uEntityTint</c>,
    /// so every plain-worldShader draw must go through it or it inherits the previous draw's light.
    /// </summary>
    internal void SetDrawUniforms(in Matrix4x4 model, in Matrix4x4 mvp, float alpha, in EntityLightSample light)
    {
        worldShader.SetUniform(_locModel, model);
        worldShader.SetUniform(_locMvp, mvp);
        SetDrawAlpha(alpha);
        if (light.Sun != _drawSun)
        {
            worldShader.SetUniform(_locEntitySun, light.Sun);
            _drawSun = light.Sun;
        }
        if (light.Block != _drawBlock)
        {
            worldShader.SetUniform(_locEntityBlock, light.Block);
            _drawBlock = light.Block;
        }
        if (light.Tint != _drawTint)
        {
            worldShader.SetUniform(_locEntityTint, (int)light.Tint);
            _drawTint = light.Tint;
        }
        SetDrawEmissive(light.Glows);
    }

    /// <summary>The plain world program's per-body look, <c>uHitFlash</c>, <c>uStatusTint</c> and <c>uChampionAura</c>,
    /// each written only when it changes. Every writer of them goes through here, and each puts all three back to zero
    /// after its bodies, so a draw that sets none of them shows none.</summary>
    internal void SetDrawLook(float hitFlash, Vector4 statusTint, Vector4 championAura)
    {
        if (hitFlash != _drawHitFlash)
        {
            worldShader.SetUniform(_locHitFlash, hitFlash);
            _drawHitFlash = hitFlash;
        }
        if (statusTint != _drawStatusTint)
        {
            worldShader.SetUniform(_locStatusTint, statusTint);
            _drawStatusTint = statusTint;
        }
        if (championAura == _drawChampionAura) return;
        worldShader.SetUniform(_locChampionAura, championAura);
        _drawChampionAura = championAura;
    }

    /// <summary>The magnifying glass's look on the coming plain-program draw (<c>ChestPasses</c>), each uniform written only
    /// when it changes: <c>uGold</c> (rgb a linear color, a its share, 0 = none), a gold no light, sun or shadow touches,
    /// and <c>uLitShare</c>, the share of its lit color the draw keeps (1 = all). Whoever sets them puts them back to zero
    /// and 1 after its draws, so a draw that sets neither shows neither.</summary>
    internal void SetDrawFilter(Vector4 gold, float litShare)
    {
        if (gold != _drawGold)
        {
            worldShader.SetUniform(_locGold, gold);
            _drawGold = gold;
        }
        if (litShare == _drawLitShare) return;
        worldShader.SetUniform(_locLitShare, litShare);
        _drawLitShare = litShare;
    }

    /// <summary>Switches the plain world program to the instanced entity draws (<see cref="EntityInstanceBatch"/>): its
    /// vertex stage then reads the model, MVP, light, alpha and look of each draw from <see cref="EntityInstances"/>
    /// and ignores the per-draw uniforms. Whoever switches it on switches it off after its last instanced draw.</summary>
    internal void SetInstanced(bool on) => worldShader.SetUniform(_locInstanced, on ? 1 : 0);

    /// <summary>The plain world program's <c>uAlpha</c>, written only when it changes. Every writer of it goes through
    /// here, so the cached value never drifts from the program's.</summary>
    internal void SetDrawAlpha(float alpha)
    {
        if (alpha == _drawAlpha) return;
        worldShader.SetUniform(_locAlpha, alpha);
        _drawAlpha = alpha;
    }

    /// <summary>Set around the draw of a hot metal piece whose texture does not tell: an ingot carried as its block model
    /// samples the block atlas.</summary>
    internal bool HotDraw { get; set; }

    /// <summary>
    /// What glows in the coming plain-program draw (the shader's <c>uEmissiveMode</c>). A self-lit draw
    /// (<paramref name="selfLit"/>, <see cref="EntityLightSample.Glows"/>) glows whole at
    /// <see cref="PostProcessConfig.SelfLitEmissive"/>; otherwise it is read off the
    /// texture bound on unit 0, so no draw site has to say: the block atlas means the tile table (a
    /// falling block, a drop, a held block), a texture registered in <see cref="EmissiveTextures"/> (an
    /// item sprite, an entity skin) means its own mask on <see cref="EmissiveMaskUnit"/>, a hot metal piece's (or a draw
    /// under <see cref="HotDraw"/>) means the heat look, and anything
    /// else, or a unit 0 the cache no longer knows, means nothing.
    /// </summary>
    internal void SetDrawEmissive(bool selfLit)
    {
        var bound = Units.BoundTexture(0);
        var mode = 0;
        var mask = _whiteMask;
        var strength = PostProcessConfig.SelfLitEmissive;
        if (HotDraw || (bound != 0 && EmissiveTextures.IsHot(bound)))
        {
            mode = 3;
            worldShader.SetUniform(_locEmissiveStrength, PostProcessConfig.HotMetalEmissive);
        }
        else if (!selfLit && bound != 0 && bound == textureAtlas)
        {
            mode = 1;
        }
        else if (selfLit || (bound != 0 && EmissiveTextures.TryGet(bound, out mask, out strength)))
        {
            mode = 2;
            if (mask != _drawEmissiveMask)
            {
                gl.BindTextureUnit(EmissiveMaskUnit, mask);
                _drawEmissiveMask = mask;
            }
            worldShader.SetUniform(_locEmissiveStrength, strength);
        }
        if (mode == _drawEmissiveMode) return;
        worldShader.SetUniform(_locEmissiveMode, mode);
        _drawEmissiveMode = mode;
    }

    /// <summary>To call after a mask texture was deleted, which unbinds it: the next glowing draw binds its own again, though it
    /// may have been given the same name.</summary>
    internal void ForgetEmissiveMask() => _drawEmissiveMask = 0;

    /// <summary>The world light at <paramref name="world"/>, read from <see cref="LightSource"/>.</summary>
    internal EntityLightSample LightAt(Vector3 world) => EntityLight.Sample(LightSource, world);

    public void Dispose()
    {
        GpuTimer.LogQueryCounts();

        ui.Dispose();
        blockCubes.Dispose();
        itemMeshes.Dispose();
        Stations.Dispose();
        Crumble.Dispose();
        Players.Dispose();
        Chests.Dispose();
        Rails.Dispose();
        Wires.Dispose();
        Swarms.Dispose();
        Statues.Dispose();
        Fossils.Dispose();
        EntOaks.Dispose();
        Doors.Dispose();
        Bells.Dispose();
        Garden.Dispose();
        Channels.Dispose();
        FluidSplashes.Dispose();
        ShoreSheets.Dispose();
        Shores.Dispose();
        SealSlab.Dispose();
        Mobs.Dispose();
        worldShader.Dispose();
        _opaqueChunks.Shader.Dispose();
        _translucentChunks.Shader.Dispose();
        selectionShader.Dispose();
        breakShader.Dispose();
        shadowShader.Dispose();
        chunkShadowShader.Dispose();
        sunShader.Dispose();
        moonShader.Dispose();
        Occlusion.Dispose();
        Terrain.Dispose();
        gl.DeleteTexture(_moonTexture);
        gl.DeleteTexture(_sheetAtlas);
        gl.DeleteTexture(_whiteMask);
        _clouds?.Dispose();
        _cloudShadow?.Dispose();
        _skyDome?.Dispose();
        Screen.Dispose();
        _vignette?.Dispose();
        _leaves?.Dispose();
        _fire?.Dispose();
        _blockFire?.Dispose();
        _bubbles?.Dispose();
        _lavaBubbles?.Dispose();
        _footprints?.Dispose();
        _sliceTrails?.Dispose();
        _groundMarks?.Dispose();
        _spellBeams?.Dispose();
        _towerBeams?.Dispose();
        _spellSprites?.Dispose();
        _spriteParticles?.Dispose();
        _healthbars?.Dispose();
        _damageNumbers?.Dispose();
        _nameTags?.Dispose();
        _signTexts?.Dispose();
        _pedestalPlates?.Dispose();
        _dummySigns?.Dispose();
        _noticePips?.Dispose();
        _sunQuad.Dispose();
        gl.DeleteTexture(_sunTexture);
        gl.DeleteTexture(_breakProgressTexture);
        Shadows.Dispose();
        _nearShadow.Dispose(gl);
        _farShadow.Dispose(gl);
        Reflection.DeleteReflectionTarget();
        Targets.DeleteSceneCopy();
        Targets.DeleteRaysTarget();
        Targets.DeleteHdrTarget();
        Targets.DeleteUpscaleTarget();
        Selection.Dispose();
        Ghost.Dispose();
        ScanGlow.Dispose();
        GpuTimer.Dispose();
        // The chunks and LOD regions that hold slices in these pools are gone by now (the world
        // is torn down through World.SaveAndDispose before the render manager is disposed), so
        // freeing the buffers here cannot orphan a live slice.
        _chunkDraws.Dispose();
        EntityInstances.Dispose();
        OpaqueChunkGeometry.Dispose();
        TranslucentChunkGeometry.Dispose();
        LodGeometry.Dispose();
        gl.Dispose();
        _vulkan?.Dispose();
    }
}
