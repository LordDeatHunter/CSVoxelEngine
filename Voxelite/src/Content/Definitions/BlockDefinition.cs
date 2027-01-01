using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoxelEngine.Audio;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Interaction;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/blocks/&lt;group&gt;/&lt;name&gt;.json</c>. Every field is optional except
/// <see cref="Model"/>; nullable value types mark "not written by the author" so
/// <see cref="ContentRegistry"/> can apply defaults that depend on the baked model (a block
/// occludes by default only if its model turned out to be a full cube).
/// </summary>
public sealed class BlockDefinition
{
    /// <summary>Display name; defaults to the file name when omitted.</summary>
    public string? Name { get; set; }

    /// <summary>What the block does, shown on its item's hover tooltip; omitted for a block with nothing to explain
    /// (only functional blocks, a waystone or a machine, carry one).</summary>
    public string? Description { get; set; }

    /// <summary>A deeper text about the block, which the Codex Arcana shows on its page once the block is studied; the
    /// place for what a short <see cref="Description"/> has no room for. Omitted for a block with nothing more to say.</summary>
    public string? Lore { get; set; }

    /// <summary>False keeps the block out of the Field Guide's lists and totals: a part of a dungeon's puzzle nobody
    /// carries home. A chest that rolls loot is a dungeon's too and always stays out. Default true.</summary>
    public bool? Guide { get; set; }

    /// <summary>Model file name (<c>"block/cube_all"</c>) or an inline model object.</summary>
    public JsonElement Model { get; set; }

    /// <summary>Damage needed to break; one hit deals the held tool's power. Default 5.</summary>
    public float? Hardness { get; set; }

    /// <summary>
    /// When true, a hit only damages the block if the held item belongs to one of the
    /// <see cref="Tools"/> tags at or above its required power; anything else deals 0 and makes
    /// no progress. When false (default), any tool or bare hand mines it and <see cref="Tools"/>
    /// is ignored.
    /// </summary>
    public bool? RequiresTool { get; set; }

    /// <summary>
    /// Tag name to minimum tool power: <c>{"pickaxe": 1.0}</c> admits any item listed in the
    /// <c>pickaxe</c> tag whose tool power is 1.0 or more. A <c>0</c> requirement admits any
    /// member of that tag. The tags are the block's right tools, which mine it faster than a hand, gate or not
    /// (<c>"blade"</c> names every blade, see <see cref="Interaction.Mining.BladeTool"/>); without a table the block's hit
    /// sound picks them (<see cref="Blocks.MiningToolRules"/>). The tiers are ignored unless <see cref="RequiresTool"/> is set.
    /// </summary>
    public Dictionary<string, float>? Tools { get; set; }

    public bool? Solid { get; set; }

    /// <summary>
    /// How fast the player moves through this block, 0..1. <c>0</c> (the default) is a normal
    /// solid collider. A positive value makes the block passable and scales the player's speed
    /// by that fraction while the body overlaps it (leaves <c>0.75</c>); <c>1</c> is passable at
    /// full speed. Never combines with <see cref="Fluid"/>, whose movement is swimming.
    /// </summary>
    public float? MovementSpeed { get; set; }

    /// <summary>
    /// The fastest a player body overlapping the block falls, in blocks per second (a cobweb catches a fall). Omitted,
    /// the block does not hold a fall. Only on a pass-through block (<see cref="MovementSpeed"/> above 0); a body held
    /// by one forgets the fall it had built up, as in flight.
    /// </summary>
    public float? FallSpeed { get; set; }

    /// <summary>
    /// How many times faster a blade (a slicing or sword item, or a scythe; <see cref="Interaction.Mining.IsBlade"/>) cuts the block than its own
    /// <c>blockDamage</c> would (a cobweb). Omitted, 1: a blade mines it like anything else.
    /// </summary>
    public float? BladeFactor { get; set; }

    /// <summary>
    /// What the block hatches when it breaks, by any means (a spider egg sac): <c>entity</c> (a registered entity) and
    /// <c>min</c>..<c>max</c> of it (1..8). See <see cref="Content.Blocks.HatchProfile"/>.
    /// </summary>
    public HatchDefinition? Hatch { get; set; }

    /// <summary>
    /// Makes the block part of a paper wasp nest (<see cref="Simulation.Nests.WaspNests"/>): how many wasps live in it,
    /// for the block with the opening (1..8), or 0 for any other part, whose blows the wasps feel all the same.
    /// </summary>
    public int? WaspNest { get; set; }

    /// <summary>The <c>hatch</c> object's fields.</summary>
    public sealed class HatchDefinition
    {
        public string? Entity { get; set; }
        public int? Min { get; set; }
        public int? Max { get; set; }
    }

    /// <summary>
    /// Grip of the block's top face, 0..1. <c>1</c> is instant response, lower slides more
    /// (the ground response time grows with <c>1 - friction</c>). Default 0.99; ice sets
    /// this lower so stops and turns glide. Only read from the solid block under the feet.
    /// </summary>
    public float? Friction { get; set; }

    /// <summary>
    /// Density multiplier (0..1) for the natural pebble scatter (see <see cref="PebbleGenerator"/>)
    /// when this block is the exposed surface under the pebble cell. Rock and gravel keep the
    /// patch's full density, grass a thinner share, and sand nothing. <c>0</c> (the default) means
    /// this surface never grows pebbles.
    /// </summary>
    public float? PebbleWeight { get; set; }

    /// <summary>
    /// The stone pebbles that scatter over this block as an exposed surface (see <see cref="PebbleGenerator"/>): a
    /// <c>pile</c> block (a <c>"pebbles"</c> renderer, e.g. <c>block/stone_pebble_pile</c>) and a density
    /// <c>weight</c> (0..1, default 1) of its own, independent of the flint scatter's <see cref="PebbleWeight"/>. Null
    /// for a surface no stone pebbles lie on.
    /// </summary>
    public SurfacePebblesDefinition? Pebbles { get; set; }

    public sealed class SurfacePebblesDefinition
    {
        /// <summary>The pebble pile block that scatters over this surface.</summary>
        public string? Pile { get; set; }

        /// <summary>Density multiplier (0..1) of the stone scatter on this surface; default 1.</summary>
        public float? Weight { get; set; }
    }

    /// <summary>
    /// A pebble pile's second rock (only on a <c>"pebbles"</c> renderer): the <c>item</c> that adds one to a pile and the
    /// block whose <c>tile</c> draws it. The flint pile mixes in obsidian: about one natural stone in a hundred, and a
    /// player-built pile keeps its count in the state byte. Null for a pile of one rock (the stone pebbles).
    /// </summary>
    public PileSecondaryDefinition? PileSecondary { get; set; }

    public sealed class PileSecondaryDefinition
    {
        /// <summary>The item that adds the second rock to a pile, e.g. <c>item/obsidian</c>.</summary>
        public string? Item { get; set; }

        /// <summary>The block whose tile draws the second rock, e.g. <c>block/obsidian</c>.</summary>
        public string? Tile { get; set; }
    }

    /// <summary>
    /// Whether the block is loose ground (sand, snow, dirt, gravel) that a sprinting player kicks a
    /// small puff of dust off at every footfall (see <see cref="GroundDust"/>). Default false; never
    /// on a fluid.
    /// </summary>
    public bool? FootstepDust { get; set; }

    /// <summary>
    /// Whether the block's up face shows the sand wind ripples (the world shader's ripple term on
    /// its top tile, <c>SandRipple</c>): loose sand the wind combs. Default false.
    /// </summary>
    public bool? WindRipples { get; set; }

    /// <summary>
    /// Whether the block stops a line of sight (a punch, a slice, a goblin's throw check): a
    /// plant never does, so a mob behind tall grass can be struck while the grass itself still
    /// aims for mining. Default true; only the sight-only ray walk reads it.
    /// </summary>
    public bool? BlocksSight { get; set; }

    /// <summary>Whether the block is earth that worms live in: mining it now and then turns one up (dirt, grass).
    /// Omitted is false.</summary>
    public bool? Worms { get; set; }

    /// <summary>Whether the block is a flower in bloom that nectar feeders visit (a hummingbird hovers at it).
    /// Omitted is false.</summary>
    public bool? Nectar { get; set; }

    /// <summary>
    /// Whether the crosshair can aim at the block at all (outline, mining, a click on it). Default true; false makes
    /// every ray walk through it as if it were air (a webshot bow's temporary web), so it can never be mined and a
    /// placement aims past it. Only on a block that does not collide (<c>solid</c> false) and has no item.
    /// </summary>
    public bool? Targetable { get; set; }

    /// <summary>
    /// What a body touching the block takes (<see cref="ContactDamageDefinition"/>): a number is the damage a player takes
    /// every <see cref="Entities.ContactDamage.TickSeconds"/> while the touch lasts (a cactus pricks for 1), an object
    /// also says how often, whether only a moving body is pricked, whether mobs are too and which status effect a prick
    /// applies (thorns). Omitted is harmless. Read only for a body's own box, never for the block it stands on top of.
    /// </summary>
    public ContactDamageDefinition? ContactDamage { get; set; }

    /// <summary>
    /// The damage a second the block burns off a player standing on top of it (magma, ember crystal), above 0 and up to 100;
    /// heatproof boots soften it (<see cref="Player.HotGround"/>). Omitted is cool. Only on a solid block.
    /// </summary>
    public float? HotGround { get; set; }

    /// <summary>
    /// Whether the block springs a landing body back up (a slime block): the landing bills no fall
    /// damage and the body is thrown up again at <see cref="PlayerConfig.SlimeBlockBounceRestitution"/>
    /// of its impact once that reaches <see cref="PlayerConfig.SlimeBlockBounceMinSpeed"/>.
    /// Default false; only read for the block under a landing body's feet.
    /// </summary>
    public bool? Bounce { get; set; }

    /// <summary>
    /// Whether a body landing on the block takes no fall damage (a cloud block), with no spring
    /// back up. Default false; only read for the block under a landing body's feet. Illegal on a
    /// fluid.
    /// </summary>
    public bool? SoftLanding { get; set; }

    /// <summary>
    /// The share of the cell's height, 0..<see cref="SinkLayer.MaxSink"/>, a player body sinks
    /// into slowly: the block collides with the player body only below its top <c>sink</c> share,
    /// and a body standing in that soft layer descends at <see cref="PlayerConfig.SinkBlockSpeed"/>
    /// until it rests on the solid part. Default 0 (a plain collider). Only on a solid,
    /// full-cell collider that is not a fluid, a stack, tree wood or a bounce block.
    /// </summary>
    public float? Sink { get; set; }

    /// <summary>
    /// The block is a mire (quicksand, deep mud): a player's or a mob's body passes into it and sinks slowly, faster the
    /// harder it struggles, and drowns once its head is under. Omitted: ordinary ground.
    /// </summary>
    public MireDefinition? Mire { get; set; }

