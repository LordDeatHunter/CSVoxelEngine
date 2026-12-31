using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Fossils;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Graphics;
using VoxelEngine.Interaction;
using VoxelEngine.Mires;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine;

/// <summary>
/// Everything the engine knows about one block, loaded from
/// <c>assets/data/blocks/&lt;group&gt;/&lt;name&gt;.json</c> by <see cref="ContentRegistry"/>. Instances are
/// created once at startup and never mutated afterwards (the few <c>internal set</c> members
/// are filled during the load/bake sequence, before any world thread exists), so meshing
/// threads can read them freely.
///
/// The static side is the hot-path view: plain arrays indexed by block id, so face culling and
/// AO cost an array read instead of a dictionary lookup.
/// </summary>
public sealed record BlockType
{
    /// <summary>Air is not a registered block; id 0 always means "nothing here".</summary>
    public const ushort Air = 0;

    /// <summary>Damage a block takes before it breaks; one hit deals the held tool's power.
    /// See <see cref="Mining"/>.</summary>
    public const float DefaultHardness = 5f;
    public const float DefaultFriction = 0.999f;

    /// <summary>Every registered block by id; null where no block owns that id. Like every per-id table here it
    /// holds 256 placeholder entries until <see cref="BlockTables.Allocate"/> sizes it to the loaded id count.</summary>
    public static BlockType?[] ById { get; internal set; } = new BlockType?[256];

    /// <summary>Light emitted by each block id (0-15), indexed like <see cref="ById"/>.</summary>
    public static byte[] Emission { get; internal set; } = new byte[256];

    /// <summary>Block-light palette slot of each block id's emitted color (0 = the default
    /// warm color), indexed like <see cref="ById"/>; see <see cref="BlockLightPalette"/>.</summary>
    public static byte[] LightSlot { get; internal set; } = new byte[256];

    /// <summary>Light emitted by each block id when it is man-made (a torch, a lamp), 0 for natural light
    /// (<c>light.natural</c>: glowing plants, crystals, lava) and for no light; the light that keeps hostile
    /// mobs from spawning (<c>PlacedLight</c>). Indexed like <see cref="ById"/>.</summary>
    public static byte[] ManMadeEmission { get; internal set; } = new byte[256];

    /// <summary>Whether voxel light travels through each block id; see Chunk's light passes.</summary>
    public static bool[] PassesLightById { get; internal set; } = new bool[256];

    /// <summary>Every registered block keyed by id, for code that enumerates types.</summary>
    public static IReadOnlyDictionary<ushort, BlockType> Types { get; internal set; } =
        new Dictionary<ushort, BlockType>();

    // Flat mirrors of the per-block flags the mesher asks about by neighbor id
    internal static bool[] SolidById = new bool[256];
    internal static bool[] CollidesByHitboxById = new bool[256];

    /// <summary>Per id, <see cref="Openable"/>: the loose-body sweep (<c>BoxSweep</c>) collides such a cell by its panel boxes.</summary>
    internal static bool[] OpenableById = new bool[256];
    /// <summary>Every block that stands only while a fight lasts (<see cref="IsFightSeal"/>).</summary>
    internal static ushort[] FightSealIds = [];
    internal static bool[] OccludesById = new bool[256];
    internal static bool[] CastsAoById = new bool[256];

    // Stack blocks whose solidity depends on their state byte (snow layers): the state at which
    // they become solid, or 0 when solidity is state-independent like every other block.
    internal static byte[] StackSolidStateById = new byte[256];

    // How fast the player moves through each block while inside it; 0 is a solid collider.
    internal static float[] MovementSpeedById = new float[256];
    internal static float[] FallSpeedById = new float[256];
    // Blocks a player body climbs instead of falling through (a rope)
    internal static bool[] ClimbableById = new bool[256];
    internal static float[] FrictionById = new float[256];

    // Natural pebble scatter density multiplier of each block as an exposed surface: 0 means
    // this surface never grows pebbles. See PebbleGenerator.
    internal static float[] PebbleWeightById = new float[256];

    // The stone pebble pile that scatters over each block as an exposed surface (0: none) and that scatter's density
    // multiplier. See PebbleGenerator.
    internal static ushort[] SurfacePebblePileById = new ushort[256];
    internal static float[] SurfacePebbleWeightById = new float[256];

    // Whether a sprinting footfall on the block kicks up dust (loose ground). See GroundDust.
    internal static bool[] FootstepDustById = new bool[256];

    // Whether a body landing on the block is sprung back up (a slime block, see PlayerPhysics).
    internal static bool[] BounceById = new bool[256];

    // Whether a body landing on the block takes no fall damage (a cloud block, see FallTracker).
    internal static bool[] SoftLandingById = new bool[256];

    // The top share of the cell a player body sinks into (0 = a plain collider), see SinkLayer.
    internal static float[] SinkById = new float[256];

    // How the block swallows a body (quicksand, deep mud); null is ordinary ground, see MireRules.
    internal static MireProfile?[] MireById = new MireProfile?[256];

    // Whether the block stops a line of sight (a punch, a throw check); a plant never does.
    internal static bool[] BlocksSightById = new bool[256];
    internal static bool[] UntargetableById = new bool[256];

    // What a body touching the block takes (a cactus, thorns); null is harmless.
    internal static ContactProfile?[] ContactById = new ContactProfile?[256];

    // What standing on the block burns off a player a second (magma); 0 is cool.
    internal static float[] HotGroundById = new float[256];

    // Whether the block is the reworked trees' wood (the tree_wood renderer), whose thickness
    // and parent direction live in the state byte. Read per voxel by the mesher's connection
    // test and per DDA step by the raycast, so flat like the other flags.
    internal static bool[] TreeWoodById = new bool[256];

    // Whether the block is solid and its model fills the whole cell, so every face is a full square: what a
    // supportFullFace block mounts on. Tree wood is answered by its state instead (HoldsFullFace).
    internal static bool[] FullCubeById = new bool[256];

    // Whether the tree wood belongs to a species whose trunk rim is "pixel": its outer shells
    // bevel their exposed corners (TreeWoodShape.RimBoxes). Set from the compiled tree species,
    // read per cell by the mesher, the raycast and body collision.
    internal static bool[] PixelRimById = new bool[256];

    // Whether the block is a pane (the pane renderer), which reaches arms toward neighboring
    // panes: read per neighbor by the pane emitter and the pane shape
    internal static bool[] PaneById = new bool[256];

    // Each pane's post, arm and rail dimensions (its "pane" JSON), null for every other block:
    // read per neighbor by the pane emitter and the pane shape, beside PaneById
    internal static PaneProfile?[] PaneProfileById = new PaneProfile?[256];

    // Each pipe's kind (its "pipe" JSON), None for every other block: read per neighbor by the pipe emitter, the pipe
    // shape and the pipe networks
    internal static PipeKind[] PipeKindById = new PipeKind[256];

    // Whether the binary greedy mesher may merge this block's faces: a plain full cube whose
    // six faces are the untransformed cube faces (see ModelBakeSteps.BakesGreedy). Anything
    // else goes through the per-quad scalar path.
    internal static bool[] GreedyById = new bool[256];

    /// <summary>What the greedy pass asks of a block and of the ones around it, in one byte (<see cref="CellTraits"/>).</summary>
    internal static CellTraits[] TraitsById = new CellTraits[256];

    // The fluid simulation asks these of every neighbor cell it looks at, so they get the
    // same flat-array treatment as the mesher's flags
    internal static bool[] FluidById = new bool[256];
    internal static bool[] ReplaceableById = new bool[256];

    // Whether a placement takes this block's own cell over instead of filling the neighbor
    // across the hit face (layered snow); only ever fires on a non-solid state.
    internal static bool[] ReplaceableByPlacementById = new bool[256];

    // Per-fluid simulation tuning (see BlockDefinition.FlowDefinition): ticks between updates,
    // sideways spread range, and whether adjacent sources multiply. Water's defaults.
    internal static byte[] FluidTickDivisorById = new byte[256];
    internal static byte[] FluidRangeById = new byte[256];
    internal static bool[] FluidInfiniteById = new bool[256];
    // What a body in a fluid meets (BlockDefinition.FlowDefinition): how fast it wades and swims (1 in water), and
    // whether the fluid is water to every rule that asks (it douses, cools, holds fish; lava and oil never wet)
    internal static float[] SwimSpeedById = new float[256];
    internal static bool[] WetsById = new bool[256];
    // Whether the fluid never moves (flow.still) and whether it restores what is petrified (flow.restores)
    internal static bool[] StillFluidById = new bool[256];
    internal static bool[] FrayingFluidById = new bool[256];
    internal static bool[] RestoresById = new bool[256];

    // Contact hardening: a fluid cell holding HardensTouchingId next to it becomes HardensToId
    // (lava beside water becomes cobblestone). Zero means the fluid never hardens.
    internal static ushort[] HardensToById = new ushort[256];
    internal static ushort[] HardensTouchingById = new ushort[256];

    // Fire and the status-effect block interaction (StatusEffectBlockRule): whether a block burns and how
    // (BlockFireManager), the solid a freezing effect turns a fluid source into, and the fluid a
    // thawing effect melts a block back into. Zero means the block never freezes or melts.
    internal static BurnProfile?[] BurnById = new BurnProfile?[256];
    // Whether a spell's shattering reaction (glass, ice) breaks the block away to air, where the world generated it
    internal static bool[] ShattersById = new bool[256];
    internal static ushort[] FreezesToById = new ushort[256];
    internal static ushort[] MeltsToById = new ushort[256];
    // How many cells over a block water stays hot (HotWater); zero for every block that heats nothing
    internal static byte[] HeatsWaterById = new byte[256];
    // The fluid a submerged plant's cell holds (kelp in water); zero for every other block
    internal static ushort[] SubmergedInById = new ushort[256];
    // A block a fluid stands in and flows through (its JSON floods, FloodedBlocks): the fluid it takes, how many state
    // values are its own, and the two ids it is, dry and flooded; zero for every other block
    internal static ushort[] FloodFluidById = new ushort[256];
    internal static byte[] FloodStatesById = new byte[256];
    internal static ushort[] FloodedIdById = new ushort[256];
    internal static ushort[] DryIdById = new ushort[256];

    // Blocks no gameplay path may remove (IsUnbreakable); only Chunk.CollapseWriteAt replaces one
    internal static bool[] UnbreakableById = new bool[256];

    // Blocks unbreakable while their structure stands (IsSiteLocked, ChunkManager.IsUnbreakableAt)
    internal static bool[] SiteLockedById = new bool[256];