    public bool? Occludes { get; set; }
    public bool? CullSelf { get; set; }
    public bool? CastsAO { get; set; }
    public bool? Cutout { get; set; }
    public bool? Translucent { get; set; }

    /// <summary>
    /// A translucent block drawn as a tinted solid volume (ice): only the faces turned toward the eye
    /// draw, so the far side of the cube never blends in a second time behind the near one. Only on a
    /// translucent, non-fluid block (<see cref="VoxelEngine.Content.Blocks.BlockFieldRules.ValidateOneSided"/>).
    /// </summary>
    public bool? OneSided { get; set; }
    public bool? Sway { get; set; }

    /// <summary>
    /// Climate-colored faces (grass, leaves): which faces wear a gray tile tinted by the
    /// <see cref="VoxelEngine.Effects.Climate.BiomeTint"/> field, and from which palette. Omitted, every face is
    /// drawn exactly as the model says. Only legal on a block whose model bakes to a plain full
    /// cube; the model's own tiles stay the block's icon, drop and held look.
    /// </summary>
    public BiomeTintDefinition? BiomeTint { get; set; }

    /// <summary>
    /// Climate palette applied to <em>every</em> quad of the block's own model: <c>"grass"</c>
    /// (the default) or <c>"foliage"</c>. This is the sub-cell sibling of
    /// <see cref="BiomeTint"/>: a cross-shaped plant has no cube faces to map per face, so it
    /// names the one palette and the mesher multiplies each of its model quads by the
    /// <see cref="VoxelEngine.Effects.Climate.BiomeTint"/> field. Only legal on a non-full-cube
    /// <c>model</c>-renderer block, and the model must wear a gray textureless tile, since the tint
    /// multiplies the texel.
    /// </summary>
    public string? ModelTint { get; set; }

    public bool? HasItem { get; set; }
    public bool? NeedsSupport { get; set; }

    /// <summary>
    /// Whether a <see cref="NeedsSupport"/> block a flow may not wash away: a cave formation is
    /// rock, not vegetation, so water flowing past leaves it standing (it still pops when the
    /// block holding it up is mined). Only legal with <see cref="NeedsSupport"/>.
    /// </summary>
    public bool? FlowResistant { get; set; }

    /// <summary>Whether water puts this block's flame out (a torch): it cannot be placed into a fluid cell, and held in a
    /// hand that is under water it gives no light. Omitted is false.</summary>
    public bool? Douses { get; set; }

    /// <summary>The warmth this block gives off against the cold (a brazier, lava, a torch): a body whose eye is within
    /// <see cref="WarmsDefinition.Radius"/> blocks of it thaws (<see cref="Player.Climate.ClimateProbe"/>). Omitted warms
    /// nothing.</summary>
    public WarmsDefinition? Warms { get; set; }

    /// <summary>How many cells over this block water stays hot (sulfur): a water cell touching the block on any face, or
    /// standing at most this many cells over it, steams, never freezes and warms a body in it
    /// (<see cref="Simulation.Fluids.HotWater"/>). 1..<see cref="SimulationConfig.HeatsWaterReachLimit"/>; omitted heats
    /// nothing.</summary>
    public int? HeatsWater { get; set; }

    /// <summary>A block's <c>warms</c> object: how far its warmth reaches and whether it needs a roof over the body.</summary>
    public sealed class WarmsDefinition
    {
        /// <summary>The reach in blocks, 1..<see cref="ClimateConfig.MaxWarmRadius"/>.</summary>
        public int? Radius { get; set; }

        /// <summary>Whether it warms only a body under a roof (a torch-lit shelter). Omitted is false.</summary>
        public bool? Sheltered { get; set; }
    }

    /// <summary>Whether a blade's swing (a slice or sword attack) breaks this block in its arc, the way a swing cuts a
    /// cobweb, shatters a pot or bursts an egg sac; never a plant, which stands through a fight. Omitted is false.</summary>
    public bool? CutBySwings { get; set; }

    /// <summary>Whether a player body overlapping this block climbs it instead of falling (a rope): Space climbs,
    /// crouch descends, and the body hangs still otherwise. Only on a non-solid block. Omitted is false.</summary>
    public bool? Climbable { get; set; }

    /// <summary>Whether a hanging block (<c>support: "above"</c>) is also held by its own kind above it, so it
    /// chains downward (a rope): placing one against another of its kind adds a cell under the chain's lowest.
    /// Only with <c>needsSupport</c> and <c>support: "above"</c>. Omitted is false.</summary>
    public bool? HangsFromItself { get; set; }

    /// <summary>Whether a hanging block (<c>support: "above"</c>) also stands on a floor (a paper lantern): placed on a
    /// block's top it stands there (state bit 0 set, held by the cell below), anywhere else it hangs (bit 0 clear), its
    /// cord reaching up to whatever holds it. Give it two <c>stages</c>, the hanging and the standing model. A
    /// <c>lantern</c> always does. Omitted is false.</summary>
    public bool? HangsOrStands { get; set; }

    /// <summary>A family name: a <see cref="NeedsSupport"/> block is also held by any block of the same family in the
    /// cell holding it up, so a chain of different parts stands (a stalactite's tip under its middle under its base).
    /// Only with <c>needsSupport</c>. Omitted means only a solid block holds it.</summary>
    public string? SupportKin { get; set; }

    /// <summary>
    /// Which neighbor holds a <see cref="NeedsSupport"/> block up: <c>"below"</c> (the default: a
    /// flower, a floor torch), <c>"above"</c> (a hanging lantern: the cell over it, so it is placed
    /// against a block's underside) or <c>"attached"</c> (a wall torch): the cell behind the
    /// block's front, opposite the horizontal facing its state byte carries. Only legal with
    /// <c>needsSupport</c>, and <c>"attached"</c> also needs <c>facing</c>.
    /// </summary>
    public string? Support { get; set; }

    /// <summary>The one named block allowed to hold this floor-supported fragile block.
    /// When set it replaces, rather than extends, the ordinary solid-holder rule.</summary>
    public string? SupportBlock { get; set; }

    /// <summary>
    /// Atlas tile of a leaf block's bushy fringe: a sparse quad drawn in front of every face that looks
    /// out of the canopy, reaching past the cell's edges so the outline breaks into loose clumps
    /// (<c>LeafFringe</c>). Only legal on a cutout block that bakes as a plain greedy cube; on a
    /// <see cref="BiomeTint"/> block the fringe takes the same palette, so name a gray tile there.
    /// </summary>
    public string? Fringe { get; set; }

    /// <summary>
    /// Atlas tile of a turf block's skirt: long blades that hang off the block's top edge at an angle, in front of
    /// each open side (<c>GrassSkirt</c>). A cutout tile, gray beside a <see cref="BiomeTint"/>, whose
    /// palette then colors it.
    /// </summary>
    public string? Skirt { get; set; }

    /// <summary>The top's texture as a sheet of 3 by 3 tiles (<see cref="EdgeSheets"/>): the top in the middle and around it
    /// what the block lays on the tops of the blocks beside it (<c>TopSpread</c>), cut out. With a <see cref="BiomeTint"/>
    /// it is gray, and the tint names the sheet's tiles for the block's own faces. Needs a
    /// <see cref="SpreadRank"/>.</summary>
    public string? EdgeSheet { get; set; }

    /// <summary>Which of two blocks with an <see cref="EdgeSheet"/> lies on the other: the higher rank does, and of two
    /// different blocks of one rank the one whose position hashes higher. Above 0; a block without a sheet takes every one.</summary>
    public float? SpreadRank { get; set; }

    /// <summary>The only blocks this one spreads onto, by name or by tag (<c>["#ore"]</c>); omitted means every block. Not
    /// together with a <see cref="SpreadBlacklist"/>: both are then ignored, with a warning.</summary>
    public string[]? SpreadWhitelist { get; set; }

    /// <summary>The blocks this one never spreads onto, written like the <see cref="SpreadWhitelist"/>.</summary>
    public string[]? SpreadBlacklist { get; set; }

    /// <summary>
    /// Atlas tile of the crystals that grow out of the block's open faces (<c>FaceCluster</c>): four strips of
    /// facet shades. Only legal on an opaque block that bakes as a
    /// plain greedy cube. The tile shares the block's <see cref="Material"/> and <see cref="Emissive"/>.
    /// </summary>
    public string? Crystals { get; set; }

    /// <summary>Color of the sparkles that come off the <see cref="Crystals"/>, sRGB [r, g, b] in 0..255; white by
    /// default. Only legal beside them.</summary>
    public float[]? Shine { get; set; }

    /// <summary>
    /// Atlas tile of the low, flat-topped rocks that sit in the block's open faces (<c>FaceCluster</c>), which every ore
    /// has: two patches of flat top over four strips of side shades. Bound to
    /// the same rules as <see cref="Crystals"/>, and a block has one or the other.
    /// </summary>
    public string? Rocks { get; set; }

    /// <summary>The blocks a placement stacks on this one, bottom to top (a utility pole's upper parts), all or none
    /// placed. Each names the one below it in <c>supportBlock</c> and sets <c>breaksHolder</c>, so the whole comes down
    /// from any cell.</summary>
    public string[]? Raises { get; set; }

    /// <summary>Whether mining this <see cref="SupportBlock"/> dependent also breaks the holder under it, so a
    /// two-cell plant comes down whole from either cell (the tall fern's top). Only legal with
    /// <c>supportBlock</c>.</summary>
    public bool? BreaksHolder { get; set; }

    /// <summary>
    /// Whether a <see cref="NeedsSupport"/> block is only held up by a full block face: a solid block whose model fills
    /// its cell, or tree wood at full thickness. A torch never mounts on a branch, a waystone, stairs or a slab. Only
    /// legal with <c>needsSupport</c>.
    /// </summary>
    public bool? SupportFullFace { get; set; }

    /// <summary>
    /// <c>"horizontal"</c> marks a block whose state byte's low two bits are a horizontal facing
    /// (north -Z = 0, south +Z = 1, west -X = 2, east +X = 3): its model and hitbox are authored
    /// with the front on north and pre-turned to all four (see <see cref="HorizontalFacing"/>).
    /// Only on the <c>model</c> renderer, never with a fluid, falls or stackMax (each owns the
    /// state byte). <c>"any"</c> marks a block mounted on any of the six faces of its holder (a wire connector), authored
    /// standing on a floor (<see cref="Shapes.FaceMount"/>); it needs <c>needsSupport</c>. Omitted means the block has no
    /// facing.
    /// </summary>
    public string? Facing { get; set; }

    /// <summary>
    /// Whether a placement faces the block along the placing player's horizontal look direction
    /// (stairs: looking north places them climbing north), instead of leaving the facing at 0.
    /// Only legal with <c>facing: "horizontal"</c> and never on an attached block, whose facing
    /// names the wall it hangs on. Omitted means false.
    /// </summary>
    public bool? FacingFromLook { get; set; }

    /// <summary>
    /// With <c>facingFromLook</c>, the block's front turns toward the placing player (a chest: its latch faces the
    /// one who placed it) instead of along the look, a half turn from it. Only legal with <c>facingFromLook</c>.
    /// Omitted means false.
    /// </summary>
    public bool? FacesViewer { get; set; }

    /// <summary>
    /// A log's placement picks its axis from the face it is placed against: a floor or ceiling stands it upright, a
    /// wall lays it along that wall's normal, whichever way the player faces (<c>Placement.LogState</c>). Only legal on tree wood
    /// (a placed log's state byte holds the axis, <c>WoodState.LyingX</c>), on a <c>facing: "horizontal"</c> block
    /// authored along Z (a hollow log, which also bakes an upright shape) and on a block with three <c>stages</c>, its
    /// upright shape, the one along Z and the one along X (a squared timber). Omitted means false.
    /// </summary>
    public bool? AxisFromFace { get; set; }

    /// <summary>
    /// Makes the block openable (a trapdoor, a door half): right-click flips the open bit in its
    /// state byte (<see cref="DoorState"/>) and the block is then drawn and hit with this object's
    /// <c>model</c> and <c>hitbox</c>, authored facing north like the closed ones. Only legal with
    /// <c>facing: "horizontal"</c> on the <c>model</c> renderer.
    /// </summary>
    public OpenDefinition? Open { get; set; }

    /// <summary>
    /// Marks this block as a tree stump: what a felled trunk leaves standing at its root (named by that
    /// log's <c>wood.stump</c>). Mining it gives its loot like any block; a stump takes a log on top.
    /// </summary>
    public bool? Stump { get; set; }

    /// <summary>
    /// Lets a block that is not tree wood (a hollow log) stand on a stump like a log does: <c>split</c> names the loot
    /// table an axe splits it into and <c>hits</c> how many axe blows that takes. A tree's wood sets the same through
    /// <c>wood.split</c> and <c>wood.splitHits</c>.
    /// </summary>
    public StumpLogDefinition? StumpLog { get; set; }

    /// <summary>
    /// The atlas tile the cut face of this log wears when an axe splits it on a stump: its species' hollow-log inner
    /// wood. Required on every block that splits (<c>wood.split</c> or <c>stumpLog</c>), illegal on any other.
    /// </summary>
    public string? SplitFace { get; set; }

    /// <summary>What a block that stands on a stump splits into, and in how many blows (see <see cref="StumpLog"/>).</summary>
    public sealed class StumpLogDefinition
    {
        /// <summary>The loot table the log splits into (required).</summary>
        public string? Split { get; set; }

        /// <summary>Axe blows a split takes; omitted means <c>StumpConfig.DefaultSplitHits</c>.</summary>
        public int? Hits { get; set; }
    }

    /// <summary>
    /// Makes this block the lower half of a block two cells tall (a door): the block named here
    /// fills the cell above it. Placement writes both halves with one state byte (and needs both
    /// cells free), breaking either removes the other and drops this block once, and an openable
    /// pair opens and shuts together. The upper half must set <c>hasItem: false</c> and agree with
    /// this block on <c>facing</c> and <c>open</c>.
    /// </summary>
    public string? UpperHalf { get; set; }

    /// <summary>
    /// The other half of a block two cells wide (a workbench, <c>"block/workbench_side"</c>): placing this block writes
    /// the side half into the cell to the placing player's right (or shifts this half one cell left when only that is
    /// free), breaking either removes the other and drops this block once. Both halves face the same way
    /// (<c>facing: horizontal</c>, from the look, toward the player); the side half must set <c>hasItem: false</c>.
    /// </summary>
    public string? SideHalf { get; set; }

    /// <summary>
    /// With <see cref="SideHalf"/>: the side half goes into the cell behind this block's front, away from the placing
    /// player, so the pair lies along its facing (a sarcophagus) instead of across it (or this half moves one cell
    /// toward the player when only that is free).
    /// </summary>
    public bool? SideHalfBehind { get; set; }

    /// <summary>
    /// The upgrades a crafting station can carry (a workbench's saw and the King's Jaw), at most six, each set by a
    /// right-click with its item and shown by its models; a recipe that names one in its <c>upgrade</c> crafts only near
    /// a station carrying it. Each row's state bit sits beside the facing, so only on a <c>facing: "horizontal"</c> block
    /// that owns the rest of its state byte (no <c>open</c>, <c>axisFromFace</c>, stages or multiblock). Omitted for none.
    /// </summary>
    public UpgradeDefinition[]? Upgrades { get; set; }

    /// <summary>One row of <see cref="Upgrades"/>.</summary>
    public sealed class UpgradeDefinition
    {
        /// <summary>The name a recipe's <c>upgrade</c> gives it, e.g. <c>saw</c>; unique on the station.</summary>
        public string? Name { get; set; }

        /// <summary>The item that sets it and comes back when it is taken off or the station breaks, e.g.
        /// <c>item/kings_jaw</c>.</summary>
        public string? Item { get; set; }

        /// <summary>A tag whose members set it too, e.g. <c>saw</c>; optional.</summary>
        public string? Tag { get; set; }

        /// <summary>How the crafting list names it, e.g. <c>a saw</c>; default the item's name.</summary>
        public string? Label { get; set; }

        /// <summary>The main half's model while it carries this (a model file or inline object, facing north);
        /// optional.</summary>
        public JsonElement Model { get; set; }

        /// <summary>A two-cell station's side half's model while it carries this; optional, only with
        /// <c>sideHalf</c>.</summary>
        public JsonElement SideModel { get; set; }

        /// <summary>Whether an assembler works the recipes that name this upgrade too, wearing the tool in its chests
        /// instead of one on a station; default false.</summary>
        public bool? Assembler { get; set; }
    }

    /// <summary>
    /// The block a placement against a block's side becomes instead of this one (a torch's
    /// <c>"block/wall_torch"</c>), facing away from the wall it was placed on; a placement on top
    /// keeps this block and one under a ceiling is refused. The wall block needs
    /// <c>facing: "horizontal"</c> and <c>support: "attached"</c>, and is picked as this block. This block may only have a
    /// facing of its own that comes from the look (<c>facingFromLook</c>, a sign).
    /// </summary>
    public string? WallBlock { get; set; }

    /// <summary>
    /// The block a middle-click picks instead of this one: a worldgen-only block picked as its
    /// plain counterpart (a hollow log picks its species' log). It must be another registered
    /// block that has an item, and this block must set <c>hasItem: false</c>.
    /// </summary>
    public string? PickAs { get; set; }

    /// <summary>
    /// Whether a block placement aimed at this block fills the block's own cell instead of the
    /// cell across the hit face, discarding whatever it held (layered snow: a block placed against
    /// a partial drift replaces it rather than hovering a layer above the ground). Only fires while
    /// the cell is not solid, so a full snow stack behaves like an ordinary block, and the
    /// displaced block drops nothing. Independent of <see cref="NeedsSupport"/>, which is what a
    /// fluid flow and a bucket pour may overwrite.
    /// </summary>
    public bool? ReplaceableByPlacement { get; set; }

    /// <summary>
    /// The full tile a dense plant shows from far off, as seen from above: in the far LOD and on the map it covers the
    /// ground it stands on, the way snow does, with this tile on top (a wheat field stays golden). Only on a block that is
    /// neither solid nor a fluid; omitted, such a block is not drawn there at all.
    /// </summary>
    public string? FarTop { get; set; }

    /// <summary>Marks the block as gravity-affected (sand, gravel): it topples into a falling
    /// entity when the cell below it stops being solid. Never combines with
    /// <see cref="Fluid"/> or <see cref="NeedsSupport"/>.</summary>
    public bool? Falls { get; set; }

    /// <summary>Marks the block as a fluid: flows, is replaceable, never collides or drops.
    /// The registry forces the flags that follow from it rather than trusting the file.</summary>
    public bool? Fluid { get; set; }

    /// <summary>How the block burns (<see cref="FlammableDefinition"/>): <c>true</c> for kindling (a leaf, a plant),
    /// <c>false</c> for a wooden block that must not burn, a pair <c>[catch, burn]</c> or an object. Left out, a
    /// block of wood burns as wood and anything else not at all (<c>BurnRules</c>). Never on a fluid or a multiblock
    /// cell.</summary>
    public FlammableDefinition? Flammable { get; set; }

    /// <summary>Whether a shattering spell (an echo pulse, a phasing spell) breaks the block away to air, with no
    /// loot, where the world generated it (never a player-placed cell). Default false; never on a fluid, a
    /// multiblock cell or an unbreakable block.</summary>
    public bool? Shatters { get; set; }

    /// <summary>Whether the block is never removed by any gameplay path (mining, creative,
    /// blasts, fluids, buckets, status effects, spells); only the collapse writer
    /// (<c>Chunk.CollapseWriteAt</c>) may replace it. Default false; never on a fluid.</summary>
    public bool? Unbreakable { get; set; }

    /// <summary>Whether the block is unbreakable while the structure holding it stands unconquered (a desert pyramid's
    /// bricks until its pharaoh falls): every gameplay path that refuses an <see cref="Unbreakable"/> block refuses this
    /// one too where the world's site lock (<c>ChunkManager.SiteLock</c>) holds its cell, and treats it as an ordinary
    /// block everywhere else. Default false; the same field rules as <see cref="Unbreakable"/>.</summary>
    public bool? SiteLocked { get; set; }

    /// <summary>Whether the block may be placed even where an unconquered structure refuses building (a torch in a Lost
    /// Garden's rooms, <c>GardenManager.RefusesPlacing</c>). Default false.</summary>
    public bool? SitePlaceable { get; set; }

    /// <summary>Whether the block hides the sky from every cell under it inside a chunk's light
    /// volume: the battle tower's interior darkness (see <c>LightFlood</c>).
    /// Default false; only on a solid, opaque, plain model block that does not pass light.</summary>
    public bool? CoversSky { get; set; }

    /// <summary>The solid block a source of this fluid becomes under a freezing status effect
    /// (water's <c>"ice"</c>). Only on a fluid; omitted means it never freezes.</summary>
    public string? FreezesTo { get; set; }

    /// <summary>The fluid this block becomes, as a source, under a thawing status effect (ice's
    /// <c>"water"</c>). Only on a non-fluid block; omitted means it never melts.</summary>
    public string? MeltsTo { get; set; }

    /// <summary>The fluid a plant stands inside (kelp's <c>"water"</c>): its cell counts as a source of
    /// that fluid for the water around it, for swimmers and for the mesher, and breaking it leaves that
    /// source behind. Only on a non-fluid block; omitted means the block holds no fluid.</summary>
    public string? SubmergedIn { get; set; }