    // Legacy authored marker on battle-tower bricks. Sky cover itself follows !PassesLightById.
    internal static bool[] CoversSkyById = new bool[256];

    /// <summary>The ids whose <see cref="CoversSkyById"/> is true, as a vectorized search set over a ushort
    /// id span (the chars are the ids reinterpreted; empty until the blocks load).</summary>
    internal static SearchValues<char> SkyCoverChars = SearchValues.Create(ReadOnlySpan<char>.Empty);

    /// <summary>Whether <paramref name="blocks"/> holds any <c>coversSky</c> block. Vectorized
    /// and allocation-free, so a whole chunk's ids are cheap to scan.</summary>
    internal static bool ContainsSkyCover(ReadOnlySpan<ushort> blocks) =>
        MemoryMarshal.Cast<ushort, char>(blocks).IndexOfAny(SkyCoverChars) >= 0;

    // Gravity checks run per block edit (not per voxel), but the flat shape keeps the
    // support test a single array read like the other per-id questions
    internal static bool[] FallsById = new bool[256];

    // The blocks the palette sweeps look for (PaletteSweep): every power block, every part of a multiblock whose anchor
    // is one, every pipe, every lantern (LanternManager), every wasp nest's heart (WaspNests). A chunk holding one joins its map's sweep index (ChunkMap.Swept) as the id is written
    internal static bool[] SweptById = new bool[256];

    /// <summary>String id: the block's file name under <c>assets/data/blocks</c>.</summary>
    public required string Name { get; init; }

    /// <summary>Display name for inventory rows and preview headings.</summary>
    public required string DisplayName { get; init; }

    /// <summary>What a cell of the block with state byte <paramref name="state"/> is called: its stage's name
    /// (<see cref="StageNames"/>, a stage past the last taking the last), else <see cref="DisplayName"/>.</summary>
    public string DisplayNameFor(byte state) =>
        StageNames is { } names ? names[Math.Min(state, names.Length - 1)] : DisplayName;

    /// <summary>What the block does, from its JSON <c>description</c>, shown on its item's tooltip; null for most blocks.</summary>
    public string? Description { get; init; }

    /// <summary>The Codex Arcana's deeper text about the block, from its JSON <c>lore</c>; null for most blocks.</summary>
    public string? Lore { get; init; }

    /// <summary>Whether the Field Guide lists and counts the block's item: its JSON <c>guide</c>, and never a chest that
    /// rolls loot, which only a dungeon sets up.</summary>
    public bool InGuide { get; init; } = true;

    /// <summary>Id assigned at load; what chunk storage holds.</summary>
    public required ushort Id { get; init; }

    /// <summary>Sound group played when this block is mined or hit (see <see cref="SfxManager"/>),
    /// resolved from the block's <c>sfx</c> JSON and defaulting to
    /// <see cref="SfxLibrary.DefaultGroup"/>.</summary>
    public string Sfx { get; init; } = SfxLibrary.DefaultGroup;

    /// <summary>Sound group played where this block is set down or lands after a fall: its <c>placeSfx</c> JSON, else
    /// the place group of its hit material (<see cref="BlockSounds.PlaceGroupFor"/>).</summary>
    public string PlaceSfx { get; init; } = BlockSounds.PlaceGroupFor(SfxLibrary.DefaultGroup);

    /// <summary>Sound group played where this block breaks: its <c>breakSfx</c> JSON, else the break group of its hit
    /// material (<see cref="BlockSounds.BreakGroupFor"/>).</summary>
    public string BreakSfx { get; init; } = BlockSounds.BreakGroupFor(SfxLibrary.DefaultGroup);

    /// <summary>The place group of a block id, null for air or an unknown id.</summary>
    public static string? PlaceSfxOf(ushort blockId) => ById[blockId]?.PlaceSfx;

    /// <summary>The break group of a block id, null for air or an unknown id.</summary>
    public static string? BreakSfxOf(ushort blockId) => ById[blockId]?.BreakSfx;

    /// <summary>Sound group played where a body lands on this block after a fall: its <c>landSfx</c> JSON, else the
    /// land group of its hit sound's material (<see cref="BlockSounds.LandGroupFor"/>).</summary>
    public string LandSfx { get; init; } = BlockSounds.LandGroupFor(SfxLibrary.DefaultGroup);

    /// <summary>The landing group of a block id, null for air or an unknown id.</summary>
    public static string? LandSfxOf(ushort blockId) => ById[blockId]?.LandSfx;

    /// <summary>Sound group played where this block is put into a station (a log into a hearth, stone into a quern):
    /// its <c>insertSfx</c> JSON, else the insert group of its hit sound's material
    /// (<see cref="BlockSounds.InsertGroupFor"/>).</summary>
    public string InsertSfx { get; init; } = BlockSounds.InsertGroupFor(SfxLibrary.DefaultGroup);

    /// <summary>Sound group of the footstep an entity walking over this block makes (see <see cref="Footsteps"/>): its
    /// <c>stepSfx</c> JSON, else the step group of its hit sound's material (<see cref="BlockSounds.StepGroupFor"/>); null
    /// for silence.</summary>
    public string? StepSfx { get; init; }

    /// <summary>The footstep group of a block id, null for air, an unknown id or a silent block.</summary>
    public static string? StepSfxOf(ushort blockId) => ById[blockId]?.StepSfx;

    /// <summary>How clearly a footprint shows on this block (0..1).</summary>
    public float FootprintVisibility { get; init; } = FootprintConfig.DefaultVisibility;

    /// <summary>Seconds a footprint on this block lasts.</summary>
    public float FootprintPersistence { get; init; } = FootprintConfig.DefaultPersistenceSeconds;

    /// <summary>The footprint tier of a block id; the faint default for air or an unknown id.</summary>
    public static void FootprintOf(ushort blockId, out float visibility, out float persistence)
    {
        var type = ById[blockId];
        visibility = type?.FootprintVisibility ?? FootprintConfig.DefaultVisibility;
        persistence = type?.FootprintPersistence ?? FootprintConfig.DefaultPersistenceSeconds;
    }

    /// <summary>Damage this block takes before breaking; one hit deals the held tool's power.</summary>
    public float Hardness { get; init; } = DefaultHardness;

    /// <summary>How many times its own block damage a blade (<see cref="Interaction.Mining.IsBlade"/>) deals the block per hit (a cobweb
    /// cuts fast with a sword); 1 for most blocks. See <see cref="Interaction.Mining.BlockDamage(Items.Item?, ushort, float)"/>.</summary>
    public float BladeFactor { get; init; } = 1f;

    /// <summary>What the block hatches when it breaks (a spider egg sac's spiders), or null for nearly every block.</summary>
    public Content.Blocks.HatchProfile? Hatch { get; init; }

    /// <summary>How many wasps live in the block (a paper nest's heart), 0 for another part of a nest, null for any other
    /// block.</summary>
    public int? WaspNest { get; init; }

    /// <summary>Whether the <see cref="Tools"/> gate refuses hits from the wrong tool kind or a
    /// tool below the required power; false lets any tool or bare hand mine it.</summary>
    public bool RequiresTool { get; init; }

    /// <summary>Tool tag name to minimum power the held item must provide, or null when the
    /// block sets none. Its tags name the block's right tools (<see cref="MiningTools"/>); its tiers are read only while
    /// <see cref="RequiresTool"/> is set; see <see cref="Mining"/>.</summary>
    public IReadOnlyDictionary<string, float>? Tools { get; init; }

    /// <summary>The tool kinds that are this block's right tools: tag names, or <see cref="Interaction.Mining.BladeTool"/>
    /// for any blade. A right tool mines it with its own damage and pace, anything else like a bare hand; its
    /// <see cref="Tools"/> table when it has one, else the kinds of its hit sound (<see cref="Content.Blocks.MiningToolRules"/>).
    /// Empty when nothing is (soil, sand, snow). Not a gate: that is <see cref="RequiresTool"/>.</summary>
    public IReadOnlyList<string> MiningTools { get; init; } = [];

    /// <summary>Whether the block collides with bodies.</summary>
    public bool Solid { get; init; } = true;

    /// <summary>
    /// How fast the player moves through this block, 0..1. <c>0</c> (the default) is a solid
    /// collider; a positive value makes the block passable and scales the player's speed while
    /// the body overlaps it (leaves <c>0.75</c>), with <c>1</c> passable at full speed.
    /// </summary>
    public float MovementSpeed { get; init; }

    /// <summary>The fastest a player body overlapping this pass-through block falls, blocks per second; 0 (the default)
    /// holds no fall. See <see cref="FallSpeedOf"/>.</summary>
    public float FallSpeed { get; init; }
    public float Friction { get; init; } = DefaultFriction;

    /// <summary>
    /// Density multiplier (0..1) for the natural pebble scatter when this block is the exposed
    /// surface under the pebble cell; <c>0</c> means this surface never grows pebbles. See
    /// <see cref="PebbleGenerator"/>.
    /// </summary>
    public float PebbleWeight { get; init; }

    /// <summary>The stone pebble pile that scatters over this block as an exposed surface, 0 for none; resolved after
    /// every block loads. See <see cref="PebbleGenerator"/>.</summary>
    public ushort SurfacePebblePileId { get; internal set; }

    /// <summary>Density multiplier (0..1) of the stone pebble scatter over this surface.</summary>
    public float SurfacePebbleWeight { get; internal set; }

    /// <summary>A pebble pile's second rock: the item that adds one (the flint pile's obsidian), 0 for a pile of one
    /// rock. Resolved once the items are loaded.</summary>
    public ushort PileSecondaryItemId { get; internal set; }

    /// <summary>The block whose tile draws a pile's second rock, 0 for a pile of one rock.</summary>
    public ushort PileSecondaryTileId { get; internal set; }

    /// <summary>Whether this pebble pile mixes in a second rock (<see cref="PileSecondaryItemId"/>).</summary>
    public bool HasPileSecondary => PileSecondaryItemId != 0;

    /// <summary>Whether the block is loose ground (sand, snow, dirt, gravel) a sprinting player kicks
    /// a puff of dust off at every footfall; see <see cref="GroundDust"/>.</summary>
    public bool FootstepDust { get; init; }

    /// <summary>Whether the block's top tile shows the sand wind ripples (<c>windRipples</c>); the renderer
    /// hands the shader those tiles (<see cref="Effects.Surfaces.SandRipple"/>).</summary>
    public bool WindRipples { get; init; }

    /// <summary>Whether the block springs a landing body back up (a slime block); see
    /// <see cref="PlayerConfig.SlimeBlockBounceRestitution"/>. Read through
    /// <see cref="BouncesAt"/>.</summary>
    public bool Bounces { get; init; }