    /// <summary>
    /// Marks a solid block that a fluid stands in and flows through as if its cell were air (a water wheel):
    /// <c>{"fluid": "block/water", "states": 8}</c>, the fluid it takes and how many values its own state byte has. The
    /// loader makes its flooded twin, named with <see cref="Blocks.FloodedBlocks.TwinSuffix"/>, whose state byte holds the
    /// fluid's level over the block's own state (<see cref="Blocks.FloodedBlocks"/>).
    /// </summary>
    public FloodsDefinition? Floods { get; set; }

    /// <summary>The <c>floods</c> object.</summary>
    public sealed class FloodsDefinition
    {
        public string? Fluid { get; set; }
        public int? States { get; set; }
    }

    /// <summary>The name of the block this made definition is the flooded twin of, or null; set by the loader, never by a
    /// file.</summary>
    [JsonIgnore]
    public string? FloodedTwinOf { get; set; }

    /// <summary>The block of the eight rim cells around this hub (a water wheel's <c>"block/water_wheel_rim"</c>), which
    /// makes it a wheel one cell thick and three across (<see cref="Shapes.WheelShape"/>). Only on a power block; the rim
    /// block has the <c>"wheel_rim"</c> renderer.</summary>
    public string? WheelRim { get; set; }

    public LightDefinition? Light { get; set; }

    /// <summary>
    /// Where a small flame burns on the block (a torch's head), as <c>[x, y, z]</c> in 0..16 model
    /// units, authored facing north like the model and turned with a <c>facing</c> block's state:
    /// the mesher records it for the world's flame particles. Only on the <c>model</c> renderer.
    /// Omitted means no flame.
    /// </summary>
    public float[]? Flame { get; set; }

    /// <summary>
    /// Makes the block a sign players write on: the middle of its writing as <c>[x, y, z]</c> in 0..16 model units, on the
    /// front, authored facing north like the model. Only on the <c>model</c> renderer, with <c>facing: "horizontal"</c>.
    /// </summary>
    public float[]? SignFace { get; set; }

    public WoodDefinition? Wood { get; set; }

    /// <summary>Reflective surface tuning; omitted means a plain non-metallic block, which is
    /// every block but the ores.</summary>
    public MaterialDefinition? Material { get; set; }

    /// <summary>How strongly the block's textures glow on their own (bloom and a self-lit add, not
    /// voxel light - that is <see cref="Light"/>): a bare strength for every face tile, or
    /// <c>{"strength": s, "tiles": [names]}</c> for only those tiles. The per-texel mask is
    /// <c>assets/textures/blocks_emissive/&lt;tile&gt;.png</c>; a tile with none glows whole.</summary>
    public JsonElement Emissive { get; set; }

    /// <summary>Fluid tuning; only legal on a block with <see cref="Fluid"/>. Omitted means
    /// water behavior: every tick, full 7-block range, infinite sources, never hardens.</summary>
    public FlowDefinition? Flow { get; set; }

    /// <summary>What a random tick does to a cell of this block (<c>RandomTickManager</c>): a behavior
    /// name and the blocks it acts on. Omitted means random ticks pass the block by.</summary>
    public RandomTickDefinition? RandomTick { get; set; }

    /// <summary>The block's growth stages: one model per stage (2..16), picked by the cell's state byte (a crop's
    /// growth, farmland's moisture). Omitted means one model, <see cref="Model"/>, which must still name the first
    /// stage's model (the block's icon and the shared defaults come from it).</summary>
    public JsonElement[]? Stages { get; set; }

    /// <summary>What the look-at label calls the block in each of its <see cref="Stages"/>, one name per stage (a withered
    /// root that is green again). Omitted means <see cref="Name"/> in every stage.</summary>
    public string[]? StageNames { get; set; }

    /// <summary>The stage a placement starts a block of <see cref="Stages"/> in (a singing flower is planted open, though
    /// the garden's own start closed). Omitted means stage 0. Not with <see cref="StageFromLook"/>.</summary>
    public int? PlacedStage { get; set; }

    /// <summary>Whether the first four <see cref="Stages"/> are one shape in its four quarter turns, clockwise from above,
    /// stage 0 pointing to the world's +x, and a placement picks the one pointing along the placing player's look (a root
    /// channel). Needs at least four stages. Omitted means false.</summary>
    public bool? StageFromLook { get; set; }

    /// <summary>What a right-click or a scythe takes from a ripe cell (<see cref="HarvestDefinition"/>); needs
    /// <see cref="Stages"/>.</summary>
    public HarvestDefinition? Harvest { get; set; }

    /// <summary>The boxes of each of the <see cref="Stages"/>, one <c>hitbox</c> per stage, for a block whose stages differ
    /// in shape (a cut cheese). Omitted means <see cref="Hitbox"/> in every stage.</summary>
    public JsonElement[]? StageHitboxes { get; set; }

    /// <summary>What either click with a tool does to a cell (<see cref="StageWorkDefinition"/>); needs
    /// <see cref="Stages"/>.</summary>
    public StageWorkDefinition? StageWork { get; set; }

    /// <summary>The <c>stageWork</c> object (<see cref="Blocks.StageWorkProfile"/>): a click moves the cell one stage
    /// on, and past the last one the block is gone.</summary>
    public sealed class StageWorkDefinition
    {
        /// <summary>The item tag whose tools work it, never spent; required.</summary>
        public string? Tool { get; set; }

        /// <summary>The item each working gives; optional.</summary>
        public string? Gives { get; set; }

        /// <summary>The sound group of a working; omitted, the item's insert sound or the block's hit sound.</summary>
        public string? Sfx { get; set; }
    }

    /// <summary>The block a hoe turns this one into (dirt and grass into farmland); omitted means a hoe does nothing.</summary>
    public string? TillsTo { get; set; }

    /// <summary>"model" | "tree_wood" | "pebbles" | "branch_pile" | "snow_layers" |
    /// "fluid" | "quern" | "multiblock" | "multiblock_part" | "pane" | "beam" | "pipe".</summary>
    public string? Renderer { get; set; }

    /// <summary>What a <c>"pipe"</c> renderer block carries: <c>{"kind": "item" | "fluid"}</c>; required on (and only
    /// legal with) that renderer (plans/TODO.md P-20).</summary>
    public PipeDefinition? Pipe { get; set; }

    /// <summary>The <c>pipe</c> object of a pipe block.</summary>
    public sealed class PipeDefinition
    {
        public string? Kind { get; set; }
    }

    /// <summary>The structure an anchor block stands for; required on (and only legal with) the
    /// <c>"multiblock"</c> renderer.</summary>
    public MultiblockDefinition? Multiblock { get; set; }

    /// <summary>The post and arm dimensions of a <c>"pane"</c> renderer block (a fence, a wall);
    /// only legal with that renderer. Omitted means the glass pane's 2 px post and arms filling
    /// the full height (<see cref="PaneProfile.Default"/>).</summary>
    public PaneDefinition? Pane { get; set; }

    /// <summary>Marks a multiblock anchor as a kiln, which is what gives it fuel, ignition and
    /// the integrity sweep of the kiln manager, and tunes it. Only legal on the
    /// <c>"multiblock"</c> renderer.</summary>
    public KilnDefinition? Kiln { get; set; }

    /// <summary>
    /// What the block does in a power network (plans/TODO.md P-19, P-21): <c>{"kind": "shaft" | "crank" | "water_wheel" |
    /// "machine", "output", "machine": "crush" | "saw" | "bellows", "seconds"}</c>, the output (0..4, a source's full
    /// speed) required of a crank or a water wheel and refused on anything else, the machine required of a machine (and its
    /// seconds a unit, of a stamp mill or a sawmill) and refused on anything else. A power block needs
    /// <c>facing: horizontal</c> and <c>axisFromFace</c> (the axis it turns about); all but a machine are drawn spinning by
    /// the power pass, never by the chunk.
    /// </summary>
    public PowerDefinition? Power { get; set; }

    /// <summary>What the block does in an electric network (<see cref="Stations.ElectricParser"/>).</summary>
    public ElectricDefinition? Electric { get; set; }

    /// <summary>The <c>power</c> object of a power block.</summary>
    public sealed class PowerDefinition
    {
        public string? Kind { get; set; }
        public float? Output { get; set; }
        public string? Machine { get; set; }
        public float? Seconds { get; set; }
        public float? Capacity { get; set; }
        public float? Draw { get; set; }
    }

    /// <summary>Marks a multiblock anchor as a bloomery (a solid-state iron smelter: ore and fuel in, a bloom
    /// out) and sizes its shaft. Only legal on the <c>"multiblock"</c> renderer, and never together with
    /// <see cref="Kiln"/>.</summary>
    public BloomeryDefinition? Bloomery { get; set; }

    /// <summary>Marks a multiblock anchor as a coke oven (dry-burns a sealed batch) and sizes it. Only legal on the
    /// <c>"multiblock"</c> renderer, and never together with <see cref="Kiln"/> or <see cref="Bloomery"/>.</summary>
    public CokeOvenDefinition? CokeOven { get; set; }

    /// <summary>Marks a multiblock anchor as a museum pedestal, which a dinosaur's skeleton is put together on: the space it
    /// keeps free and the plate that names it. Only legal on the <c>"multiblock"</c> renderer.</summary>
    public PedestalDefinition? Pedestal { get; set; }

    /// <summary>What a player is told when a placement is refused because this block, which none sees, fills the cell
    /// (the space over a museum pedestal).</summary>
    public string? PlacementRefusal { get; set; }

    /// <summary>Marks the block as a work station (an anvil, a fleshing beam, a leather table): a stack of one input
    /// lies on it and its tool works a recipe from its folder out of the stack. Only legal on a plain model block.</summary>
    public WorkStationDefinition? Workstation { get; set; }

    /// <summary>Marks the block as a barrel: it holds liquid and what <c>recipes/barrel</c> soaks in it, or keeps things dry
    /// (<see cref="Stations.BarrelParser"/>). Only legal on a plain model block, and it needs a filled form.</summary>
    public BarrelDefinition? Barrel { get; set; }

    /// <summary>The barrel this block's item is with something in it (<c>block/barrel</c>): held as separate instances that
    /// carry the contents, and set down as that barrel, so the block itself never stands in the world.</summary>
    public string? FilledFormOf { get; set; }

    /// <summary>Marks the block as a drying rack: things hang on its pegs and dry in the open
    /// (<see cref="Stations.DryingParser"/>). Only legal on a plain model block with a horizontal facing.</summary>
    public DryingDefinition? Drying { get; set; }

    /// <summary>Marks the block as an arcana work: <c>{"kind": "alembic" | "orb_table", "tier": 1}</c>
    /// (<see cref="Stations.ArcanaWorkParser"/>). Only legal on a model block; an alembic needs an upper half.</summary>
    public ArcanaWorkDefinition? ArcanaWork { get; set; }

    /// <summary>Marks the block as a station turned by a right-click or by a shaft's end against it: <c>"grind"</c> (a
    /// quern), <c>"spin"</c> (a spinning wheel) or <c>"weave"</c> (a loom). Only legal on a quern or a plain model
    /// block.</summary>
    public string? HandStation { get; set; }

    /// <summary>The <c>"arcanaWork"</c> object.</summary>
    public sealed class ArcanaWorkDefinition
    {
        /// <summary><c>alembic</c> or <c>orb_table</c>; required.</summary>
        public string? Kind { get; set; }

        /// <summary>1 or 2; default 1.</summary>
        public int? Tier { get; set; }
    }

    /// <summary>The <c>"drying"</c> object: <c>{"capacity": 6, "hangs": [{"size": 0.44, "pegs": [[4, 13, 4, 0], ...]}]}</c>.
    /// What it dries is in <c>recipes/dry</c>.</summary>
    public sealed class DryingDefinition
    {
        /// <summary>The most weight it bears at once, 1..16; required. A piece weighs what its recipe says.</summary>
        public int? Capacity { get; set; }

        /// <summary>How its loads hang, one entry for each number of pieces that fills it (the capacity over a recipe's
        /// weight); required.</summary>
        public List<DryingHangDefinition>? Hangs { get; set; }

        /// <summary>The block the crumbs of catalyst on a piece are made of; optional.</summary>
        public string? Crust { get; set; }
    }

    /// <summary>One entry of <c>drying.hangs</c>: a load of as many pieces as it has pegs.</summary>
    public sealed class DryingHangDefinition
    {
        /// <summary>The size a piece is drawn at, in blocks; required, above 0, up to 1 (a block's own size).</summary>
        public float? Size { get; set; }

        /// <summary>Where each piece hangs, <c>[x, y, z, turn]</c> with the point in 0..16 model units, authored facing north,
        /// and the turn in degrees: what a sprite's stem is tied to, or the floor a block stands on. They fill in this order,
        /// 1..16 pegs; required.</summary>
        public float[][]? Pegs { get; set; }
    }

    /// <summary>The <c>"barrel"</c> object: <c>{"capacityMl": 1000, "stores": [{"item": "item/black_powder", "count": 10,
    /// "fill": "barrel_powder"}], "inside": {"width": 12, "floor": 1, "brim": 14}}</c>.</summary>
    public sealed class BarrelDefinition
    {
        /// <summary>Milliliters of liquid it holds, 1..10000; required.</summary>
        public int? CapacityMl { get; set; }

        /// <summary>What it keeps while it is dry, all of it side by side; optional.</summary>
        public List<BarrelStoreDefinition>? Stores { get; set; }

        /// <summary>Where its inside is, for what is drawn in it; required.</summary>
        public BarrelInsideDefinition? Inside { get; set; }
    }

    /// <summary>One entry of <c>barrel.stores</c>.</summary>
    public sealed class BarrelStoreDefinition
    {
        /// <summary>The item; required.</summary>
        public string? Item { get; set; }

        /// <summary>The most of it the barrel holds, 1..255; required.</summary>
        public int? Count { get; set; }

        /// <summary>The tile its surface is drawn with, rising to the brim as it fills (a powder), or the tile of a fuse's
        /// cord; omitted, the item lies on the floor.</summary>
        public string? Fill { get; set; }

        /// <summary>What a full store of it goes off as, <c>radius</c> and <c>damage</c> only; less of it makes a smaller
        /// blast. At most one store of a barrel has it.</summary>
        public ExplosiveDefinition? Explosive { get; set; }

        /// <summary>Makes it the fuse of the explosive store: the seconds each one burns.</summary>
        public float? Fuse { get; set; }
    }

    /// <summary>The <c>barrel.inside</c> object, in 0..16 model units.</summary>
    public sealed class BarrelInsideDefinition
    {
        /// <summary>How wide the eight-sided inside is from side to side; required.</summary>
        public float? Width { get; set; }

        /// <summary>Height of the floor; required.</summary>
        public float? Floor { get; set; }

        /// <summary>Height the surface of a full barrel stands at; required.</summary>
        public float? Brim { get; set; }
    }

    /// <summary>The <c>"workstation"</c> object: <c>{"tool": "hammer", "recipes": "forge", "surface": 0.9375}</c>.</summary>
    public sealed class WorkStationDefinition
    {
        /// <summary>The item tag whose members pick and hit on it; omitted, an empty hand does (a potter's table).</summary>
        public string? Tool { get; set; }

        /// <summary>The folder under <c>recipes/</c> its work recipes live in; required.</summary>
        public string? Recipes { get; set; }

        /// <summary>Height of the work surface in the cell, 0..1, where the stack is drawn; default 1.</summary>
        public float? Surface { get; set; }

        /// <summary>The most of one input it stacks, 1..64, when more than its largest recipe takes; optional.</summary>
        public int? Stack { get; set; }

        /// <summary>Whether its input is a pool of material (a potter's table's clay): its list offers every recipe of
        /// its folder, and a result of them put on it goes back into the pool at its recipe's cost. Default false.</summary>
        public bool? Pool { get; set; }

        /// <summary>Sound group played on it when the last hit finishes a work (<c>forge_done</c> on an anvil,
        /// <c>leather_done</c> on a fleshing beam). Omitted: its block's place group; an unknown group warns and uses
        /// that.</summary>
        public string? DoneSfx { get; set; }
    }

    /// <summary>Marks the block as a bloomery's bellows: a body landing on it beside one of a lit bloomery's
    /// tuyeres heats that bloomery, more the farther it fell. Default false.</summary>
    public bool? Bellows { get; set; }

    /// <summary>Marks the block as a cell of a Lost Garden's gate: a hand on it asks the gate to open, and it can be left
    /// out of the chunk mesh while the gate withers and is drawn moving. Default false.</summary>
    public bool? Withers { get; set; }

    /// <summary>Marks the block as one that can be left out of the chunk mesh while it is drawn moving in its cell. Default
    /// false.</summary>
    public bool? MovesInPlace { get; set; }

    /// <summary>Marks the block as a bell: a right-click strikes it, and it swings and sounds for everyone near
    /// (<c>BellSwings</c>). Its state byte holds the last stroke. Implies <c>movesInPlace</c>. Default false.</summary>
    public bool? Bell { get; set; }

    /// <summary>Marks the block as one that shuts a doorway only while a fight lasts (a burial chamber's slab): it can be left
    /// out of the chunk mesh and drawn moving, and a chunk is always saved with air in its place. Default false.</summary>
    public bool? FightSeal { get; set; }

    /// <summary>Marks the block as a fluid outlet (plans/TODO.md P-20): a fluid pipe reaches into it, and a source the pipe
    /// delivers to it pours into the cell under it. Default false.</summary>
    public bool? FluidOutlet { get; set; }

    /// <summary>Marks the block as a smeltery's faucet: set against an alloy furnace, a right-click pours the furnace's
    /// picked metal into the cast mold under it. Default false.</summary>
    public bool? Faucet { get; set; }

    /// <summary>
    /// Marks <c>texture</c> as a spritesheet of animation frames (the fluids, the mires). Each frame is sliced into
    /// layers of its own (one per block of its <c>span</c>) and the world shader cycles through them at <c>fps</c>; see
    /// <see cref="VoxelEngine.Content.TextureSheet"/>.
    /// </summary>
    public SpritesheetDefinition? Spritesheet { get; set; }

    /// <summary>The <c>spritesheet</c> object: the texture and its grid, the frame count, the playback rate and the span.</summary>
    public sealed class SpritesheetDefinition
    {
        /// <summary>The block texture file name, without extension, under <c>assets/textures/blocks</c>.</summary>
        public string? Texture { get; set; }

        /// <summary>Cells across the texture.</summary>
        public int? Cols { get; set; }

        /// <summary>Cells down the texture.</summary>
        public int? Rows { get; set; }

        /// <summary>Frames used, from the top-left cell; defaults to the whole grid.</summary>
        public int? Frames { get; set; }

        /// <summary>Frames per second; defaults to 8.</summary>
        public float? Fps { get; set; }

        /// <summary>Blocks one frame's pattern spans each way; defaults to 1 (the frame is one tile).</summary>
        public int? Span { get; set; }
    }

    /// <summary>Marks the block as a chest: a right-click opens it and it holds `slots` stacks, kept by the chest
    /// manager (a block entity). `loot` names the loot table a never-opened one rolls at first open or break (a ruin
    /// chest); a crafted chest names none. `skin` names the texture the shared chest model wears in the world. Only
    /// legal on the `model` renderer.</summary>
    public ChestDefinition? Chest { get; set; }

    /// <summary>Individual fuelled lantern, carried as an instance; placed, it is its <see cref="LitBlock"/> while it has
    /// fuel.</summary>
    public bool Lantern { get; set; }

    /// <summary>The block a placed <c>lantern</c> is while it has fuel (<c>"block/burning_lantern"</c>): another
    /// <c>lantern</c> that emits light and has no item of its own, picked and dropped as this one. Every lantern with an
    /// item names one.</summary>
    public string? LitBlock { get; set; }

    /// <summary>A crucible or bucket standing on the ground (the block an item <c>standsAs</c>): the block holds the vessel's own stack in
    /// <c>StandingCrucibleManager</c>, so it is never an item of its own (needs <c>hasItem</c> false).</summary>
    public bool CrucibleStand { get; set; }

    /// <summary>A buffer stop: a cart that reaches the end of track where it stands is thrown back instead of rolling off
    /// (<c>Railway.RailWorld.IsBufferAt</c>).</summary>
    public bool RailBuffer { get; set; }

    /// <summary>The <c>chest</c> object.</summary>
    public sealed class ChestDefinition
    {
        /// <summary>Slots, 1..<see cref="ChestConfig.MaxSlots"/>.</summary>
        public int? Slots { get; set; }

        /// <summary>The skin the shared chest model wears in the world: the name of a PNG under
        /// <c>assets/textures/chests</c>, laid out like the model's own texture. Required.</summary>
        public string? Skin { get; set; }

        /// <summary>The Blockbench model of the chest's own, the name of a <c>.bbmodel</c> under
        /// <c>assets/models/block</c> with the shared chest model's two groups (<c>Base</c>, <c>Lid</c>); the skin is then laid
        /// out like that model's texture. Omitted for the shared chest model.</summary>
        public string? Model { get; set; }

        /// <summary>The loot table a never-opened chest rolls; omitted for an ordinary chest.</summary>
        public string? Loot { get; set; }