    /// <summary>Whether a body landing on the block takes no fall damage (a cloud block). Read
    /// through <see cref="SoftLandingAt"/>.</summary>
    public bool SoftLanding { get; init; }

    /// <summary>The top share of the cell a player body sinks into slowly (0 for a plain collider);
    /// see <see cref="VoxelEngine.Player.SinkLayer"/>. Read through <see cref="SinkOf"/>.</summary>
    public float Sink { get; init; }

    /// <summary>Whether the block stops a line of sight (a punch, a throw check); a plant never
    /// does. Read through <see cref="BlocksSightAt"/> by the sight-only ray walk.</summary>
    public bool BlocksSight { get; init; } = true;

    /// <summary>Whether the block is a flower in bloom that nectar feeders visit (its file's <c>nectar</c>).</summary>
    public bool Nectar { get; init; }

    /// <summary>Whether mining the block now and then turns up an earthworm (its file's <c>worms</c>).</summary>
    public bool Worms { get; init; }

    /// <summary>Whether the crosshair can aim at the block (false: every ray walks through it, a temporary web). Read
    /// through <see cref="TargetableAt"/>.</summary>
    public bool Targetable { get; init; } = true;

    /// <summary>What a body touching this block takes (its file's <c>contactDamage</c>: a cactus, thorns); null is
    /// harmless. Read through <see cref="ContactOf"/>.</summary>
    public ContactProfile? Contact { get; init; }

    /// <summary>The damage a second this block burns off a player standing on it (its file's <c>hotGround</c>: magma, ember
    /// crystal); 0 is cool. Read through <see cref="HotGroundOf"/>.</summary>
    public float HotGround { get; init; }

    /// <summary>Whether the block hides a neighboring full cube's face. Defaults to "the baked
    /// model is a full cube and it is not cutout", so it is only known after baking.</summary>
    public bool OccludesNeighbors { get; internal set; }

    /// <summary>Whether faces are also culled against a neighbor of the same block (glass).</summary>
    public bool CullSelf { get; init; }

    /// <summary>Whether the block darkens neighboring faces via ambient occlusion. Defaults to
    /// <see cref="Solid"/>.</summary>
    public bool CastsAmbientOcclusion { get; internal set; }

    /// <summary>Alpha-tested texture (leaves); forces <see cref="OccludesNeighbors"/> off, or a
    /// face culled behind it becomes an X-ray window through the texture's holes.</summary>
    public bool Cutout { get; init; }

    /// <summary>Drawn blended in the sorted translucent pass together with the fluids;
    /// forces <see cref="OccludesNeighbors"/> off.</summary>
    public bool Translucent { get; init; }

    /// <summary>A translucent block that draws its front faces only, a tinted solid volume (ice):
    /// its quads carry <see cref="Vertex.OneSidedAlpha"/> and the world fragment discards their back
    /// faces, which the translucent pass otherwise keeps (glass, a water surface seen from below).</summary>
    public bool OneSided { get; init; }

    /// <summary>Whether the vertex shader gives this block the leaf-wind sway.</summary>
    public bool Sway { get; init; }

    /// <summary>
    /// A swaying block whose model is not a full cube is a plant rooted in the ground (tall
    /// grass, a shrub, a flower): its roots stay put and only the upper part moves, so the mesher
    /// eases each vertex's sway weight from 0 at <see cref="SwayBaseY"/> to 1 at
    /// <see cref="SwayTopY"/> (<see cref="SwayWeightAt"/>). False for canopy leaves, full cubes that
    /// sway uniformly. Set in <c>ContentRegistry.BakeModels</c>; a two-cell plant's halves share
    /// one span from the lower base to the upper tip, so the base/top may lie outside the cell
    /// (<c>ModelBakeSteps.ChainStackedSway</c>).
    /// </summary>
    public bool SwaysFromRoot { get; internal set; }

    /// <summary>Lowest vertex Y of the baked model in cell space, where a rooted plant's sway is 0.</summary>
    public float SwayBaseY { get; internal set; }

    /// <summary>Highest vertex Y of the baked model in cell space, where a rooted plant's sway is full.</summary>
    public float SwayTopY { get; internal set; }

    /// <summary>
    /// The sway weight of a vertex at cell-space height <paramref name="cellY"/>: 1 on every
    /// swaying block that is not rooted (leaves), and on a rooted plant the eased (quadratic)
    /// fraction of the way from the model's own base to its own top, so a vertex on the cell's top
    /// edge reads 1 rather than the 0 a bare <c>fract(y)</c> would give it. A plant hanging from the cell above
    /// (<see cref="SupportAbove"/>) is rooted at its top, so its weight grows downward instead.
    /// </summary>
    public float SwayWeightAt(float cellY)
    {
        if (!SwaysFromRoot) return 1f;
        var fromBase = MathUtils.InverseLerp(SwayBaseY, SwayTopY, cellY);
        return MathUtils.EaseInQuad(SupportAbove ? 1f - fromBase : fromBase);
    }

    /// <summary>
    /// Which faces wear a climate-tinted tile and from which palette (grass, leaves), or null when
    /// every face is drawn as the model says. Set in <c>ContentRegistry.BakeModels</c>, and only
    /// ever non-null on a block that bakes greedy (<see cref="IsGreedy"/>), so both mesh paths may
    /// treat its faces as plain cube faces. <see cref="FaceTiles"/> keep the default colored
    /// tiles, which is what icons, drops and the held block wear.
    /// </summary>
    public BiomeTintFaces? BiomeTint { get; internal set; }

    /// <summary>
    /// Climate palette for a sub-cell model block whose file declared <c>modelTint</c>, or null.
    /// Unlike <see cref="BiomeTint"/>'s per-face tiles, this tints every quad of the block's own
    /// model in place (shade * the palette's field, bit 4 set). Set in
    /// <c>ModelBakeSteps.ResolveModelTints</c>.
    /// </summary>
    public BiomeTintPalette? ModelBiomeTint { get; internal set; }

    /// <summary>Whether the canopy faces of this leaf block carry a bushy fringe quad
    /// (<see cref="FringeTile"/>, <c>LeafFringe</c>). Set in <c>ModelBakeSteps.ResolveFringes</c>.</summary>
    public bool HasFringe { get; internal set; }

    /// <summary>Atlas slice of the sparse fringe tile; meaningful only when <see cref="HasFringe"/>.</summary>
    public ushort FringeTile { get; internal set; }

    /// <summary>Whether long blades hang off the block's top edge in front of its open sides (<see cref="SkirtTile"/>,
    /// <c>GrassSkirt</c>). Set in <c>ModelBakeSteps.ResolveSkirts</c>.</summary>
    public bool HasSkirt { get; internal set; }

    /// <summary>Atlas slice of the hanging blades; meaningful only when <see cref="HasSkirt"/>.</summary>
    public ushort SkirtTile { get; internal set; }

    /// <summary>Whether the block spreads onto the tops of the blocks beside it (<c>TopSpread</c>).</summary>
    public bool Spreads => SpreadTiles.Length > 0;

    /// <summary>Atlas slices of the block's sheet (<see cref="EdgeSheets"/>) by <see cref="SpreadIndex"/>: what a block
    /// wears that has this one in that direction, this one's own top in the middle. Empty for a block that spreads none.
    /// Set in <c>ModelBakeSteps.ResolveSpreads</c>.</summary>
    public ushort[] SpreadTiles { get; internal set; } = [];

    /// <summary>Which block lies on which: one never spreads onto a block of a higher rank, and between two of one rank
    /// their positions decide (<c>TopSpread</c>). 0 for a block that spreads none, which takes every other's.</summary>
    public float SpreadRank { get; internal set; }

    /// <summary>One flag per block id this one may spread onto, null for all of them (<c>SpreadTargets</c>). Set in
    /// <c>ModelBakeSteps.ResolveSpreads</c>.</summary>
    internal bool[]? SpreadTargets { get; set; }

    /// <summary>Whether this block's white- or blacklist lets it spread onto block <paramref name="id"/>.</summary>
    internal bool MaySpreadOnto(ushort id) => SpreadTargets == null || SpreadTargets[id];

    /// <summary>Where <see cref="SpreadTiles"/> holds the tile of a block with this one that way (-1, 0 or 1 each).</summary>
    internal static int SpreadIndex(int towardX, int towardZ) => (towardX + 1) * 3 + towardZ + 1;

    /// <summary>What grows out of the block's open faces (<c>FaceCluster</c>): the spikes of a crystal, the rocks of an ore
    /// or, for most blocks, nothing. Set in <c>ModelBakeSteps.ResolveClusters</c>.</summary>
    public ClusterShape Cluster { get; internal set; }

    /// <summary>Whether anything grows out of the block's open faces (<see cref="Cluster"/>).</summary>
    public bool HasCluster => Cluster != ClusterShape.None;

    /// <summary>Atlas slice of the cluster's facets; meaningful only when <see cref="HasCluster"/>.</summary>
    public ushort ClusterTile { get; internal set; }

    /// <summary>The tint of the sparkles off the block's crystals (<c>shine</c> in the JSON), 0..1; white by default.</summary>
    public System.Numerics.Vector3 Shine { get; internal set; } = System.Numerics.Vector3.One;

    /// <summary>
    /// Bit f set (<see cref="Chunks.Chunk.CubeFaces"/> order) when this greedy block's face f casts a solid
    /// shadow: an opaque, non-swaying cube face whose every quad's tile is fully opaque
    /// (<see cref="Graphics.TextureAtlas.TileOpaque"/>), so the shadow pass's alpha test passes on every texel and
    /// the shadow caster mesh may merge it with any other such face, whatever its texture, tint, AO or light
    /// (<c>ShadowCasterMesh</c>). Set in <c>ModelBakeSteps.ResolveSolidCasterFaces</c>.
    /// </summary>
    public byte SolidCasterFaces { get; internal set; }

    /// <summary>A fully opaque atlas slice the merged shadow caster quads sample, so their alpha test always
    /// passes. Set with <see cref="SolidCasterFaces"/>.</summary>
    internal static ushort SolidCasterTile { get; set; }

    // One flag per atlas slice: whether some block wears it as its FringeTile or SkirtTile. Set in
    // ModelBakeSteps.ResolveFringes and ResolveSkirts.
    internal static bool[] FringeLayers { get; set; } = [];

    // One flag per atlas slice: whether a block lays it on the one beside it (SpreadTiles but the middle one). Set in
    // ModelBakeSteps.ResolveSpreads.
    internal static bool[] SpreadLayers { get; set; } = [];