        /// <summary>The loot tables of a tiered chest, by tier: worldgen carries the tier in the cell's state bits
        /// 2-7, and the last entry is used for any higher tier. Exclusive with <see cref="Loot"/>.</summary>
        public string[]? Tiers { get; set; }

        /// <summary>The item (<c>item/name</c>) that unlocks a locked chest: its first opening takes one from the
        /// opener's inventory and is refused without one. Omitted for a chest anyone opens.</summary>
        public string? Lock { get; set; }
    }

    /// <summary>Marks the block as a spell builder station: a right-click opens the spell
    /// builder UI client-side. No block entity. Legal on any block.</summary>
    public bool? SpellBuilder { get; set; }

    /// <summary>Marks the block as a waystone: a right-click discovers it, and from a discovered one a player
    /// teleports to the others. Its name and first discoverer live in the world's waystone registry, created on
    /// first use, so the block itself keeps no state. Legal on any block.</summary>
    public bool? Waystone { get; set; }

    /// <summary>The pattern a waystone's generated name follows, its random part standing in for <c>{name}</c> (the
    /// pyramid's "Tomb of {name}"); null for the plain random name. Only on a waystone, with <c>{name}</c> once.</summary>
    public string? WaystoneName { get; set; }

    /// <summary>
    /// How many units of this block stack in one cell, candle-style (pebble piles hold up to
    /// 3, branch piles up to 4). The count lives in the chunk's state byte: 0 means "untouched worldgen" (the
    /// feature's own default, e.g. the pebble position hash) and 1..max is an explicit
    /// player-built pile. Only legal with a pile renderer (<c>"pebbles"</c> or
    /// <c>"branch_pile"</c>) for now;
    /// never combines with <see cref="Fluid"/> or <see cref="Falls"/> (a toppled pile would
    /// have nowhere to keep its count).
    /// </summary>
    public int? StackMax { get; set; }

    /// <summary>
    /// Stack count at which a stack block turns solid (layered snow is walked through until a full
    /// stack). Only legal on a stack block that is not already solid; 0 or omitted means the block's
    /// solidity never depends on its stack.
    /// </summary>
    public int? StackSolidAt { get; set; }

    /// <summary>Makes the block an explosive (<see cref="Content.ExplosiveProfile"/>): fire and other blasts light it, and
    /// it goes off when its fuse has burnt down. Breaking it by hand only takes it. Omitted for a block that is none.</summary>
    public ExplosiveDefinition? Explosive { get; set; }

    /// <summary>
    /// Custom selection boxes in cell-local 0..1 space: either a single
    /// <c>{"min": [x,y,z], "max": [x,y,z]}</c> object or an array of them.
    /// Omitted means the full cube. Undefined when the author wrote nothing.
    /// </summary>
    public JsonElement Hitbox { get; set; }

    /// <summary>
    /// Whether bodies collide with the declared <c>hitbox</c> boxes instead of the whole cell,
    /// the way tree wood collides with its drawn shape, so a low slab is stepped onto and
    /// stood on rather than walling its cell off. Requires <c>hitbox</c>, <c>solid: true</c>,
    /// no <c>stackMax</c> and not a fluid. Omitted means false.
    /// </summary>
    public bool? CollidesByHitbox { get; set; }

    /// <summary>
    /// A floating pad (the lily pad): bodies stand on it by its hitbox, but a swimmer whose feet are well under it
    /// swims through it and breaks it, unless it is surfacing gently (see <c>LilyPads</c>). Requires
    /// <c>collidesByHitbox</c>. Omitted means false.
    /// </summary>
    public bool? SwimBreaks { get; set; }

    /// <summary>Loot table name, or "none" for nothing. Omitted: the table sharing this
    /// block's name if one exists, otherwise the block drops itself.</summary>
    public string? Loot { get; set; }

    /// <summary>
    /// A sleeper bed: the entity name of the mob that lies asleep on it (a dungeon's bedroll). While its state's
    /// <c>SleeperBed.VacatedBit</c> is clear, its sleeper is spawned dormant on it near a player and the bit is set once
    /// that sleeper wakes or dies, so it never comes back. The entity's model must author a <c>sleep</c> clip.
    /// Omitted: not a bed.
    /// </summary>
    public string? Sleeper { get; set; }

    /// <summary>
    /// Sound group played while this block is mined (see <see cref="SfxManager"/>), e.g.
    /// <c>"hit_rock"</c> or <c>"hit_wood"</c>. Omitted, or naming a group with no files under
    /// <c>assets/sfx</c>, falls back to <see cref="SfxLibrary.DefaultGroup"/> with a warning.
    /// </summary>
    public string? Sfx { get; set; }

    /// <summary>
    /// Sound group played where this block is placed or lands after a fall. Omitted: the place group of the
    /// <see cref="Sfx"/> material (<see cref="BlockSounds.PlaceGroupFor"/>, e.g. <c>place_stone</c> for
    /// <c>hit_rock</c>). An unknown group warns and falls back to that default.
    /// </summary>
    public string? PlaceSfx { get; set; }

    /// <summary>
    /// Sound group played where this block breaks. Omitted: the break group of the <see cref="Sfx"/> material
    /// (<see cref="BlockSounds.BreakGroupFor"/>). An unknown group warns and falls back to that default.
    /// </summary>
    public string? BreakSfx { get; set; }

    /// <summary>
    /// Sound group played where a body lands on this block after a fall. Omitted: the land group of the
    /// <see cref="Sfx"/> material (<see cref="BlockSounds.LandGroupFor"/>, e.g. <c>land_wood</c> for <c>hit_wood</c>).
    /// An unknown group warns and uses that default.
    /// </summary>
    public string? LandSfx { get; set; }

    /// <summary>
    /// Sound group played where this block is put into a station. Omitted: the insert group of the <see cref="Sfx"/>
    /// material (<see cref="BlockSounds.InsertGroupFor"/>). An unknown group warns and uses that default.
    /// </summary>
    public string? InsertSfx { get; set; }

    /// <summary>
    /// Sound group of the subtle footstep an entity walking on top of this block makes (see
    /// <see cref="Footsteps"/>), e.g. <c>step_dirt</c>. Omitted: the step group of the <see cref="Sfx"/> material
    /// (<see cref="BlockSounds.StepGroupFor"/>). An unknown group warns and uses that default.
    /// </summary>
    public string? StepSfx { get; set; }

    /// <summary>
    /// How clearly a footprint left on this block shows, 0 (none) to 1. Unset is the faint
    /// <see cref="FootprintConfig.DefaultVisibility"/>; soft ground (dirt, mud) sets more, sand and snow most.
    /// </summary>
    public float? FootprintVisibility { get; set; }

    /// <summary>Seconds a footprint left on this block lasts. Unset is the short
    /// <see cref="FootprintConfig.DefaultPersistenceSeconds"/>; softer ground keeps its prints longer.</summary>
    public float? FootprintPersistence { get; set; }

    /// <summary>
    /// How reflective the block's surface is. Omitting the whole object (every block but the
    /// ores) leaves it perfectly diffuse and costs nothing at render time: the fragment shader
    /// branches on metallic being positive, and that branch is uniform across a quad.
    /// The <em>shape</em> of the surface is not here - it comes from the matching tangent-space
    /// normal map in <c>assets/textures/blocks_material/</c>, keyed by the same texture name.
    /// </summary>
    public sealed class MaterialDefinition
    {
        /// <summary>How metallic the surface reads, 0..1. 0 (the default) is an ordinary diffuse
        /// block. Higher values trade diffuse albedo for an albedo-tinted specular, which is what
        /// makes metal read as metal without HDR headroom: a dark body with a bright highlight.</summary>
        public float? Metallic { get; set; }

        /// <summary>Surface roughness, 0..1: lower is a tighter, sharper highlight. Default 1
        /// (fully rough). Obsidian's polished glass sits near 0.06, coal's dull rock near 0.55.</summary>
        public float? Roughness { get; set; }

        /// <summary>Multiplier on the normal map's relief, 0..4. Default 1, which uses the map as
        /// generated; this is the knob for retuning a surface without regenerating its art.</summary>
        public float? NormalStrength { get; set; }
    }

    /// <summary>
    /// What a multiblock anchor is built from: the block that fills the rest of its cells once it stands (invisible, the
    /// anchor draws the whole structure), and the plain blocks it is built of and reverts to, either a cube of one
    /// (<see cref="Source"/>, <see cref="Size"/>) or any shape of any blocks (<see cref="Layers"/>, <see cref="Key"/>).
    /// </summary>
    public sealed class MultiblockDefinition
    {
        /// <summary>Block filling the non-anchor cells; must use the
        /// <c>"multiblock_part"</c> renderer.</summary>
        public string? Part { get; set; }

        /// <summary>Plain block a cube is built from, and what each cell turns back
        /// into when the structure is broken, e.g. <c>"block/mud_bricks"</c>. Not with <see cref="Layers"/>.</summary>
        public string? Source { get; set; }

        /// <summary>Edge length of the cube in cells, 2..4; default 2 (the kiln). The
        /// model is authored in 0..16 * size model units.</summary>
        public int? Size { get; set; }

        /// <summary>
        /// A structure of any shape, drawn from the ground up: each layer its rows from the front (north) back, each row
        /// its cells from west to east, the way the model and the boxes are authored and a structure template is drawn.
        /// A letter is a block of <see cref="Key"/>, a space a cell that is no part of the structure and is left alone,
        /// and a dot one that must be air for it to form. At most 4 cells a side.
        /// </summary>
        public string[][]? Layers { get; set; }

        /// <summary>The block each letter of <see cref="Layers"/> stands for: <c>{"S": "block/stone_bricks"}</c>.</summary>
        public Dictionary<string, string>? Key { get; set; }

        /// <summary>The structure's shape when it does not fill its cells: one <c>{min, max}</c> box or an
        /// array of them in volume cell space, authored with the front on north like the model. Every
        /// cell of the structure must hold a piece of it, and no other cell may. Omitted, every cell is a full cube.</summary>
        public JsonElement Boxes { get; set; }

        /// <summary>A found part the structure needs: the blocks only become it when a right-click fits this
        /// item into the finished shell, and breaking it hands the item back. Omitted, a bare hand builds it.</summary>
        public FittingDefinition? Fitting { get; set; }
    }

    /// <summary>A <c>"fitting"</c> object: <c>{"item": "item/alloy_crucible", "hint": "..."}</c>, both required.</summary>
    public sealed class FittingDefinition
    {
        /// <summary>The part's item.</summary>
        public string? Item { get; set; }

        /// <summary>The one line a player is shown while the part is missing, naming where to look.</summary>
        public string? Hint { get; set; }
    }