    /// <summary>Whether atlas slice <paramref name="layer"/> is a tile some block spreads (<see cref="Spreads"/>).</summary>
    internal static bool IsSpreadLayer(ushort layer) => layer < SpreadLayers.Length && SpreadLayers[layer];

    /// <summary>Whether atlas slice <paramref name="layer"/> is some block's <see cref="FringeTile"/> or
    /// <see cref="SkirtTile"/>, so a quad on it is a leaf fringe fin or a grass skirt (<c>ShadowCasterMesh.Compose</c> lays those out as their own range).</summary>
    internal static bool IsFringeLayer(ushort layer) => layer < FringeLayers.Length && FringeLayers[layer];

    /// <summary>
    /// How reflective the block's surface is, or null for the ordinary diffuse blocks (all but
    /// the ores). The renderer never reads this per block: <see cref="TileMaterials"/> spreads it
    /// across the block's <see cref="FaceTiles"/> and <see cref="ClusterTile"/> at bake time and the shader looks it up by
    /// atlas slice, which is what keeps the feature off the vertex entirely.
    /// </summary>
    public TileMaterial? Material { get; init; }

    /// <summary>
    /// How strongly the block's textures glow on their own, and on which tiles, or null for a block
    /// that does not glow. Like <see cref="Material"/> the renderer never reads it per block:
    /// <see cref="TileMaterials"/> folds it into the per-tile table at bake time.
    /// </summary>
    public BlockEmissive? Emissive { get; init; }

    /// <summary>Light this block emits, 0-15.</summary>
    public byte LightEmission { get; init; }

    /// <summary><see cref="BlockLightPalette"/> slot of the emitted light's color; 0 is the default.</summary>
    public byte LightColorSlot { get; init; }

    /// <summary>Whether the emitted light is natural (<c>light.natural</c>), which never keeps mobs from spawning.</summary>
    public bool NaturalLight { get; init; }

    /// <summary>Where the block's flame burns (its JSON <c>flame</c>), cell-local 0..1, one point per
    /// horizontal facing for a <see cref="HasHorizontalFacing"/> block (indexed by the state byte's low
    /// two bits) and a single point otherwise; null for a block with no flame. See <see cref="FlamePointAt"/>.</summary>
    public System.Numerics.Vector3[]? FlamePoints { get; init; }

    /// <summary>The cell-local flame point of this block standing with <paramref name="state"/>, or
    /// null when it has no flame.</summary>
    public System.Numerics.Vector3? FlamePointAt(byte state) =>
        FlamePoints is { } points ? points[points.Length == 4 ? state & 3 : 0] : null;

    /// <summary>The middle of the front a sign is written on (its JSON <c>signFace</c>), cell-local 0..1, one point per
    /// horizontal facing; null for every other block. See <see cref="Simulation.Signs.SignManager"/>.</summary>
    public System.Numerics.Vector3[]? SignFaces { get; init; }

    /// <summary>Whether players write on it.</summary>
    public bool IsSign => SignFaces != null;

    /// <summary>The cell-local middle of the writing of this sign standing with <paramref name="state"/>, or null for a
    /// block that is no sign.</summary>
    public System.Numerics.Vector3? SignFaceAt(byte state) => SignFaces?[state & 3];

    /// <summary>Whether voxel light travels through it; defaults to "not a full cube".</summary>
    public bool PassesLight { get; internal set; }

    /// <summary>Which geometry emitter turns this block into chunk vertices.</summary>
    public BlockRenderer Renderer { get; init; } = BlockRenderer.Model;

    /// <summary>A <see cref="BlockRenderer.Pane"/> block's post, arm and rail dimensions (its
    /// <c>pane</c> JSON, <see cref="PaneProfile.Default"/> when it wrote none); null for every
    /// other renderer.</summary>
    public PaneProfile? Pane { get; init; }

    /// <summary>What a <see cref="BlockRenderer.Pipe"/> block carries (its <c>pipe</c> JSON); <see cref="PipeKind.None"/>
    /// for every other renderer.</summary>
    public PipeKind Pipe { get; init; }

    /// <summary>Block filling the non-anchor cells of this multiblock's volume, or
    /// 0 when the block is not a <see cref="BlockRenderer.Multiblock"/> anchor. Resolved after
    /// every block is loaded, since the part's own file may come later alphabetically.</summary>
    public ushort MultiblockPartId { get; internal set; }

    /// <summary>What this multiblock anchor's structure is built of, cell by cell (its <c>multiblock</c> object), which
    /// every structure rule and the turn of its model read; null when the block is not a multiblock anchor. Resolved with
    /// <see cref="MultiblockPartId"/>.</summary>
    public MultiblockPattern? Multiblock { get; internal set; }

    /// <summary>The found part this multiblock anchor needs fitted before its blocks become it (the alloy
    /// furnace's crucible, the bloomery's tuyere): conversion takes it from the hand and a revert hands it back. Null when
    /// a bare hand builds it.</summary>
    public StationFitting? MultiblockFitting { get; init; }

    /// <summary>The anchor this <see cref="BlockRenderer.MultiblockPart"/> block fills the volume of, or 0 for
    /// every other block. Resolved with <see cref="MultiblockPartId"/>.</summary>
    public ushort MultiblockAnchorId { get; internal set; }

    /// <summary>The shape of this multiblock anchor's structure cut up per cell (its <c>multiblock.boxes</c>,
    /// see <see cref="MultiblockBoxes"/>): indexed by facing, then by cell; null when the anchor declares none
    /// and every cell stays a full cube.</summary>
    public BlockHitbox[][][]? MultiblockCellBoxes { get; init; }

    /// <summary>The model of a long multiblock anchor's structure cut up per cell (<see cref="MultiblockSlices"/>): indexed
    /// by facing, then by cell, each piece measured from its own cell. Null for every other structure, whose anchor draws
    /// the whole of it.</summary>
    public BakedModel[][]? MultiblockCellModels { get; internal set; }

    /// <summary>What this multiblock anchor is as a museum pedestal (its <c>pedestal</c> object), or null.</summary>
    public PedestalProfile? Pedestal { get; init; }

    /// <summary>What a placement this block is in the way of tells the player (<c>placementRefusal</c>), or null.</summary>
    public string? PlacementRefusal { get; init; }

    /// <summary>The kiln profile of this multiblock anchor (its <c>kiln</c> object), or null when
    /// it is not a kiln. A kiln holds fuel, can be lit and is swept for structural damage. Only
    /// ever set on a <see cref="BlockRenderer.Multiblock"/> block.</summary>
    public KilnProfile? Kiln { get; init; }

    /// <summary>What the block does in a power network (its <c>power</c> object), or null when it is no power block. A
    /// power block spins about its axis as a whole, drawn by the power pass (<c>PowerManager</c>).</summary>
    public PowerProfile? Power { get; init; }

    /// <summary>What the block does in an electric network, or null (docs/agents/electricity.md).</summary>
    public ElectricProfile? Electric { get; init; }

    /// <summary>The blocks of an electric lamp from dark to bright, on each of them; empty for any other block.</summary>
    public ushort[] LampLevels { get; internal set; } = [];

    /// <summary>Whether the block is held as separate instances, each with contents of its own (a lantern's fuel, a
    /// battery's charge, what is in a filled barrel), rather than as a counted stack.</summary>
    public bool KeepsContents => Lantern || Electric is { Kind: ElectricKind.Battery } || FilledFormOf != 0;

    /// <summary>The bloomery profile of this multiblock anchor (its <c>bloomery</c> object), or null when it is not a
    /// bloomery. Only ever set on a <see cref="BlockRenderer.Multiblock"/> block.</summary>
    public BloomeryProfile? Bloomery { get; init; }

    /// <summary>The coke oven profile of this multiblock anchor (its <c>cokeOven</c> object), or null when it is no coke
    /// oven.</summary>
    public CokeOvenProfile? CokeOven { get; init; }

    /// <summary>The work station profile of this block (its <c>workstation</c> object: an anvil, a fleshing beam, a
    /// leather table), or null when it is none (<see cref="Simulation.WorkStations.WorkStationManager"/>).</summary>
    public WorkStationProfile? WorkStation { get; init; }

    /// <summary>The upgrades this crafting station can carry (its <c>upgrades</c> list: a workbench's saw and jaw), in
    /// state-bit order; empty for a block that takes none. A two-cell station's side half reads its main half's.</summary>
    public StationUpgrade[] Upgrades { get; init; } = [];

    /// <summary>The barrel profile of this block (its <c>barrel</c> object), or null when it is no barrel
    /// (<see cref="Simulation.Barrels.BarrelManager"/>).</summary>
    public BarrelProfile? Barrel { get; init; }

    /// <summary>The barrel this block's item is with something in it (<c>filledFormOf</c>), which is what setting it down
    /// places; 0 for any other block.</summary>
    public ushort FilledFormOf { get; init; }

    /// <summary>The drying rack profile of this block (its <c>drying</c> object), or null when it is no rack
    /// (<see cref="Simulation.Drying.DryingRackManager"/>).</summary>
    public DryingProfile? Drying { get; init; }

    /// <summary>The arcana work this block is (its <c>arcanaWork</c> object: an alembic's lower half or an orb table), or
    /// null (<see cref="Simulation.Arcana.ArcanaWorks"/>).</summary>
    public ArcanaWorkProfile? ArcanaWork { get; init; }

    /// <summary>What this block does as a station a hand or a shaft turns (its <c>handStation</c>: a quern, a spinning
    /// wheel, a loom), or null (<see cref="Simulation.QuernManager"/>).</summary>
    public HandStationKind? HandStation { get; init; }

    /// <summary>Whether this block is a bloomery's bellows (its <c>bellows</c> flag): a body landing on it beside a
    /// lit bloomery's tuyere heats that bloomery (<see cref="Simulation.Smithing.BloomeryManager.PressBellows"/>).</summary>
    public bool IsBellows { get; init; }

    /// <summary>Whether this block is a cell of a Lost Garden's gate (its <c>withers</c> flag): a hand on it asks the gate
    /// to open (<see cref="Simulation.Garden.GardenManager.UseGate"/>), and while it withers it is out of the chunk mesh
    /// (<see cref="ChunkManager.SwingingCells"/>) and drawn moving, so it never joins the greedy pass.</summary>
    public bool Withers { get; init; }

    /// <summary>Whether this block moves in its cell (its <c>movesInPlace</c> flag: a turning tile of the root channels, the
    /// root as it comes to life): while it does it is out of the chunk mesh (<see cref="ChunkManager.SwingingCells"/>) and
    /// drawn by the pass that moves it, so it never joins the greedy pass.</summary>
    public bool MovesInPlace { get; init; }

    /// <summary>Whether this block is a bell (its <c>bell</c> flag): a right-click strikes it
    /// (<see cref="Interaction.BellInteraction"/>) and it swings and sounds on every side
    /// (<see cref="Simulation.Bells.BellSwings"/>).</summary>
    public bool IsBell { get; init; }

    /// <summary>Whether this block shuts a doorway while a fight lasts (its <c>fightSeal</c> flag): while it moves it is out of
    /// the chunk mesh (<see cref="ChunkManager.SwingingCells"/>), so it never joins the greedy pass, and no save holds one
    /// (<see cref="Chunks.FightSealFilter"/>).</summary>
    public bool IsFightSeal { get; init; }

    /// <summary>Whether this block is a fluid outlet (its <c>fluidOutlet</c> flag): a fluid pipe delivers a source into it
    /// and it pours that source into the cell under it (<see cref="Simulation.Logistics.FluidPipeManager"/>).</summary>
    public bool FluidOutlet { get; init; }

    /// <summary>Whether block <paramref name="blockId"/> is a fluid outlet (<see cref="FluidOutlet"/>).</summary>
    public static bool IsFluidOutlet(ushort blockId) => ById[blockId]?.FluidOutlet == true;

    /// <summary>Whether this block is a smeltery's faucet (its <c>faucet</c> flag): set against an alloy furnace, a
    /// right-click pours the furnace's picked metal into the cast mold under it
    /// (<see cref="Interaction.SmelteryInteractions"/>).</summary>
    public bool IsFaucet { get; init; }

    /// <summary>The chest profile of this block (its <c>chest</c> object), or null when it is not a chest. A chest is a
    /// block entity: it holds stacks, spills them when it breaks and, for a ruin chest, rolls its loot on first use.</summary>
    public ChestProfile? Chest { get; init; }

    /// <summary>Whether this block owns individual lantern fuel/storage.</summary>
    public bool Lantern { get; init; }

    /// <summary>Whether this block is a crucible or bucket standing on the ground, whose vessel and contents
    /// <c>StandingCrucibleManager</c> holds.</summary>
    public bool CrucibleStand { get; init; }

    /// <summary>Whether this block is a buffer stop, which throws back a cart that reaches the end of track at it.</summary>
    public bool RailBuffer { get; init; }

    /// <summary>Whether this block is a spell builder station (the spell table): a right-click
    /// with a staff in hand opens the spell builder UI client-side. It has no block entity and
    /// keeps no state of its own.</summary>
    public bool SpellBuilder { get; init; }

    /// <summary>Whether this block is a waystone: discovered by a right-click, a teleport destination once
    /// discovered. Its name, first discoverer and lost flag live in <see cref="Simulation.Waystones.WaystoneVisits.Registry"/>, created on first
    /// use; the block keeps no state of its own.</summary>
    public bool Waystone { get; init; }

    /// <summary>The pattern this waystone's generated name follows (its JSON <c>waystoneName</c>, <c>{name}</c> standing
    /// for the random part, see <see cref="Simulation.Waystones.WaystoneNames.Generate(System.Random, string?)"/>), or
    /// null for the plain random name.</summary>
    public string? WaystoneName { get; init; }

    /// <summary>Whether the block is a tree stump (<c>stump: true</c>): what a felled trunk leaves at its root, which takes a
    /// log on top.</summary>
    public bool IsStump { get; init; }

    /// <summary>For a tree-wood block, the stump block its natural trunk leaves at the root when cut above it
    /// (<c>wood.stump</c>), or 0 when it leaves none.</summary>
    public ushort StumpId { get; internal set; }

    /// <summary>For a tree-wood block, what a log of it splits into on a stump (<c>wood.split</c>), or null when it cannot be
    /// split.</summary>
    public LootTable? SplitLoot { get; init; }

    /// <summary>Axe blows it takes to split this log on a stump (<c>wood.splitHits</c> / <c>stumpLog.hits</c>).</summary>
    public int SplitHits { get; init; }

    /// <summary>For a tree-wood block, its tap holes (<c>wood.tapHole</c>), or null when it is never tapped.</summary>
    public TapHoleProfile? TapHole { get; init; }

    /// <summary>Atlas slice the cut face of this log wears while it is split on a stump (<c>splitFace</c>); meaningful
    /// only when <see cref="SplitLoot"/> is set. Set in <c>ModelBakeSteps.ResolveSplitFaces</c>.</summary>
    public ushort SplitFaceTile { get; internal set; }

    /// <summary>Whether this block, though not tree wood, stands on a stump like a log (<c>stumpLog</c>: a hollow log).</summary>
    public bool StandsOnStump { get; init; }

    /// <summary>
    /// The baked model pre-rotated to each of the four horizontal facings, indexed by facing 0..3
    /// (<c>[0]</c> is <see cref="BakedModel"/> itself, the authored north-facing bake), which the
    /// mesher picks by the state byte's low two bits. Null for every block but a
    /// <see cref="BlockRenderer.Multiblock"/> anchor (turned about its own volume, see
    /// <see cref="MultiblockShape.Rotate"/>) and a <see cref="HasHorizontalFacing"/> block
    /// (turned about its own cell, see <see cref="HorizontalFacing.RotateModel"/>).
    /// </summary>
    public BakedModel[]? RotatedModels { get; internal set; }

    /// <summary>
    /// How many units of this block stack in one cell, candle-style (pebbles hold up to 3,
    /// branch piles up to 4);
    /// 0 for an ordinary single-state block. The count lives in the chunk's state byte, where
    /// 0 means "untouched worldgen" (the generator's own default) and 1..StackMax is an
    /// explicit player-built pile. Never set on fluids (their state holds levels instead).
    /// </summary>
    public byte StackMax { get; init; }

    /// <summary><see cref="BlockRenderer.TreeWood"/> only: the share of <see cref="Hardness"/>
    /// the thinnest wood keeps, rising linearly to the full hardness at a full cube (see
    /// <see cref="Mining.HardnessOf"/>).</summary>
    public float TipHardness { get; init; } = 0.25f;

    /// <summary><see cref="BlockRenderer.TreeWood"/> only: the highest thickness code that ignores the
    /// tool gate and mines bare-handed (see <see cref="Mining.Refused"/>); -1 for none.</summary>
    public int HandMaxThickness { get; init; } = -1;

    /// <summary><see cref="BlockRenderer.TreeWood"/> only: the loot each thickness band rolls,
    /// ascending and starting at 0 (see <see cref="WoodLootBand.Select"/>). The default drops
    /// the block itself at every thickness.</summary>
    public WoodLootBand[] WoodLootBands { get; init; } = [new(0, null, true)];

    /// <summary><see cref="BlockRenderer.TreeWood"/> only: the table a girth shell of a wide trunk rolls in place of its
    /// thickness band (<c>wood.shellLoot</c>); null rolls the band like any cell.</summary>
    public LootTable? ShellLoot { get; init; }

    /// <summary>Whether the block gets an inventory slot and can be held.</summary>
    public bool HasItem { get; init; } = true;

    /// <summary>Whether the block pops (with its loot) when the block holding it up is removed:
    /// the block below, or for a <see cref="SupportAttached"/> block the one behind its front
    /// (see <see cref="BlockSupport"/>).</summary>
    public bool NeedsSupport { get; init; }

    /// <summary>The exclusive below-holder block, or 0 for the ordinary solid-holder rule.</summary>
    public ushort SupportBlockId { get; internal set; }

    /// <summary>The blocks a placement stacks on this one, bottom to top (a utility pole's upper parts); empty for
    /// most.</summary>
    public ushort[] RaisesIds { get; internal set; } = [];

    /// <summary>Whether mining the block also breaks its <see cref="SupportBlockId"/> holder right below it, which
    /// rolls the holder's own loot (the tall fern's top takes its base down with it).</summary>
    public bool BreaksHolder { get; init; }

    /// <summary>Whether a <see cref="NeedsSupport"/> block a flow may not wash away (a cave
    /// formation): water flowing past it leaves it standing, where an ordinary fragile block
    /// (a pebble, a plant) is displaced and drops its loot. It still pops when the block holding
    /// it up is mined, which is <see cref="BlockSupport"/>'s rule, not this one.</summary>
    public bool FlowResistant { get; init; }

    /// <summary>Whether water puts the block's flame out (the block's <c>douses</c>, a torch): never placed into a fluid
    /// cell (<see cref="Interaction.BlockPlacer"/>), and dark while held under water (<see cref="Particles.AmbientEffects"/>).</summary>
    public bool Douses { get; init; }

    /// <summary>Whether a blade's swing breaks the block (the block's <c>cutBySwings</c>, an egg sac or a cobweb): a slice or
    /// sword swing breaks every such block in its arc and reach that it has a clear line to, through the full break path
    /// (<see cref="Interaction.Combat.SwingCells"/>).</summary>
    public bool CutBySwings { get; init; }

    /// <summary>Whether a player body overlapping the block climbs it (the block's <c>climbable</c>, a rope): gravity lets
    /// go, Space climbs and crouch descends (<see cref="Player.PlayerPhysics"/>), and a fall it catches is forgotten.
    /// See <see cref="IsClimbable"/>.</summary>
    public bool Climbable { get; init; }

    /// <summary>How far, in blocks, the block's warmth reaches against the cold (its <c>warms.radius</c>; 0 warms
    /// nothing, <see cref="Player.Climate.ClimateProbe"/>).</summary>
    public int WarmRadius { get; init; }

    /// <summary>Whether the block warms only a body under a roof (its <c>warms.sheltered</c>, a torch).</summary>
    public bool WarmsSheltered { get; init; }

    /// <summary>How many cells over the block water stays hot (its <c>heatsWater</c>; 0 heats nothing,
    /// <see cref="Simulation.Fluids.HotWater"/>).</summary>
    public byte HeatsWaterReach { get; init; }

    /// <summary>The <see cref="HeatsWaterReach"/> of <paramref name="blockId"/> (0 for an unknown id).</summary>
    public static int HeatsWaterReachOf(ushort blockId) =>
        blockId < HeatsWaterById.Length ? HeatsWaterById[blockId] : 0;

    /// <summary>The farthest any loaded block heats water over itself: an edit of a heater dirties the chunks this far
    /// over it (<see cref="Chunks.Meshing.ChunkMeshScheduler.MarkEditDirty"/>).</summary>
    public static int MaxHeatsWaterReach { get; internal set; }

    /// <summary>Whether <paramref name="blockId"/> is a flame water puts out (<see cref="Douses"/>).</summary>
    public static bool IsDoused(ushort blockId) => ById[blockId]?.Douses == true;