    /// <summary>The <c>"open"</c> object: what an openable block looks like and is hit as while
    /// open. The model and the hitbox are required.</summary>
    public sealed class OpenDefinition
    {
        /// <summary><c>"side"</c> for a block that swings about a vertical hinge on its left-hand edge (a door): it
        /// may hang mirrored on its right-hand edge instead, pairs with a mirrored neighbor into a double door and
        /// swings smoothly (<see cref="BlockType.SideHinged"/>). Omitted for a block that only flips (a trapdoor).</summary>
        public string? Hinge { get; set; }

        /// <summary>The sound group of the block opening or shutting, for one that only flips (a crate's lid); a
        /// side-hinged door has the doors' own. Omitted is silence.</summary>
        public string? Sfx { get; set; }

        /// <summary>The open model: a model file name or an inline model object, facing north.</summary>
        public JsonElement Model { get; set; }

        /// <summary>The open selection (and, with <c>collidesByHitbox</c>, collision) boxes, in the
        /// same schema as the block's <c>hitbox</c>, facing north.</summary>
        public JsonElement Hitbox { get; set; }
    }

    /// <summary>
    /// The <c>"kiln"</c> object of a kiln anchor: <c>{"fuelCap": 8, "meltSpeed": 1.5}</c>. Every
    /// field is optional; <c>{}</c> is the plain kiln (fuel cap 4, speed 1, no alloying).
    /// </summary>
    public sealed class KilnDefinition
    {
        /// <summary>Units of fuel the hearth holds, 1..64. Default 4.</summary>
        public int? FuelCap { get; set; }

        /// <summary>Multiplier on the melt pace, above 0 and at most 8. Default 1.</summary>
        public float? MeltSpeed { get; set; }

        /// <summary>Multiplier on the pace of the bake chamber, above 0 and at most 8. Default 1.</summary>
        public float? BakeSpeed { get; set; }

        /// <summary>Whether the kiln may hold two metals and alloy them. Default false.</summary>
        public bool? CanAlloy { get; set; }

        /// <summary>The item tag the hearth burns (<c>tags/&lt;name&gt;.json</c>). Default: any fuel.</summary>
        public string? Fuels { get; set; }

        /// <summary>Whether it is a boiler: lit, with water at it, it steams a steam engine against it. Default false.</summary>
        public bool? Boiler { get; set; }

        /// <summary>Units of one bake input the bake chamber holds, 0..64. Default 0 (no bake chamber).</summary>
        public int? BakeCap { get; set; }

        /// <summary>Cold metal pieces its fire heats at once, 0..64. Default 0 (heats none).</summary>
        public int? ReheatCap { get; set; }

        /// <summary>Milliliters the structure holds as its own vessel (a smeltery), 0..100000. Default 0 (melts into a
        /// crucible).</summary>
        public int? VesselMl { get; set; }

        /// <summary>A cold molten material with <c>burnSeconds</c> its fire also burns, out of a tank of its own that a
        /// fluid pipe or a bucket fills. Needs <see cref="LiquidMl"/>.</summary>
        public string? Liquid { get; set; }

        /// <summary>Milliliters of <see cref="Liquid"/> the tank holds, 1..60000.</summary>
        public int? LiquidMl { get; set; }

        /// <summary>How a smeltery carburizes iron blooms into steel; null when it does not.</summary>
        public CarburizeDefinition? Carburize { get; set; }
    }

    /// <summary>The <c>"carburize"</c> object of a smeltery's kiln: <c>{"input", "carburizer", "result", "seconds",
    /// "cap", "tuyeres"}</c>, the three item names and the tuyeres required.</summary>
    public sealed class CarburizeDefinition
    {
        public string? Input { get; set; }
        public string? Carburizer { get; set; }
        public string? Result { get; set; }
        public float? Seconds { get; set; }
        public int? Cap { get; set; }
        public int[][]? Tuyeres { get; set; }

        /// <summary>A found part the carburizer needs fitted (a right-click with it on the smeltery) before anything
        /// packs into it; optional.</summary>
        public FittingDefinition? Fitting { get; set; }
    }

    /// <summary>The <c>"pedestal"</c> object of a museum pedestal's anchor; every field is required
    /// (<see cref="Fossils.PedestalProfile"/>). Cells and points are authored like the model, the front on north.</summary>
    public sealed class PedestalDefinition
    {
        /// <summary>What a save calls this pedestal, 1..31: never changed and never given to another.</summary>
        public byte SaveId { get; set; }

        /// <summary>The block that fills the space.</summary>
        public string? Space { get; set; }

        /// <summary>The space it keeps free, from its first cell up to, and without, its last: whole cells from the volume's
        /// low corner, over the plinth and as far past it as the skeleton reaches. At least four cells along the front.</summary>
        public int[]? From { get; set; }

        /// <inheritdoc cref="From"/>
        public int[]? To { get; set; }

        /// <summary>The middle of the brass plate's face, and its width and height, in cells.</summary>
        public float[]? Plate { get; set; }

        /// <inheritdoc cref="Plate"/>
        public float[]? PlateSize { get; set; }
    }

    /// <summary>The <c>"cokeOven"</c> object of a coke oven anchor; every field is required
    /// (<see cref="Stations.CokeOvenProfile"/>).</summary>
    public sealed class CokeOvenDefinition
    {
        /// <summary>Charges of one recipe a batch holds, 1..64.</summary>
        public int LoadCap { get; set; }

        /// <summary>Units of fuel the firebox holds, 1..64.</summary>
        public int FuelCap { get; set; }

        /// <summary>Seconds of fire every batch takes on top of its charges.</summary>
        public float KindleSeconds { get; set; }

        /// <summary>The cold molten material its batches sweat out.</summary>
        public string? Liquid { get; set; }

        /// <summary>Milliliters of it the trough holds, 1..60000.</summary>
        public int TankMl { get; set; }
    }

    /// <summary>The <c>"bloomery"</c> object of a bloomery anchor: <c>{"oreCap": 4, "fuelCap": 4}</c>, both
    /// optional (<c>{}</c> is the plain bloomery).</summary>
    public sealed class BloomeryDefinition
    {
        /// <summary>Units of crushed ore the shaft holds, 1..64. Default 4.</summary>
        public int? OreCap { get; set; }

        /// <summary>Units of fuel the shaft holds, 1..64. Default 4.</summary>
        public int? FuelCap { get; set; }

        /// <summary>Cold metal pieces its fire heats at once, 0..64. Default 0 (heats none).</summary>
        public int? ReheatCap { get; set; }

        /// <summary>The item the shaft smelts (a name like <c>item/crushed_iron</c>). Required.</summary>
        public string? Ore { get; set; }

        /// <summary>The item a well-smelted unit becomes. Required.</summary>
        public string? Bloom { get; set; }

        /// <summary>The cells, in the volume's authored (north-facing) local space, just outside the structure where a
        /// bellows works it: each sits against a tuyere, a hole in the bloomery's wall. Required, at least one.</summary>
        public int[][]? Tuyeres { get; set; }

        /// <summary>The item tag the shaft burns (<c>tags/&lt;name&gt;.json</c>). Default: any fuel.</summary>
        public string? Fuels { get; set; }
    }

    /// <summary>
    /// The <c>"pane"</c> object, in pixels of a 16-pixel block: <c>{"post": 4, "arm": 2,
    /// "rails": [[6, 9], [12, 15]]}</c> is a fence. Every field is optional and defaults to the
    /// glass pane's (post 2, arm as wide as the post, one rail filling the full height).
    /// </summary>
    public sealed class PaneDefinition
    {
        /// <summary>The full-height center post's width, 1..16 px. Default 2.</summary>
        public int? Post { get; set; }

        /// <summary>Every arm's width, 1..post px. Default: the post's width.</summary>
        public int? Arm { get; set; }

        /// <summary>The height bands every arm fills, <c>[bottom, top]</c> in 0..16 px, ascending
        /// and apart. Default <c>[[0, 16]]</c>, the full height.</summary>
        public int[][]? Rails { get; set; }

        /// <summary>Whether a cell joined on two opposite sides and no other drops its post and is one straight bar as wide
        /// as the arms (a wall). Default false.</summary>
        public bool? PlainRuns { get; set; }
    }

    /// <summary>
    /// The <c>"biomeTint"</c> object: a palette selector beside the per-face entries, which sit
    /// under their own <c>faces</c> key so a face name can never collide with the palette key.
    /// </summary>
    public sealed class BiomeTintDefinition
    {
        /// <summary>Which climate palette tints the faces: <c>"grass"</c> (the default) or
        /// <c>"foliage"</c> (leaves, a little darker); see <see cref="BiomeTintPalette"/>.</summary>
        public string? Palette { get; set; }

        /// <summary>
        /// Face name to what that face wears. Keys are the Minecraft face names
        /// <c>north</c>/<c>south</c>/<c>west</c>/<c>east</c>/<c>up</c>/<c>down</c> plus the
        /// shorthands <c>side</c> (the four horizontal faces) and <c>all</c>; a face may be named
        /// only once, shorthands included.
        /// </summary>
        public Dictionary<string, BiomeTintFaceDefinition>? Faces { get; set; }

        /// <summary>The sRGB color, 0..255 per channel, of the faces' <see cref="BiomeTintFaceDefinition.Paints"/>
        /// tiles.</summary>
        public float[]? ItemColor { get; set; }
    }

    /// <summary>
    /// One face of a <see cref="BiomeTintDefinition"/>. Exactly one of <see cref="Tile"/> and
    /// <see cref="Overlay"/> is set; <see cref="Base"/> is only legal with an overlay.
    /// </summary>
    public sealed class BiomeTintFaceDefinition
    {
        /// <summary>A tinted tile drawn <em>instead</em> of the model's face (one quad).</summary>
        public string? Tile { get; set; }

        /// <summary>The untinted tile beneath an overlay, replacing the model's face tile
        /// (grass: dirt). Omitted, the model's own face tile stays underneath.</summary>
        public string? Base { get; set; }

        /// <summary>A tinted cutout tile drawn <em>over</em> the face (two coplanar quads: the
        /// untinted base, then this).</summary>
        public string? Overlay { get; set; }

        /// <summary>Names a tile made of this face in the block's <see cref="BiomeTintDefinition.ItemColor"/>, for its
        /// model to wear on icons, drops and the held block (<see cref="PaintedTiles"/>). Omitted, the model names a
        /// colored texture.</summary>
        public string? Paints { get; set; }
    }

    /// <summary>Voxel light behavior of a block.</summary>
    public sealed class LightDefinition
    {
        /// <summary>Light this block emits, 0-15.</summary>
        public byte? Emission { get; set; }

        /// <summary>Color of the emitted light, sRGB [r, g, b] in 0..255; defaults to the warm
        /// torch color (<see cref="BlockLightPalette.DefaultSrgb"/>). Only legal with emission &gt; 0.</summary>
        public float[]? Color { get; set; }