    /// <summary>Whether a <see cref="NeedsSupport"/> block is only held up by a full block face
    /// (<see cref="HoldsFullFace"/>), never by a thin or shaped solid block (a torch).</summary>
    public bool SupportFullFace { get; init; }

    /// <summary>Whether a <see cref="NeedsSupport"/> block hangs off the cell behind its front
    /// (a wall torch) instead of standing on the cell below; only ever set together with
    /// <see cref="HasHorizontalFacing"/>, whose facing names that front.</summary>
    public bool SupportAttached { get; init; }

    /// <summary>Whether a <see cref="NeedsSupport"/> block hangs from the cell above it (a lantern
    /// under a ceiling) instead of standing on the cell below; see <see cref="BlockSupport"/>.</summary>
    public bool SupportAbove { get; init; }

    /// <summary>Whether a <see cref="SupportAbove"/> block is also held by its own kind above it (the block's
    /// <c>hangsFromItself</c>, a rope), so it chains downward; see <see cref="BlockSupport.CanHold"/> and
    /// <see cref="BlockSupport.TryChainEnd"/>.</summary>
    public bool HangsFromItself { get; init; }

    /// <summary>Whether a <see cref="SupportAbove"/> block also stands on a floor (its <c>hangsOrStands</c>, and every
    /// lantern): state bit 0 set stands on the cell below, clear hangs from the cell above.</summary>
    public bool HangsOrStands { get; init; }

    /// <summary>The block's support family (<c>supportKin</c>): any block of the same family in its support cell holds
    /// it, so a formation's parts chain; see <see cref="BlockSupport.CanHold"/>. Null for none.</summary>
    public string? SupportKin { get; init; }

    /// <summary>Whether the state byte's low two bits are a horizontal facing (a wall torch):
    /// the mesher draws <see cref="RotatedModels"/> and the shape resolvers read
    /// <see cref="RotatedHitboxes"/> by it.</summary>
    public bool HasHorizontalFacing { get; init; }

    /// <summary>Whether the block is mounted on any face of its holder (<c>facing: "any"</c>): its state byte names the
    /// face (<see cref="FaceMount"/>), which picks its <see cref="RotatedModels"/> and <see cref="RotatedHitboxes"/>.</summary>
    public bool FacesAny { get; init; }

    /// <summary>Whether right-click opens and closes this block (a trapdoor, a door half): its
    /// state byte carries <see cref="DoorState.OpenBit"/> beside the facing, and
    /// <see cref="RotatedModels"/> / <see cref="RotatedHitboxes"/> hold eight shapes, indexed by
    /// <see cref="ShapeIndex"/>.</summary>
    public bool Openable { get; init; }

    /// <summary>Whether this <see cref="Openable"/> block swings about a vertical hinge on one side (a door half,
    /// <c>open.hinge: "side"</c>): its state byte also carries <see cref="DoorState.HingeRightBit"/>, it holds
    /// sixteen shapes (the eight mirrored after the plain ones) and it pairs into a double door
    /// (<see cref="DoubleDoor"/>).</summary>
    public bool SideHinged { get; init; }

    /// <summary>Sound group of an <see cref="Openable"/> block that only flips (its <c>open.sfx</c>: a crate's lid), null
    /// for silence.</summary>
    public string? OpenSfx { get; init; }

    /// <summary>Whether a placement faces this <see cref="HasHorizontalFacing"/> block along the
    /// placing player's horizontal look (stairs); see <see cref="Placement.LookFacing"/>.</summary>
    public bool FacingFromLook { get; init; }

    /// <summary>With <see cref="FacingFromLook"/>, the front faces the placing player rather than along the look (a chest).</summary>
    public bool FacesViewer { get; init; }

    /// <summary>Whether a placement picks this log's (or squared timber's) axis from the face it is placed against (<c>axisFromFace</c>): upright on a
    /// floor or ceiling, otherwise lying along the wall's normal. See <see cref="Placement.TryMount(ushort, byte, System.Numerics.Vector3, bool, System.Numerics.Vector3, out ushort, out byte)"/>.</summary>
    public bool AxisFromFace { get; init; }

    /// <summary>For tree wood with <see cref="AxisFromFace"/>, the full-cube model of a placed log lying along X (index 0)
    /// and along Z (index 1): the bark tile on the four sides with its grain along the axis, the end tile on the two
    /// ends. Null otherwise. See <see cref="WoodState.LyingAxis"/>.</summary>
    public BakedModel[]? LyingModels { get; internal set; }

    /// <summary>The <see cref="Hitboxes"/> turned to each horizontal facing, indexed like
    /// <see cref="RotatedModels"/>; null unless <see cref="HasHorizontalFacing"/>.</summary>
    public BlockHitbox[][]? RotatedHitboxes { get; internal set; }

    /// <summary>
    /// The index into <see cref="RotatedModels"/> / <see cref="RotatedHitboxes"/> a cell with
    /// state byte <paramref name="state"/> draws and is hit with, for a block of
    /// <paramref name="shapeCount"/> shapes: the facing for four (the facing blocks, a multiblock
    /// anchor), the facing plus the open bit for an openable block's eight, and the hinge bit over those for a
    /// side-hinged block's sixteen.
    /// </summary>
    public static int ShapeIndex(byte state, int shapeCount) => state & (shapeCount - 1);

    /// <summary>
    /// The model a cell of this block with state byte <paramref name="state"/> draws: a log lying on its side its
    /// <see cref="LyingModels"/> entry, a facing, openable or multiblock anchor its <see cref="RotatedModels"/> shape, a
    /// staged block (a crop) its stage's <see cref="StageModels"/> entry, and anything else its <see cref="BakedModel"/>.
    /// The one rule the chunk mesher reads (and through it the mining and placement pop, which draws the cell's own chunk
    /// geometry).
    /// </summary>
    public BakedModel? ModelForState(byte state)
    {
        if (StageModels != null) return StageModels[Math.Min(state, StageModels.Length - 1)];
        if (MultiblockCellModels != null) return MultiblockSlices.At(this, state);
        var lyingAxis = LyingModels != null ? WoodState.LyingAxis(state) : -1;
        if (lyingAxis >= 0) return LyingModels![lyingAxis];
        return RotatedModels != null ? RotatedModels[ShapeIndex(state, RotatedModels.Length)] : BakedModel;
    }

    /// <summary>The block a placement against a block's side becomes instead of this one (a
    /// torch's wall torch), or 0 when the block only ever places as itself; see
    /// <see cref="Placement.TryMount(ushort, byte, System.Numerics.Vector3, bool, out ushort, out byte)"/>.</summary>
    public ushort WallBlockId { get; internal set; }

    /// <summary>The block this lantern is while it stands with fuel in it, or 0; see <see cref="LitId"/>.</summary>
    public ushort LitBlockId { get; internal set; }

    /// <summary>The id a lantern with fuel in it is placed as: its <see cref="LitBlockId"/>. Any other block, a lit
    /// lantern included, is itself.</summary>
    public static ushort LitId(ushort blockId) =>
        ById[blockId] is { LitBlockId: not 0 } type ? type.LitBlockId : blockId;

    /// <summary>The upper half of a two-cell block whose lower half this is (a door), or 0; see
    /// <see cref="TallBlock"/>.</summary>
    public ushort UpperHalfId { get; internal set; }

    /// <summary>The lower half of a two-cell block whose upper half this is (a door's top), or 0;
    /// see <see cref="TallBlock"/>.</summary>
    public ushort LowerHalfId { get; internal set; }

    /// <summary>The side half of a block two cells wide whose main half this is (a workbench), or 0; see
    /// <see cref="TallBlock"/>.</summary>
    public ushort SideHalfId { get; internal set; }

    /// <summary>The main half of a block two cells wide whose side half this is, or 0; see <see cref="TallBlock"/>.</summary>
    public ushort SideMainId { get; internal set; }

    /// <summary>Whether this half's pair lies along its facing, the side half behind the front (a sarcophagus), instead
    /// of across it (a workbench); set on both halves. See <see cref="TallBlock.SideOffset"/>.</summary>
    public bool SideHalfBehind { get; internal set; }

    /// <summary>The dry rim block of the big wheel whose hub this is (a water wheel, dry or flooded), or 0; see
    /// <see cref="WheelShape"/>.</summary>
    public ushort WheelRimId { get; internal set; }

    /// <summary>The dry hub block of the big wheel whose rim cell this is (dry or flooded), or 0; see
    /// <see cref="WheelShape"/>.</summary>
    public ushort WheelHubId { get; internal set; }

    /// <summary>The block whose item this one is picked as (a wall torch picks its torch, a burning lantern its lantern), or 0
    /// when it is picked as itself; see <see cref="PickId"/>.</summary>
    public ushort ItemBlockId { get; internal set; }

    /// <summary>The id a pick-block of a cell holding <paramref name="blockId"/> asks the
    /// inventory for: its <see cref="ItemBlockId"/> when it has one, else the block itself.</summary>
    public static ushort PickId(ushort blockId) =>
        ById[blockId] is { ItemBlockId: not 0 } type ? type.ItemBlockId : blockId;

    /// <summary>Whether a placement aimed at this block fills its own cell and discards it
    /// (layered snow) instead of filling the cell across the hit face. Only a non-solid state can
    /// be taken over; see <see cref="IsReplaceableByPlacement"/>.</summary>
    public bool ReplaceableByPlacement { get; init; }

    /// <summary>The atlas tile this plant covers its ground with in the far LOD and on the map
    /// (<see cref="Content.Definitions.BlockDefinition.FarTop"/>), or null; settled with the models.</summary>
    public ushort? FarTop { get; internal set; }

    /// <summary>Whether the block is gravity-affected: it topples into a falling entity when
    /// the cell below it stops being solid, and a placed one falls immediately.</summary>
    public bool Falls { get; init; }

    /// <summary>Whether the block is a flowing fluid. Fluid cells carry a level in the chunk's
    /// state byte (see <see cref="FluidState"/>), are replaceable by placements and flows, and
    /// never collide, cast AO, drop loot or take an inventory slot. Named like
    /// <see cref="Solid"/> rather than "IsFluid", which the per-id predicate below owns.</summary>
    public bool Fluid { get; init; }

    /// <summary>Ticks between this fluid's simulation updates; 1 is water speed, 2 half of it.</summary>
    public byte FluidTickDivisor { get; init; } = 1;

    /// <summary>Sideways spread in blocks before the skirt dries up; water flows 7.</summary>
    public byte FluidRange { get; init; } = 7;