        /// <summary>Whether the emitted light is natural (a glowing mushroom, a crystal, lava): it does not keep
        /// hostile mobs from spawning, the way man-made light (a torch, a lamp) does. Default false; only legal
        /// with emission &gt; 0.</summary>
        public bool? Natural { get; set; }

        /// <summary>Whether voxel light travels through it; defaults to "not a full cube".</summary>
        public bool? Passes { get; set; }
    }

    /// <summary>Tree-wood tuning (<c>tree_wood</c> renderer only): how hardness scales with
    /// thickness and what each thickness band drops.</summary>
    public sealed class WoodDefinition
    {
        /// <summary>
        /// <c>tree_wood</c> only: the share of <c>hardness</c> the thinnest (1 px) wood keeps,
        /// 0..1, rising linearly to the full hardness at a full cube. Default 0.25.
        /// </summary>
        public float? TipHardness { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the highest thickness code (0..15) at which the block ignores
        /// <c>requiresTool</c> and <c>tools</c> and can be mined with any item or a bare hand (a
        /// baby tree, a thin branch). Omitted means every thickness keeps the tool gate.
        /// </summary>
        public int? HandMaxThickness { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the loot table each thickness band rolls, ascending by
        /// <see cref="LootBandDefinition.MinThickness"/> and starting at 0. Omitted means the
        /// block always drops itself.
        /// </summary>
        public LootBandDefinition[]? Loot { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the loot table a girth shell of a wide trunk rolls in place of its thickness band, so a
        /// trunk several blocks wide need not yield a log per cell. Omitted means a shell rolls its band like any cell.
        /// </summary>
        public string? ShellLoot { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the stump block (one with <c>stump: true</c>) a natural trunk of this wood leaves
        /// at its root when it is cut above the root. Omitted means this wood leaves no stump (a cactus).
        /// </summary>
        public string? Stump { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the loot table a log of this wood splits into when an axe splits it on a stump (see
        /// <c>Simulation/Stumps</c>). Omitted means the wood cannot be split.
        /// </summary>
        public string? Split { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: axe blows splitting a log of this wood takes; omitted means
        /// <c>StumpConfig.DefaultSplitHits</c>.
        /// </summary>
        public int? SplitHits { get; set; }

        /// <summary>
        /// <c>tree_wood</c> only: the tap holes a mature trunk of this wood shows, which a sap extractor drains (the
        /// rubber tree's latex). Omitted means the wood is never tapped.
        /// </summary>
        public TapHoleDefinition? TapHole { get; set; }
    }

    /// <summary>The <c>wood.tapHole</c> object (<see cref="Blocks.TapHoleProfile"/>).</summary>
    public sealed class TapHoleDefinition
    {
        /// <summary>The atlas tile of the tapped bark: the side tile with the cut in its middle.</summary>
        public string? Tile { get; set; }

        /// <summary>The thinnest trunk cell that may carry a hole, a thickness code 0..14.</summary>
        public int? MinThickness { get; set; }

        /// <summary>The share of the thick enough trunk cells carrying a hole, 0..1.</summary>
        public float? Chance { get; set; }

        /// <summary>Milliliters a full hole holds, 1..10000.</summary>
        public int? CapacityMl { get; set; }

        /// <summary>World seconds an emptied hole takes to fill again, above 0.</summary>
        public float? RefillSeconds { get; set; }

        /// <summary>The cold molten material the hole gives (<c>latex</c>).</summary>
        public string? Liquid { get; set; }
    }

    /// <summary>One thickness band of a <c>tree_wood</c> block's loot.</summary>
    public sealed class LootBandDefinition
    {
        /// <summary>Lowest thickness code (0..15) this band covers.</summary>
        public int? MinThickness { get; set; }

        /// <summary><c>"self"</c> (drop the block), <c>"none"</c> or a loot table name.</summary>
        public string? Loot { get; set; }
    }

    /// <summary>Per-fluid simulation tuning, mirroring how water and lava differ.</summary>
    public sealed class FlowDefinition
    {
        /// <summary>Ticks between this fluid's updates; 2 means half water speed. Default 1.</summary>
        public int? TickDivisor { get; set; }

        /// <summary>Sideways spread in blocks before the skirt dries up, 1..7. Default 7.</summary>
        public int? Range { get; set; }

        /// <summary>Whether two adjacent sources birth a new source. Default true.</summary>
        public bool? Infinite { get; set; }

        /// <summary>Block this fluid becomes on touching <see cref="HardensTouching"/>,
        /// e.g. lava's <c>"cobblestone"</c>. Omitted: never hardens.</summary>
        public string? HardensTo { get; set; }

        /// <summary>Fluid whose contact hardens this one, e.g. lava's <c>"block/water"</c>.</summary>
        public string? HardensTouching { get; set; }

        /// <summary>How fast a body wades and swims through this fluid, 0..1 of its speed in water (lava's 0.3, oil's
        /// thick 0.45). Default 1.</summary>
        public float? SwimSpeed { get; set; }

        /// <summary>Whether this fluid is water to everything that asks: it puts fires out, cools a hot body, holds fish,
        /// feeds a boiler or a water wheel's supply, splashes and ripples like water. Default: true for a fluid that
        /// emits no light (lava never wets); oil sets false.</summary>
        public bool? Wets { get; set; }

        /// <summary>Whether the fluid stays exactly as it was laid: the simulation never spreads, drains or hardens it, and
        /// no bucket or pipe takes it. Its cells' states only shape its surface (a falling one is a fall). Default
        /// false.</summary>
        public bool? Still { get; set; }

        /// <summary>Whether a falling cell of this still fluid holds in its level bits how far the fall has frayed into
        /// spray there, 0 whole to 7 the last of it, which is drawn as white water with ever more holes. Needs
        /// <see cref="Still"/>, since a fluid that flows owns its levels. Default false.</summary>
        public bool? Frays { get; set; }

        /// <summary>Whether a petrified item lying in the fluid turns back into what it was
        /// (<see cref="ItemDefinition.Petrified"/>). Default false.</summary>
        public bool? Restores { get; set; }

        /// <summary>The fog an eye under this fluid sees, sRGB [r, g, b] in 0..255, for a fluid nothing shows through
        /// (lava, oil): it closes in to a few blocks and takes none of water's underwater look (no rays, no open water,
        /// no bubbles, no droplets); a glowing fluid's stays bright at night. Omitted: water's own fog.</summary>
        public float[]? EyeFog { get; set; }

        /// <summary>The waves that run up the shores of a larger still body of this fluid
        /// (<see cref="Effects.Water.Shores.ShoreProfile"/>). Omitted: none.</summary>
        public WavesDefinition? Waves { get; set; }

        /// <summary>The sounds of a fluid that does not wet, whose surface has no splash of water
        /// (<see cref="Blocks.FluidSounds"/>). Omitted: silent, and a bucket's own scoop.</summary>
        public FluidSoundsDefinition? Sounds { get; set; }
    }

    /// <summary>The <c>flow.sounds</c> object: sound groups, each optional; an unknown one warns and is silent.</summary>
    public sealed class FluidSoundsDefinition
    {
        /// <summary>A bucket scooping the fluid up.</summary>
        public string? Scoop { get; set; }

        /// <summary>A body falling in.</summary>
        public string? Enter { get; set; }

        /// <summary>A body coming out.</summary>
        public string? Exit { get; set; }
    }

    /// <summary>The <c>flow.waves</c> object; every field but the last three is required.</summary>
    public sealed class WavesDefinition
    {
        /// <summary>Seconds from one wave to the next.</summary>
        public float? Every { get; set; }

        /// <summary>How far out a wave rises, 1..6 blocks, and its seconds from there to the edge.</summary>
        public float? From { get; set; }
        public float? Approach { get; set; }

        /// <summary>How far onto level land the strongest spills, 0..2 blocks, and its seconds up and back.</summary>
        public float? Reach { get; set; }
        public float? Wash { get; set; }

        /// <summary>How high its crest stands, 0..0.25 blocks.</summary>
        public float? Height { get; set; }

        /// <summary>How much of it breaks into foam, 0..1.</summary>
        public float? Foam { get; set; }

        /// <summary>How far up a wall the strongest washes, 0..2 blocks.</summary>
        public float? Climb { get; set; }

        /// <summary>[none, whole]: how roomy a body has to be for any waves and for whole ones, about half its width, for a fluid
        /// whose bodies are smaller than water's. Omitted: <see cref="Config.ShoreConfig.RoomNone"/> and
        /// <see cref="Config.ShoreConfig.RoomFull"/>.</summary>
        public float[]? Room { get; set; }

        /// <summary>How thick what it spills lies on the land, 0..0.25 blocks. Omitted: 0, a film.</summary>
        public float? Thickness { get; set; }

        /// <summary>What it leaves on the ground. Omitted: damp ground, as water does.</summary>
        public WaveMarkDefinition? Mark { get; set; }
    }

    /// <summary>The <c>flow.waves.mark</c> object (<see cref="Effects.Water.Shores.ShoreMark"/>); a field left out is as for
    /// water.</summary>
    public sealed class WaveMarkDefinition
    {
        /// <summary>[fastest, slowest]: the shares of the time from wave to wave it takes to fade, up to 3.</summary>
        public float[]? Dry { get; set; }

        /// <summary>[strength 0..1, blocks 0..2]: how strong it stays between the waves close to the edge, and how far in.</summary>
        public float[]? Edge { get; set; }

        /// <summary>What the ground's color is multiplied by, 0..1, and how much richer it gets; under 0 it grays,
        /// down to -1.</summary>
        public float? Darken { get; set; }
        public float? Richness { get; set; }

        /// <summary>How much of the sky it mirrors, 0..1, and how much of a thin film's colors it shows.</summary>
        public float? Sheen { get; set; }
        public float? Film { get; set; }

        /// <summary>The color it glows in while fresh, sRGB [r, g, b] in 0..255, and the share of its fading it glows for, 0..1.</summary>
        public float[]? Glow { get; set; }
        public float? GlowShare { get; set; }
    }

    /// <summary>A block's random-tick behavior (<see cref="RandomTick"/>); see <c>RandomTickKind</c> for
    /// what each behavior reads from <see cref="Target"/> and <see cref="Becomes"/>.</summary>
    public sealed class RandomTickDefinition
    {
        /// <summary><c>"grassSpread"</c> | <c>"soak"</c> | <c>"growDown"</c> | <c>"farmland"</c> | <c>"ripen"</c> |
        /// <c>"melt"</c> | <c>"growCrust"</c>.</summary>
        public string? Behavior { get; set; }

        /// <summary>The block the behavior acts on or reacts to: the dirt grass spreads onto, the
        /// fluid that soaks dirt.</summary>
        public string? Target { get; set; }

        /// <summary>The block this cell turns into: covered grass's dirt, soaked dirt's mud; for a salt
        /// flat, the crust that forms over it.</summary>
        public string? Becomes { get; set; }
    }
}