    /// <summary>Whether adjacent sources of this fluid birth a new source.</summary>
    public bool FluidInfinite { get; init; } = true;

    /// <summary>How fast a body wades and swims through this fluid, 0..1 of its pace in water (<c>flow.swimSpeed</c>).</summary>
    public float FluidSwimSpeed { get; init; } = 1f;

    /// <summary>Whether this fluid is water to every rule that asks (<c>flow.wets</c>, see <see cref="IsWater"/>).</summary>
    public bool Wets { get; init; }

    /// <summary>Whether this fluid stays as it was laid (<c>flow.still</c>, see <see cref="IsStillFluid"/>).</summary>
    public bool FluidStill { get; init; }

    /// <summary>Whether a fall of this fluid frays into spray (<c>flow.frays</c>, see <see cref="IsFrayingFluid"/>).</summary>
    public bool FluidFrays { get; init; }

    /// <summary>Whether a petrified thing in this fluid turns back (<c>flow.restores</c>, see <see cref="Restores"/>).</summary>
    public bool FluidRestores { get; init; }

    /// <summary>The waves on the shores of this fluid (<c>flow.waves</c>), or null for none.</summary>
    public Effects.Water.Shores.ShoreProfile? Waves { get; init; }

    /// <summary>The fluid's own sounds (<c>flow.sounds</c>), or null for water's and lava's.</summary>
    public FluidSounds? FluidSounds { get; init; }

    /// <summary>How the block swallows a body (<c>mire</c>), or null for ordinary ground; see <see cref="MireOf"/>.</summary>
    public MireProfile? Mire { get; init; }

    /// <summary>The sRGB 0..1 fog an eye under this opaque fluid (<c>flow.eyeFog</c>: lava, oil) or mire
    /// (<c>mire.eyeFog</c>) sees; null for water, whose underwater look is its own.</summary>
    public Vector3? EyeFog { get; init; }

    /// <summary>Block id this fluid becomes on touching <see cref="HardensTouchingId"/>;
    /// 0 when the fluid never hardens.</summary>
    public ushort HardensToId { get; internal set; }

    /// <summary>Fluid block id whose contact hardens this one; 0 when it never hardens.</summary>
    public ushort HardensTouchingId { get; internal set; }

    /// <summary>How this block burns, or null when it never does (<see cref="BurnRules"/>).</summary>
    public BurnProfile? Burn { get; init; }

    /// <summary>Whether this block catches fire and burns away.</summary>
    public bool Flammable => Burn != null;

    /// <summary>Whether a shattering spell (an echo pulse, a phasing spell) breaks this block away to air, dropping
    /// nothing, where the world generated it; never a cell a player placed.</summary>
    public bool Shatters { get; init; }

    /// <summary>The entity that sleeps on this block, a dungeon's bedroll (<c>DungeonSleepers</c>), or null.</summary>
    public string? SleeperEntity { get; init; }

    /// <summary>Whether no gameplay path may remove this block (see <see cref="IsUnbreakable"/>).</summary>
    public bool Unbreakable { get; init; }

    /// <summary>Whether the block is unbreakable while its structure stands (see <see cref="IsSiteLocked"/>).</summary>
    public bool SiteLocked { get; init; }

    /// <summary>Whether the block may be placed where an unconquered structure refuses building (its
    /// <c>sitePlaceable</c> JSON flag).</summary>
    public bool SitePlaceable { get; init; }

    /// <summary>Whether the block hides the sky from every cell under it in a light volume (see
    /// <see cref="CoversSkyById"/>).</summary>
    public bool CoversSky { get; init; }

    /// <summary>Solid block a source of this fluid becomes under a freezing status effect;
    /// 0 when it never freezes.</summary>
    public ushort FreezesToId { get; internal set; }

    /// <summary>Fluid this block becomes, as a source, under a thawing status effect;
    /// 0 when it never melts.</summary>
    public ushort MeltsToId { get; internal set; }

    /// <summary>Fluid this block stands inside, whose source its cell counts as and its removal leaves
    /// behind (<see cref="HoldsFluid"/>); 0 for a block that holds none.</summary>
    public ushort SubmergedInId { get; internal set; }

    /// <summary>What a random tick does to a cell of this block (its JSON <c>randomTick.behavior</c>);
    /// <see cref="RandomTickKind.None"/> for a block random ticks pass by.</summary>
    public RandomTickKind RandomTick { get; init; }

    /// <summary>The block this one's random tick acts on or reacts to (<c>randomTick.target</c>: the dirt
    /// grass spreads onto, the fluid that soaks dirt), or 0.</summary>
    public ushort RandomTickTargetId { get; internal set; }

    /// <summary>The block a random tick turns this one into (<c>randomTick.becomes</c>: covered grass's
    /// dirt, soaked dirt's mud) or, over a salt flat, the crust it grows; 0 for none.</summary>
    public ushort RandomTickBecomesId { get; internal set; }

    /// <summary>The model of each growth stage (<c>stages</c>), picked by the state byte (<see cref="ModelForState"/>,
    /// a stage past the last draws the last); null for a block with one look.</summary>
    public BakedModel[]? StageModels { get; internal set; }

    /// <summary>What the block is called in each of its stages (<c>stageNames</c>), or null when one name fits them all
    /// (<see cref="DisplayNameFor"/>).</summary>
    public string[]? StageNames { get; init; }

    /// <summary>How many <c>stages</c> the block has (0 without), so the loaders can check a stage before the bake.</summary>
    public byte StageCount { get; init; }

    /// <summary>The stage a placement starts the block in (<c>placedStage</c>), 0 unless the file says otherwise; see
    /// <c>Placement.PlacedStageOf</c>.</summary>
    public byte PlacedStage { get; init; }

    /// <summary>Whether a placement picks one of the first four stages, the block's quarter turns, by the player's look
    /// (<c>stageFromLook</c>, <c>Placement.LookStage</c>).</summary>
    public bool StageFromLook { get; init; }

    /// <summary>What harvesting a ripe cell yields and leaves (<c>harvest</c>), or null.</summary>
    public HarvestProfile? Harvest { get; init; }

    /// <summary>What either click with a tool does to a cell of it (<c>stageWork</c>), or
    /// null.</summary>
    public StageWorkProfile? StageWork { get; init; }

    /// <summary>The boxes of each stage (<c>stageHitboxes</c>), a stage past the last taking the last; null when
    /// <see cref="Hitboxes"/> fits them all.</summary>
    public BlockHitbox[][]? StageHitboxes { get; init; }

    /// <summary>The block a hoe turns this one into (<c>tillsTo</c>: dirt and grass into farmland), or 0.</summary>
    public ushort TillsToId { get; internal set; }

    /// <summary>What goes off when fire or another blast lights the block (JSON <c>explosive</c>), or null for a block that
    /// is no explosive.</summary>
    public ExplosiveProfile? Explosive { get; init; }

    /// <summary>
    /// Selection boxes in cell-local 0..1 space, from the block's <c>"hitbox"</c> JSON.
    /// A single full-cube entry when the author wrote nothing. The hover outline draws
    /// all of them; the raycast targets the cell only through one of them.
    /// </summary>
    public BlockHitbox[] Hitboxes { get; init; } = [BlockHitbox.FullCube];

    /// <summary>Whether body collision tests this block's <see cref="Hitboxes"/> rather than the
    /// full cell, the way tree wood tests its drawn shape; see
    /// <see cref="TreeWoodShape.OverlapsShape"/>. Every cell of a shaped multiblock gets it once its links
    /// resolve (<see cref="MultiblockCellBoxes"/>).</summary>
    public bool CollidesByHitbox { get; internal set; }

    /// <summary>A floating pad (<c>swimBreaks</c> in JSON): a swimmer under it goes through it and breaks it, see
    /// <see cref="VoxelEngine.Player.Swimming.LilyPads"/>.</summary>
    public bool SwimBreaks { get; init; }

    /// <summary>Loot rolled on break. Null means "drop yourself";
    /// <see cref="VoxelEngine.Content.Loot.LootTable.None"/> means "drop nothing".</summary>
    public LootTable? LootTable { get; init; }

    /// <summary>The block's model, baked to atlas-ready quads at startup.</summary>
    public BakedModel? BakedModel { get; internal set; }

    /// <summary>Atlas slice per face in <see cref="Chunk.CubeFaces"/> order: -Z, +Z, -X, +X, +Y, -Y.
    /// Empty until the models are baked.</summary>
    public ushort[] FaceTiles { get; internal set; } = [];

    /// <summary>
    /// Every atlas slice a <see cref="Cutout"/> block samples (its baked quads' tiles plus its
    /// <see cref="FaceTiles"/>) plus every alpha-tested <see cref="BiomeTint"/> tile (an overlay,
    /// or a cutout block's tinted replacement), every <see cref="FringeTile"/>, <see cref="SkirtTile"/> and spread tile (<see cref="SpreadTiles"/>), distinct and ascending: the slices whose mips
    /// <see cref="CutoutMipmap"/> rebuilds so alpha-tested coverage survives minification.
    /// Must be called after <c>ContentRegistry.BakeModels</c>, which is what fills the tiles.
    /// </summary>
    public static IReadOnlyList<ushort> CutoutTiles()
    {
        var tiles = new SortedSet<ushort>();
        foreach (var type in ById)
        {
            if (type is not { Cutout: true }) continue;
            tiles.UnionWith(type.WornTiles());
        }

        // An overlay is alpha-tested wherever it is drawn, and a cutout block's replacement tile
        // keeps the leaf holes, so both need coverage-preserving mips like a leaf tile.
        foreach (var type in ById)
        {
            if (type?.BiomeTint is not { } bt) continue;
            for (var f = 0; f < 6; f++)
                if (bt.IsTinted(f) && (bt.IsOverlay(f) || type.Cutout))
                    tiles.Add(bt.Tinted[f]);
        }

        // A leaf fringe is all holes and clumps, and a grass skirt ends in loose blades
        foreach (var type in ById)
        {
            if (type is { HasFringe: true }) tiles.Add(type.FringeTile);
            if (type is { HasSkirt: true }) tiles.Add(type.SkirtTile);
            if (type != null)
                foreach (var tile in type.SpreadTiles)
                    if (IsSpreadLayer(tile)) tiles.Add(tile);
        }
        return [.. tiles];
    }

    /// <summary>Every atlas tile the block is drawn with: its baked model's quads, its face tiles
    /// (a model block's are not all among its <see cref="FaceTiles"/>) and its crystals or rocks. May repeat a tile.</summary>
    public IEnumerable<ushort> WornTiles()
    {
        if (BakedModel is { } model)
            foreach (var quad in model.Quads) yield return quad.Tile;
        foreach (var tile in FaceTiles) yield return tile;
        if (HasCluster) yield return ClusterTile;
    }

    /// <summary>Tile of the +Y face; shorthand the procedural emitters read.</summary>
    public ushort Top { get; internal set; }

    /// <summary>Tile of the -Y face.</summary>
    public ushort Bottom { get; internal set; }

    /// <summary>Tile of the side faces (-Z is representative).</summary>
    public ushort Side { get; internal set; }

    /// <summary>Whether a block is solid to bodies. The raycast still targets non-solid blocks
    /// (it hits any non-air cell), so this only gates movement and drop physics.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSolid(ushort blockId) => SolidById[blockId];

    /// <summary>Whether the body collides with the block's <see cref="Hitboxes"/> instead of the
    /// whole cell (a mold slab). Named <c>...Of</c> because a static method may not share the
    /// instance property's name; mirrors <see cref="MovementSpeedOf"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CollidesByHitboxOf(ushort blockId) => CollidesByHitboxById[blockId];

    /// <summary>
    /// Whether a cell collides with bodies, honoring a stack block whose partial stacks are
    /// walked through: a layered-snow cell is solid once its state reaches
    /// <see cref="StackSolidStateById"/>, and every other block answers exactly as
    /// <see cref="IsSolid"/>. Callers that only have an id still use <see cref="IsSolid"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSolidCell(ushort blockId, byte state) =>
        StackSolidStateById[blockId] != 0 ? state >= StackSolidStateById[blockId] : SolidById[blockId];

    /// <summary>
    /// Speed the player moves through a block while inside it, 0 for a solid collider. A
    /// positive value also means the block never blocks the body.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float MovementSpeedOf(ushort blockId) => MovementSpeedById[blockId];

    /// <summary>How the block swallows a body that steps on it (<see cref="Mires.MireRules"/>), or null for any other
    /// block.</summary>
    public static MireProfile? MireOf(ushort blockId) => MireById[blockId];

    /// <summary>The fastest a player body overlapping the block falls (a cobweb), or 0 when it holds no fall.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FallSpeedOf(ushort blockId) => FallSpeedById[blockId];

    /// <summary>Whether a player body overlapping the block climbs it (a rope).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsClimbable(ushort blockId) => ClimbableById[blockId];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FrictionOf(ushort blockId) => FrictionById[blockId];

    /// <summary>Natural pebble scatter density multiplier of the block as an exposed surface;
    /// <c>0</c> means the surface never grows pebbles. See <see cref="PebbleGenerator"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float PebbleWeightOf(ushort blockId) => PebbleWeightById[blockId];

    /// <summary>The stone pebble pile that scatters over the block as an exposed surface (0: none); see
    /// <see cref="SurfacePebblePileId"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ushort SurfacePebblePileOf(ushort blockId) => SurfacePebblePileById[blockId];

    /// <summary>Density multiplier of the stone pebble scatter over the block as an exposed surface.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SurfacePebbleWeightOf(ushort blockId) => SurfacePebbleWeightById[blockId];

    /// <summary>Whether a sprinting footfall on the block kicks up dust; see <see cref="FootstepDust"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool KicksFootstepDust(ushort blockId) => FootstepDustById[blockId];

    /// <summary>Whether a body landing on the block is sprung back up (a slime block).</summary>
    public static bool BouncesAt(ushort blockId) => BounceById[blockId];

    /// <summary>Whether a body landing on the block takes no fall damage (a cloud block).</summary>
    public static bool SoftLandingAt(ushort blockId) => SoftLandingById[blockId];

    /// <summary>The top share of the cell a player body sinks into, 0 for a plain collider.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SinkOf(ushort blockId) => SinkById[blockId];

    /// <summary>Whether the block stops a line of sight (a plant never does).</summary>
    public static bool BlocksSightAt(ushort blockId) => BlocksSightById[blockId];

    /// <summary>Whether a ray may stop on the block (a temporary web is walked through like air).</summary>
    public static bool TargetableAt(ushort blockId) => !UntargetableById[blockId];

    /// <summary>What a body touching the block takes (null when harmless).</summary>
    public static ContactProfile? ContactOf(ushort blockId) => ContactById[blockId];

    /// <summary>The damage a second the block burns off a player standing on it (0 when cool).</summary>
    public static float HotGroundOf(ushort blockId) => HotGroundById[blockId];

    /// <summary>Whether a block fully hides a neighboring full cube's face.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Occludes(ushort blockId) => OccludesById[blockId];

    /// <summary>Whether a block darkens neighboring faces via ambient occlusion. This is the
    /// raw JSON flag (<c>castsAO</c>, defaulting to <see cref="Solid"/>); meshing must read
    /// <see cref="OccludesAO"/> instead, so a thin shape can never darken a face it does not
    /// fully block.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CastsAO(ushort blockId) => CastsAoById[blockId];

    /// <summary>Whether a block actually blocks a neighboring face's corner/edge for ambient
    /// occlusion: only a fully occupying block (see <see cref="Occludes"/>) counts. Leaves pass
    /// light and thin shapes (tree wood, pebbles, flowers) never fill the corner voxel, so
    /// they leave AO at full brightness even when their JSON flag is set.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool OccludesAO(ushort blockId) => OccludesById[blockId] && CastsAoById[blockId];

    /// <summary>Whether a block id is tree wood (<see cref="BlockRenderer.TreeWood"/>), whose
    /// state byte is a <see cref="WoodState"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsTreeWood(ushort blockId) => TreeWoodById[blockId];

    /// <summary>Whether every face of the cell is a full solid square: a solid full-cube block, or tree wood at full
    /// thickness (a branch or a thin trunk is not).</summary>
    public static bool HoldsFullFace(ushort blockId, byte state) =>
        TreeWoodById[blockId] ? WoodState.IsFullCube(state) : FullCubeById[blockId];

    /// <summary>Whether a tree-wood id belongs to a <c>rim: "pixel"</c> species, so its trunk
    /// shells bevel their exposed corners (<see cref="TreeWoodShape.RimCornerMask"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasPixelRim(ushort blockId) => PixelRimById[blockId];

    /// <summary>Whether a block id is a pane (<see cref="BlockRenderer.Pane"/>), whose shape
    /// follows its neighbors (<see cref="PaneShape"/>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsPane(ushort blockId) => PaneById[blockId];

    /// <summary>Whether the greedy mesher handles this block (a plain full cube in the
    /// <see cref="BlockRenderer.Model"/> renderer); false sends it down the per-quad path.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsGreedy(ushort blockId) => GreedyById[blockId];

    /// <summary>Whether a block id is a flowing fluid; see <see cref="IsFluid"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsFluid(ushort blockId) => FluidById[blockId];

    /// <summary>Whether a block id is a fluid that is water to every rule that asks (its <c>flow.wets</c>): it puts a
    /// fire or a burning body out, cools a hot one, holds fish and the lure, supplies a boiler, splashes and ripples.
    /// Lava (a glowing fluid) and oil never do. The fluid simulation, swimming and drowning ask
    /// <see cref="IsFluid(ushort)"/>, which every fluid answers.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsWater(ushort blockId) => WetsById[blockId];

    /// <summary>Whether a block id is a fluid the simulation never touches (its <c>flow.still</c>): it neither spreads,
    /// falls nor dries up, no bucket or pipe takes it, and it stands as it was laid even with its walls gone.</summary>
    public static bool IsStillFluid(ushort blockId) => StillFluidById[blockId];

    /// <summary>Whether a fall of this fluid frays into spray (<c>flow.frays</c>): its falling cells' level bits hold how far.</summary>
    public static bool IsFrayingFluid(ushort blockId) => FrayingFluidById[blockId];

    /// <summary>Whether a petrified item lying in this fluid is restored (its <c>flow.restores</c>,
    /// <see cref="Items.Item.Petrified"/>).</summary>
    public static bool Restores(ushort blockId) => RestoresById[blockId];

    /// <summary>How fast a body moves through block <paramref name="blockId"/> when it is a fluid, 0..1 of its pace in
    /// water (1 for water and for every block that is no fluid).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SwimSpeedOf(ushort blockId) => SwimSpeedById[blockId];

    /// <summary>
    /// Whether the cell of this block is full of fluid: a fluid itself, or a submerged plant
    /// (<see cref="SubmergedInId"/>, kelp), which stands in a source of its fluid. The questions
    /// "is this cell water to swim, see and mesh through" ask this; the fluid simulation and every
    /// rule about flowing levels still ask <see cref="IsFluid(ushort)"/>, since a plant has no level.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HoldsFluid(ushort blockId) => FluidById[blockId] || SubmergedInById[blockId] != 0;

    /// <summary>Whether no gameplay path may remove or overwrite the block (its <c>unbreakable</c>
    /// JSON flag): mining, creative, blasts, buckets, placement and status or spell block actions
    /// all leave it. The one sanctioned write over it is <c>Chunk.CollapseWriteAt</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsUnbreakable(ushort blockId) => UnbreakableById[blockId];

    /// <summary>Whether the block is unbreakable while the structure holding it stands (its <c>siteLocked</c> JSON flag).
    /// Positional: ask <c>ChunkManager.IsUnbreakableAt</c>, which reads the world's site lock.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSiteLocked(ushort blockId) => SiteLockedById[blockId];

    /// <summary>Whether a fluid or a placement may overwrite the cell without destroying
    /// anything worth keeping: air, plus the fragile <see cref="NeedsSupport"/> blocks, which
    /// pop (rolling their loot) when water washes over them. Fluids themselves are not
    /// replaceable here — a flow into an existing fluid cell is a level recompute, not a
    /// write — but every caller that displaces water tests <see cref="IsFluid(ushort)"/> too.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsReplaceable(ushort blockId) => ReplaceableById[blockId];

    /// <summary>Whether a placement aimed at this block fills the block's own cell and discards it,
    /// instead of filling the neighbor across the hit face. Opted into with the block's
    /// <c>replaceableByPlacement</c> JSON, and only while the cell is not solid: a partial
    /// layered-snow drift is taken over, a full stack is a real block (see
    /// <see cref="IsSolidCell"/>). Independent of <see cref="IsReplaceable"/>, which is the fluid
    /// flow and bucket pour path.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsReplaceableByPlacement(ushort blockId, byte state) =>
        ReplaceableByPlacementById[blockId] && !IsSolidCell(blockId, state);

    /// <summary>Whether a block id is gravity-affected; see <see cref="Falls"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsFalling(ushort blockId) => FallsById[blockId];
}
