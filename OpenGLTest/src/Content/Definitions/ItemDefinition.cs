using System.Collections.Generic;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/items/&lt;group&gt;/&lt;name&gt;.json</c>.</summary>
public sealed class ItemDefinition
{
    /// <summary>Display name; defaults to the file name when omitted.</summary>
    public string? Name { get; set; }

    /// <summary>What the item does, shown on its hover tooltip; omitted for an item with nothing to explain (only
    /// items with a use of their own carry one).</summary>
    public string? Description { get; set; }

    /// <summary>A deeper text about the item, which the Codex Arcana shows on its page once the item is studied; omitted
    /// for an item with nothing more to say.</summary>
    public string? Lore { get; set; }

    /// <summary>The age of the item's metal (<c>bronze</c>, <c>steel</c>, <c>magmasteel</c>): a player who makes one has reached it
    /// (<see cref="Items.MaterialAge"/>). Omitted for everything else.</summary>
    public string? Age { get; set; }

    /// <summary>False keeps the item out of the Field Guide's lists and totals (a dungeon puzzle's piece). Default true.</summary>
    public bool? Guide { get; set; }

    /// <summary>Sprite path relative to the working directory, like every other asset.</summary>
    public string? Texture { get; set; }

    /// <summary>What right-clicking with the item does; omitted for a plain pickup.</summary>
    public UseDefinition? Use { get; set; }

    /// <summary>
    /// Damage one left-click hit removes from a block's hardness; omitted for the bare-hand
    /// baseline (0.5). Independent of <see cref="Tool"/>, which is what gates whether the block
    /// may be mined at all.
    /// </summary>
    public float? BlockDamage { get; set; }

    /// <summary>
    /// Damage one punch deals to an enemy; omitted for the bare-hand baseline (1). A weapon like
    /// the obsidian dagger raises this without needing a <see cref="Tool"/> block.
    /// </summary>
    public float? EntityDamage { get; set; }

    /// <summary>
    /// Damage a charged throw deals to an enemy at full charge; half that at minimal charge.
    /// Omitted for a non-throwable item, 0 for a harmless one (snowball, mudball). Punch
    /// damage (<see cref="EntityDamage"/>) stays independent, so a throwable can still punch
    /// at the baseline while its throw hits softer or harder.
    /// </summary>
    public float? ThrowDamage { get; set; }

    /// <summary>
    /// A throwable that flies point first along its velocity (a javelin) instead of tumbling about the
    /// vertical like a thrown stone, and that is held tip first along the view while the throw is wound up.
    /// Needs <see cref="ThrowDamage"/>; the sprite's tip is on its (1, 1) diagonal, as a held blade's is.
    /// </summary>
    public bool ThrowAligned { get; set; }

    /// <summary>
    /// The share of the throw charge (0..1) a release needs before the item leaves the hand; letting go
    /// earlier cancels the throw and spends nothing (a javelin wants its wind-up). Omitted for 0: any
    /// release throws. Needs <see cref="ThrowDamage"/>.
    /// </summary>
    public float? ThrowChargeNeeded { get; set; }

    /// <summary>Multiplier on the launch speed of a thrown copy (omitted: 1, the shared throw speed). Needs <see cref="ThrowDamage"/>.</summary>
    public float? ThrowSpeedScale { get; set; }

    /// <summary>The <c>throwBolt</c> object: the item is thrown straight away on a right-click, with no wind-up, and flies
    /// as a bolt that is spent where it ends (a drift seed). See <see cref="Items.ThrowBolt"/>. Needs
    /// <see cref="ThrowDamage"/>.</summary>
    public ThrowBoltDefinition? ThrowBolt { get; set; }

    /// <summary>The <c>throwBolt</c> object's fields: <c>speed</c> in blocks per second, <c>gravity</c> (the share of the
    /// usual pull, default 1), <c>seconds</c> it flies at most and <c>cooldown</c>, the seconds between two throws. All but
    /// the gravity required.</summary>
    public sealed class ThrowBoltDefinition
    {
        public float? Speed { get; set; }
        public float? Gravity { get; set; }
        public float? Seconds { get; set; }
        public float? Cooldown { get; set; }
    }

    /// <summary>The particles a flying copy of this item sheds along its path and bursts into where it ends (a fire wisp's
    /// firebolt): fire particle kinds or sprite particles of <c>data/particles</c>, each once. Omitted for none.</summary>
    public string[]? FlightTrail { get; set; }

    /// <summary>The status effect a mob's missile of this item is made of (<c>burning</c>: a magma bolt, a firebolt). Sent
    /// back at a mob that shrugs the effect off, it does no damage. Omitted for a plain missile.</summary>
    public string? MissileEffect { get; set; }

    /// <summary>How many hands holding the item takes: 1 (omitted) or 2. A two-handed item in the selected slot
    /// leaves the offhand disabled: its item is neither used, thrown nor lit while the two-handed one is held.</summary>
    public int? Hands { get; set; }

    /// <summary>How the item guards when its holder raises it with a held right-click (a shield, a sword), or null for
    /// an item that does not guard. See <see cref="Items.GuardProfile"/>.</summary>
    public GuardDefinition? Guard { get; set; }

    /// <summary>A sword's charged heavy attack (see <see cref="Items.HeavyProfile"/>), or null for none. Only legal on a
    /// <c>sword</c> item.</summary>
    public HeavyDefinition? Heavy { get; set; }

    /// <summary>The <c>heavy</c> object: <c>chargeSeconds</c> (0.1..3), <c>damageFactor</c> (1..10) and
    /// <c>staminaCost</c> (0..the stamina pool), all required.</summary>
    public sealed class HeavyDefinition
    {
        public float? ChargeSeconds { get; set; }
        public float? DamageFactor { get; set; }
        public float? StaminaCost { get; set; }
    }

    /// <summary>What makes the item a whip (see <see cref="VoxelEngine.Whips.WhipProfile"/> and <see cref="WhipParser"/>), or null.
    /// Required by, and only legal on, a <c>whip</c> attack, whose damage it gives in place of <c>entityDamage</c>.</summary>
    public WhipDefinition? Whip { get; set; }

    /// <summary>The <c>whip</c> object: <c>range</c> (blocks) and <c>damage</c> (of a lash held to the full), both required;
    /// <c>windupSeconds</c> and <c>fullSeconds</c> (default <see cref="WhipConfig"/>'s); <c>segments</c>, <c>thickness</c> at the
    /// handle and <c>tipThickness</c> (blocks); <c>segmentModel</c>, the Blockbench project of one piece of the lash (required);
    /// <c>knotModel</c> on every <c>knotEvery</c>th piece and <c>tipModel</c> at the end, or null for neither; and
    /// <c>soundPitch</c> (default 1).</summary>
    public sealed class WhipDefinition
    {
        public float? Range { get; set; }
        public float? Damage { get; set; }
        public float? WindupSeconds { get; set; }
        public float? FullSeconds { get; set; }
        public int? Segments { get; set; }
        public float? Thickness { get; set; }
        public float? TipThickness { get; set; }
        public string? SegmentModel { get; set; }
        public string? KnotModel { get; set; }
        public int? KnotEvery { get; set; }
        public string? TipModel { get; set; }
        public float? SoundPitch { get; set; }
    }

    /// <summary>Seconds one swing of this blade lasts (0.2..2), or null for the shared length: a slice's
    /// (<see cref="Player.PlayerModel.SliceDuration"/>; a dagger swings quicker), or the first cut of a sword's chain, whose
    /// other swings stretch with it (a heavy two-handed blade swings slower). Only legal on a <c>slice</c> or <c>sword</c>
    /// item.</summary>
    public float? SwingSeconds { get; set; }

    /// <summary>How far this blade's swing reaches, in blocks (1 up to <see cref="Interaction.Combat.PunchReach"/>), or null
    /// for the full <see cref="Interaction.Combat.PunchReach"/>: a dagger reaches a block short. Not legal on a punch item.</summary>
    public float? Reach { get; set; }

    /// <summary>The <c>sweep</c> object (a scythe): breaking a block of its <c>tag</c> also breaks every block of that tag
    /// within <c>radius</c> columns (1..<see cref="Interaction.ScytheSweep.MaxRadius"/>) and one cell up or down. Only legal on
    /// a <c>scythe</c> item; a scythe without one cuts nothing.</summary>
    public SweepDefinition? Sweep { get; set; }

    /// <summary>The <c>blade</c> object (a sword, dagger or knife): how it sits in the fist and which side is sharp. See
    /// <see cref="Items.BladeHold"/> and <see cref="Content.BladeParser"/>.</summary>
    public BladeDefinition? Blade { get; set; }

    /// <summary>The <c>blade</c> object's fields: <c>grip</c> (the <c>[x, y]</c> texel at the middle of the handle,
    /// counted from the sprite's top left, required), <c>edge</c> (<c>left</c>, <c>right</c> or <c>both</c>, the sharp
    /// side looking from the grip toward the tip in the image, default <c>both</c>) and <c>flipped</c> (the blade held
    /// turned half round about its length, default false).</summary>
    public sealed class BladeDefinition
    {
        public float[]? Grip { get; set; }
        public string? Edge { get; set; }
        public bool? Flipped { get; set; }
    }

    /// <summary>The <c>bow</c> object (a bow, which needs <c>use.pose</c> <c>bow</c>): the drawn shot and the string. See
    /// <see cref="Items.BowProfile"/> and <see cref="Content.BowParser"/>.</summary>
    public BowDefinition? Bow { get; set; }

    /// <summary>The <c>bow</c> object's fields: <c>ammo</c> (the item shot and spent, required), <c>speed</c> (blocks per
    /// second at a full draw, required), <c>damage</c> (at a full draw, required), <c>gravity</c> (the share of the usual
    /// pull on the arrow, default 1), <c>alsoShoots</c> (more items it shoots and spends when it has no <c>ammo</c>,
    /// in order of preference), <c>fork</c> (a slingshot: held upright with its fork facing the shooter, its band
    /// stretching instead of its frame bending), <c>arrows</c> (how many one draw shoots side by side for one ammo, 1..5,
    /// default 1), <c>spread</c> (blocks between two of them, above 0 up to 1, required with more than one),
    /// <c>pin</c> and <c>string</c>.</summary>
    public sealed class BowDefinition
    {
        public string? Ammo { get; set; }
        public string[]? AlsoShoots { get; set; }
        public bool? Fork { get; set; }
        public float? Speed { get; set; }
        public float? Damage { get; set; }
        public float? Gravity { get; set; }
        public int? Arrows { get; set; }
        public float? Spread { get; set; }
        public BowPinDefinition? Pin { get; set; }
        public BowStringDefinition? String { get; set; }
        public BowWebsDefinition? Webs { get; set; }
        public SwarmDefinition? Swarm { get; set; }
        public BowFullDrawDefinition? FullDraw { get; set; }
    }

    /// <summary>A bow's <c>fullDraw</c>: the sprite particles (<c>data/particles</c>) its full-draw shot leaves, each the
    /// parted air's when absent and nothing when <c>none</c>, and whether <c>burst</c> and <c>chips</c> are <c>tinted</c> by what was shot
    /// (<see cref="VoxelEngine.Items.ShotLook"/>).</summary>
    public sealed class BowFullDrawDefinition
    {
        public string? Streak { get; set; }
        public string? Curl { get; set; }
        public string? Flash { get; set; }
        public string? Burst { get; set; }
        public string? Chips { get; set; }
        public bool? Tinted { get; set; }
    }

    /// <summary>A volley bow's <c>pin</c>: the status <c>effect</c> two arrows of one full draw put on the mob they both
    /// strike, for <c>seconds</c> (0.1..5). Both required, and only legal with more than one of <c>arrows</c>.</summary>
    public sealed class BowPinDefinition
    {
        public string? Effect { get; set; }
        public float? Seconds { get; set; }
    }

    /// <summary>A webshot bow's <c>webs</c>: <c>min</c>..<c>max</c> temporary webs (1..8) within <c>radius</c> blocks
    /// (0.5..4) of where its arrow strikes, each lasting <c>seconds</c> (0.5..30).</summary>
    public sealed class BowWebsDefinition
    {
        public int? Min { get; set; }
        public int? Max { get; set; }
        public float? Seconds { get; set; }
        public float? Radius { get; set; }
    }

    /// <summary>A bow's string: <c>top</c> and <c>bottom</c>, the limb tips it runs between as <c>[x, y]</c> texels of the
    /// sprite from its top-left (required), <c>grip</c>, the texel the bow hand holds (default a third of the chord off
    /// the middle of the string), <c>thickness</c> in texels (default 1) and <c>color</c>, three integers in 0..255
    /// (default a pale cord).</summary>
    public sealed class BowStringDefinition
    {
        public float[]? Top { get; set; }
        public float[]? Bottom { get; set; }
        public float[]? Grip { get; set; }
        public float? Thickness { get; set; }
        public int[]? Color { get; set; }
    }

    /// <summary>The <c>rod</c> object (a fishing rod, which needs a <c>heldModel</c>: its line leaves the model's tip). See
    /// <see cref="Items.RodProfile"/> and <see cref="Content.RodParser"/>.</summary>
    public RodDefinition? Rod { get; set; }

    /// <summary>The <c>rod</c> object's fields: <c>castSpeed</c> (blocks per second the lure leaves at on a full wind-up,
    /// required) and <c>line</c>, the drawn line's <c>thickness</c> in model pixels (16 to the block, default 0.4) and
    /// <c>color</c>, three integers in 0..255 (default a pale cord).</summary>
    public sealed class RodDefinition
    {
        public float? CastSpeed { get; set; }
        public BowStringDefinition? Line { get; set; }
    }

    /// <summary>The <c>bait</c> object: an item that can be put on a fishing rod's hook. <c>range</c> multiplies how far a
    /// cast lure draws fish from and <c>bite</c> how readily a fish at the lure bites (both default 1, 0.5..4). See
    /// <see cref="Items.BaitProfile"/>.</summary>
    public BaitDefinition? Bait { get; set; }

    /// <summary>The <c>bait</c> object's fields.</summary>
    public sealed class BaitDefinition
    {
        public float? Range { get; set; }
        public float? Bite { get; set; }
    }

    /// <summary>The <c>sweep</c> object's fields.</summary>
    public sealed class SweepDefinition
    {
        public int? Radius { get; set; }
        public string? Tag { get; set; }
    }

    /// <summary>The <c>guard</c> object: <c>staminaPerBlock</c> (required, above 0, at most the stamina pool),
    /// <c>raiseSeconds</c> (0.01..1, default <see cref="CombatConfig.DefaultGuardRaiseSeconds"/>) and
    /// <c>blocksHeavy</c> (default false; a shield turns heavy blows too), <c>blocksProjectiles</c> (default false; a
    /// shield stops thrown and shot things too) and <c>sound</c> (the sound group a block
    /// plays, default <see cref="CombatConfig.DefaultGuardSound"/>) and <c>raisedRotation</c> (<c>[pitch, yaw, roll]</c>
    /// degrees the raised guard adds to <c>display.rotation</c>, default none).</summary>
    public sealed class GuardDefinition
    {
        public float? StaminaPerBlock { get; set; }
        public float? RaiseSeconds { get; set; }
        public bool BlocksHeavy { get; set; }
        public bool BlocksProjectiles { get; set; }
        public string? Sound { get; set; }
        public float[]? RaisedRotation { get; set; }
    }

    /// <summary>How strongly the sprite glows on its own wherever the item is drawn in the world (held, dropped,
    /// thrown, on a station): a strength above 0, at most <c>BlockEmissive.MaxStrength</c>. The mask is
    /// <c>assets/textures/items_emissive/&lt;sprite file&gt;</c> (red channel); without one the whole sprite glows.</summary>
    public float? Emissive { get; set; }

    /// <summary>
    /// A throw of this item stays where it lands instead of turning into a spinning drop: stuck in the
    /// terrain it hit, tip first, until someone walks up and takes it back, or stuck in the mob it hit,
    /// riding along until that mob dies and drops it. Needs <see cref="ThrowDamage"/>.
    /// </summary>
    public bool ThrowSticks { get; set; }

    /// <summary>
    /// The item only ever flies off a bow (it is some bow's <c>ammo</c>): it cannot be wound up and thrown by hand,
    /// and takes no <see cref="ThrowDamage"/> (the bow sets the shot's damage). It may still set
    /// <see cref="ThrowAligned"/> and <see cref="ThrowSticks"/>, which describe how the shot copy flies and lands.
    /// </summary>
    public bool ShotOnly { get; set; }

    /// <summary>What this ammo adds to the full-draw damage of the bow that shoots it (omitted: 0). Needs
    /// <see cref="ShotOnly"/>.</summary>
    public float? ShotDamage { get; set; }

    /// <summary>
    /// A block whose small cube a throw of this item draws in place of the item's sprite (a flint or obsidian shard
    /// flies as the same stone cube it rests as on the ground), named like <c>use.block</c>, e.g. <c>block/pebble</c>.
    /// Needs <see cref="ThrowDamage"/>.
    /// </summary>
    public string? ThrowBlock { get; set; }

    /// <summary>
    /// The edge, in blocks (0.1..4), a thrown copy's <see cref="ThrowBlock"/> cube is drawn at (a falling boulder flies
    /// as a big block, not a pebble). Omitted for a drop's size. Needs <see cref="ThrowBlock"/>.
    /// </summary>
    public float? ThrowSize { get; set; }

    /// <summary>Makes the item an explosive that a throw lights (<see cref="Content.ExplosiveProfile"/>,
    /// <see cref="Content.ExplosiveParser"/>): it bounces to rest and goes off when its fuse has burnt down. Needs
    /// <see cref="ThrowDamage"/>.</summary>
    public ExplosiveDefinition? Explosive { get; set; }

    /// <summary>The <c>throwModel</c> object: the 3D shape a flying copy is drawn as, and only a flying one (the icon,
    /// the drop and the copy in a hand stay the sprite). Not with <see cref="HeldModel"/>, <see cref="ThrowBlock"/> or
    /// <see cref="ThrowSticks"/>. See <see cref="VoxelEngine.Content.Models.ThrowModel"/> and
    /// <see cref="Content.ThrowModelParser"/>.</summary>
    public ThrowModelDefinition? ThrowModel { get; set; }

    /// <summary>The <c>throwModel</c> object's fields: <c>model</c>, a Blockbench project authored like a
    /// <see cref="HeldModel"/> (required), and <c>flight</c>, how it turns in the air: <c>spin</c> (the default, about
    /// the vertical), <c>point</c> (point first) or <c>tumble</c> (end over end).</summary>
    public sealed class ThrowModelDefinition
    {
        public string? Model { get; set; }
        public string? Flight { get; set; }
    }

    /// <summary>
    /// Attack behavior the left-click drives: <c>punch</c> (default), <c>slice</c> or <c>sword</c>. See
    /// <see cref="AttackPattern"/>.
    /// </summary>
    public string? Attack { get; set; }

    /// <summary>
    /// Optional slice trail look: the glowing arc a swing of this blade leaves behind. Only legal
    /// on a <c>slice</c> or <c>sword</c> item; a blade without it uses the default trail color.
    /// </summary>
    public TrailDefinition? Trail { get; set; }

    /// <summary>The <c>trail</c> object: the color of the arc a blade swing leaves.</summary>
    public sealed class TrailDefinition
    {
        /// <summary>sRGB <c>[r, g, b]</c>, 0..255 each.</summary>
        public int[]? Color { get; set; }
    }

    /// <summary>
    /// Optional bone shrapnel: a landed hit with this blade sprays <c>count</c> fragments that each deal
    /// <c>damage</c> to any other enemy they touch. Only legal on a <c>slice</c> or <c>sword</c> item.
    /// </summary>
    public ShrapnelDefinition? Shrapnel { get; set; }

    /// <summary>Optional swarm: a landed hit with this blade calls <c>min</c> to <c>max</c> insects onto the enemy it hit
    /// (<see cref="Simulation.Swarms.SwarmManager"/>). Only legal on a <c>slice</c> or <c>sword</c> item.</summary>
    public SwarmDefinition? HitSwarm { get; set; }

    /// <summary>A called swarm (a blade's <c>hitSwarm</c>, a bow's <c>bow.swarm</c>, which follows its arrow and grows with
    /// the draw): its <c>kind</c> (<c>locust</c> or <c>scarab</c>) and <c>min</c>..<c>max</c> of them, all
    /// required.</summary>
    public sealed class SwarmDefinition
    {
        public string? Kind { get; set; }
        public int? Min { get; set; }
        public int? Max { get; set; }
    }

    /// <summary>Optional status effects a landed hit with this blade or tool puts on the enemy: one object or an array of them,
    /// each the same shape as a gear passive (<c>trigger</c> <c>on_hit</c>, <c>effect</c>, <c>chance</c>, <c>scale</c>), each
    /// rolled on its own. Only legal on a <c>slice</c>, <c>sword</c> or <c>scythe</c> item or one with a <c>tool</c>.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(OneOrManyConverter<PassiveDefinition>))]
    public PassiveDefinition[]? OnHit { get; set; }

    /// <summary>A landed hit with this blade kills whatever it lands on, past any health, guard, ward or boss phase
    /// (<see cref="Interaction.MobStrikes.StrikeMob"/>). Not legal on a punch item.</summary>
    public bool Slays { get; set; }

    /// <summary>The <c>shrapnel</c> object: how many bone fragments a hit sprays and how hard each hits.</summary>
    public sealed class ShrapnelDefinition
    {
        /// <summary>Fragments per landed hit, 1..32.</summary>
        public int? Count { get; set; }

        /// <summary>Damage each fragment deals, 1..100.</summary>
        public int? Damage { get; set; }
    }

    /// <summary>
    /// Optional tool block: writing it marks the item as a mining tool and carries the numbers
    /// the mining gate reads. <c>power</c> is the item's <em>tier</em> — the number a block's
    /// <c>tools</c> requirement compares against — not its damage, which is
    /// <see cref="BlockDamage"/>. Which <c>tools</c> tags a block accepts are satisfied by
    /// membership in <c>assets/data/tags/&lt;tag&gt;.json</c> (an item listed in
    /// <c>pickaxe.json</c> is a pickaxe), not by this object.
    /// </summary>
    public ToolDefinition? Tool { get; set; }

    /// <summary>Uses before a durability item breaks; omitted (0) for endless items.</summary>
    public int? Durability { get; set; }

    /// <summary>
    /// Marks the item as a fuel a kiln burns. Omitted for everything that is not fuel.
    /// </summary>
    public FuelDefinition? Fuel { get; set; }

    /// <summary>
    /// Sound group played at a station the item is put into (a hearth, a quern, an anvil, a barrel). Omitted:
    /// <c>insert_wood</c> for a fuel, <c>insert_stone</c> for anything else (ore, metal); a soft item (a hide, clay,
    /// meat) names <c>insert_soft</c>, and salt its own scatter. An unknown group warns and uses the default.
    /// </summary>
    public string? InsertSfx { get; set; }

    /// <summary>How long one unit of this fuel burns.</summary>
    public sealed class FuelDefinition
    {
        /// <summary>Seconds one unit keeps a kiln lit (coal 60); 1..3600.</summary>
        public float? BurnSeconds { get; set; }
    }

    /// <summary>
    /// Marks the item as a crucible: a vessel whose molten contents ride on its own
    /// <see cref="ItemStack"/> (a <c>CrucibleComponent</c>), which is why a crucible stores into
    /// the Tools pool one instance at a time. Omitted for everything that is not one.
    /// </summary>
    public CrucibleDefinition? Crucible { get; set; }

    /// <summary>The <c>crucible</c> object: how much molten metal one vessel holds.</summary>
    public sealed class CrucibleDefinition
    {
        /// <summary>Milliliters the vessel holds, melted and pending together; 100..10000.</summary>
        public int? CapacityMl { get; set; }

        /// <summary>Whether it takes hot material (molten metal) and stands in a kiln or on the ground as a crucible;
        /// true by default. A vessel that is not (a bucket holding latex) carries only cold liquids.</summary>
        public bool? Heatproof { get; set; }

        /// <summary>Whether it hangs from a handle (a bucket): hot metal in it never burns its carrier, and it never stands
        /// in a fire, whatever it holds.</summary>
        public bool Handle { get; set; }

        /// <summary>The item this vessel turns back into once it is emptied (a latex bucket's iron bucket); omitted
        /// means it stays itself, empty (a crucible).</summary>
        public string? EmptyForm { get; set; }
    }

    /// <summary>
    /// An empty container that is no vessel itself takes a liquid by turning into the vessel named here per liquid
    /// (<c>{ "latex": "item/latex_bucket", "hot": "item/molten_bucket" }</c> on the iron bucket; <c>hot</c> stands for every
    /// hot material not named itself), which must be a crucible with a <c>handle</c> whose <c>emptyForm</c> is this item.
    /// </summary>
    public Dictionary<string, string>? LiquidForms { get; set; }

    /// <summary>A whole container of a cold liquid (a creosote bucket): it has no levels, so whatever takes the liquid takes
    /// all of it and hands the empty container back. It burns as long as its liquid does.</summary>
    public HoldsDefinition? Holds { get; set; }

    /// <summary>The <c>holds</c> object; every field is required.</summary>
    public sealed class HoldsDefinition
    {
        /// <summary>The cold molten material, by file name.</summary>
        public string? Liquid { get; set; }

        /// <summary>Milliliters of it, 1..10000.</summary>
        public int Ml { get; set; }

        /// <summary>The empty container, e.g. <c>item/iron_bucket</c>.</summary>
        public string? Emptied { get; set; }
    }

    /// <summary>What a filled bucket shows over its sprite (<see cref="Items.FluidLayer"/>); omitted for everything else.</summary>
    public FluidLayerDefinition? FluidLayer { get; set; }

    /// <summary>The <c>fluidLayer</c> object: the colors of the liquid. Empty keeps those the layer is drawn in (water).</summary>
    public sealed class FluidLayerDefinition
    {
        /// <summary>Its colors, darkest first (<c>FluidLayer.Shades</c> of them, each three components in 0..255).</summary>
        public float[][]? Ramp { get; set; }

        /// <summary>For a vessel by the ml, the molten material its icon shows where no contents are known.</summary>
        public string? Liquid { get; set; }
    }

    /// <summary>The block this item stands as when it is set down on the ground (<c>block/bucket_stand</c>), one with
    /// <c>crucibleStand</c> that no other item stands as; omitted means it never leaves the hand that way.</summary>
    public string? StandsAs { get; set; }

    /// <summary>
    /// Marks the item as a staff: each of its slots holds one bound spell recipe, which rides on its
    /// own <see cref="ItemStack"/> (a <c>StaffComponent</c>), so a staff stores into the Tools pool one
    /// instance at a time. Omitted for everything that is not one.
    /// </summary>
    public StaffDefinition? Staff { get; set; }

    /// <summary>The <c>staff</c> object: how many spells it holds, its tier and the part tags it allows.</summary>
    public sealed class StaffDefinition
    {
        /// <summary>Spell slots, each holding one bound recipe; 1..<see cref="SpellConfig.StaffMaxSlots"/>.</summary>
        public int? Slots { get; set; }

        /// <summary>The staff's tier, 1 or more; informational, the tags do the gating.</summary>
        public int? Tier { get; set; }

        /// <summary>The spell part tags it allows; a part passes when any of its tags is listed.</summary>
        public string[]? Tags { get; set; }

        /// <summary>The most stages a spell bound to it may hold, 1..<see cref="SpellConfig.MaxStages"/>; default 1 (no payload).</summary>
        public int? Stages { get; set; }

        /// <summary>How many reagents each stage of a spell bound to it may hold, 0..<see cref="SpellConfig.MaxReagentSockets"/>; default 0.</summary>
        public int? Reagents { get; set; }

        /// <summary>What the staff holds of the new magic's spell circles; omitted for a staff that holds none.</summary>
        public StaffArcanaDefinition? Arcana { get; set; }
    }

    /// <summary>The <c>staff.arcana</c> object, compiled by <see cref="VoxelEngine.Content.Arcana.StaffArcanaParser"/>.</summary>
    public sealed class StaffArcanaDefinition
    {
        /// <summary>How many spell circles it holds, one per slot; 1..<see cref="SpellConfig.StaffMaxSlots"/>.</summary>
        public int? Spells { get; set; }

        /// <summary>Ring places a circle on it may fill, 0..4.</summary>
        public int? Ring { get; set; }

        /// <summary>The aspect groups it channels (<c>everyday</c>, <c>force</c>, <c>oddity</c>, <c>worldly</c>).</summary>
        public string[]? Groups { get; set; }

        /// <summary>The highest orb tier it channels: 1 (normal only) or 2 (greater too).</summary>
        public int? Tier { get; set; }

        /// <summary>The base aspect (its id) whose spells it casts cheaper and stronger; omitted for none.</summary>
        public string? Favorite { get; set; }
    }

    /// <summary>Rarity name (<c>common</c> to <c>legendary</c>); omitted means common.</summary>
    public string? Rarity { get; set; }

    /// <summary>
    /// Marks the item as wearable gear: which slot it fits and what it changes. A piece of gear stores in the Gear
    /// pool one instance at a time (its rolled modifiers ride on its stack). Omitted for everything else.
    /// </summary>
    public EquipDefinition? Equip { get; set; }

    /// <summary>The <c>equip</c> object.</summary>
    public sealed class EquipDefinition
    {
        /// <summary>The slot kind: head, chest, legs, feet, gloves, accessory or grapple.</summary>
        public string? Slot { get; set; }

        /// <summary>Armor points, a shorthand for a flat <c>armor</c> modifier; 0 or more.</summary>
        public int? Armor { get; set; }

        /// <summary>Fixed stat changes by stat name (maxHealth, maxMana, manaRegen, moveSpeed, miningSpeed,
        /// attackSpeed, attackDamage, undeadDamage, healthRegen, healing, woundedDamage, armor).</summary>
        public Dictionary<string, float>? Modifiers { get; set; }

        /// <summary>The armor set this piece belongs to (the file name of an <c>assets/data/sets</c> entry).</summary>
        public string? Set { get; set; }

        /// <summary>Whether the piece is drawn on the player's body.</summary>
        public bool? Visible { get; set; }

        /// <summary>Whether a worn head piece wraps the head so far that no hair shows, not even what hangs out below a cap.</summary>
        public bool? HidesHair { get; set; }

        /// <summary>Whether a worn head piece closes over the face, so that no nose and no eyewear shows.</summary>
        public bool? HidesFace { get; set; }

        /// <summary>The eyewear style (<c>assets/data/look/eyewear/</c>) the wearer's character shows in place of its own, for
        /// an accessory worn on the eyes.</summary>
        public string? Eyewear { get; set; }

        /// <summary>Status effect names this piece makes the wearer immune to.</summary>
        public string[]? Immune { get; set; }

        /// <summary>Passive triggers this piece carries.</summary>
        public PassiveDefinition[]? Passives { get; set; }

        /// <summary>Ability names this piece grants its wearer: air_jump, no_fall_damage, extra_air, magnet, bone_shrapnel,
        /// clear_water_sight, wisp_friend, ledge_climb, spring_jump or night_vision.</summary>
        public string[]? Abilities { get; set; }

        /// <summary>The piece's share of warmth against the cold, 0..1 (worn pieces sum; 1 is full protection).</summary>
        public float? Warmth { get; set; }

        /// <summary>The piece's share of cooling against the scorchlands' heat, 0..1 (worn pieces sum).</summary>
        public float? Cooling { get; set; }

        /// <summary>The piece's share of cooling against hell's and the volcano's heat, 0..1; omitted is its
        /// <see cref="Cooling"/>.</summary>
        public float? DeepCooling { get; set; }

        /// <summary>The share of a burn the piece holds off, 0..1: gloves that of hot things in the hotbar
        /// (<see cref="Player.HotCarry"/>), boots that of hot ground (<see cref="Player.HotGround"/>). Only legal in the
        /// <c>gloves</c> and <c>feet</c> slots.</summary>
        public float? Heatproof { get; set; }

        /// <summary>A grappling hook's flight and rope (required in, and only in, the <c>grapple</c> slot). See
        /// <see cref="Items.GrappleProfile"/>.</summary>
        public GrappleDefinition? Grapple { get; set; }

        /// <summary>What gloves add to a bare hand (only legal in the <c>gloves</c> slot). See
        /// <see cref="Items.FistProfile"/>.</summary>
        public FistsDefinition? Fists { get; set; }

        /// <summary>How a glider carries its wearer (required in, and only in, the <c>glider</c> slot). See
        /// <see cref="Items.GlideProfile"/>.</summary>
        public GlideDefinition? Glide { get; set; }
    }

    /// <summary>The <c>equip.glide</c> object's fields, in blocks a second: <c>speed</c> (4..40) and <c>sink</c> (0.5..10) of
    /// the level glide, <c>diveSpeed</c> (up to 60) and <c>diveSink</c> (up to 40) of the steepest dive, neither under its
    /// level one, and <c>model</c>, the Blockbench project held overhead, all required. With <c>mode</c> "parachute"
    /// (default "glide") it falls straight at <c>sink</c>, <c>speed</c> (up to a run) is how fast the movement keys steer
    /// it, and it names no dive.</summary>
    public sealed class GlideDefinition
    {
        public string? Mode { get; set; }
        public float? Speed { get; set; }
        public float? Sink { get; set; }
        public float? DiveSpeed { get; set; }
        public float? DiveSink { get; set; }
        public string? Model { get; set; }
    }

    /// <summary>The <c>equip.fists</c> object's fields: <c>damage</c> and <c>undeadDamage</c>, whole hit points 0..5 a punch
    /// with an empty hand adds (against anything, against the undead), <c>blockDamage</c>, 0..0.25 a hand-like block hit
    /// adds, and <c>onHit</c>, the effects an empty-handed punch puts on the mob (one object or an array, each an
    /// <c>on_hit</c> passive).</summary>
    public sealed class FistsDefinition
    {
        public int? Damage { get; set; }
        public float? BlockDamage { get; set; }
        public int? UndeadDamage { get; set; }

        [System.Text.Json.Serialization.JsonConverter(typeof(OneOrManyConverter<PassiveDefinition>))]
        public PassiveDefinition[]? OnHit { get; set; }
    }

    /// <summary>The <c>equip.grapple</c> object's fields: <c>reach</c>, how far the hook flies and the rope lets out in
    /// blocks (4..64), and <c>reelSpeed</c>, the top speed holding the key reels in at in blocks a second (2..40), both
    /// required; <c>hookModel</c> and <c>ropeModel</c>, the Blockbench projects it is drawn with (default the iron hook on
    /// hemp rope), and <c>strike</c>, what its tip does to a mob it meets (default: it flies past them).</summary>
    public sealed class GrappleDefinition
    {
        public float? Reach { get; set; }
        public float? ReelSpeed { get; set; }
        public string? HookModel { get; set; }
        public string? RopeModel { get; set; }
        public HookStrikeDefinition? Strike { get; set; }
    }

    /// <summary>The <c>equip.grapple.strike</c> object's fields, all required: <c>damage</c> (1..20), and the status
    /// <c>effect</c> the blow leaves for <c>seconds</c> (0.5..20). See <see cref="Items.HookStrike"/>.</summary>
    public sealed class HookStrikeDefinition
    {
        public int? Damage { get; set; }
        public string? Effect { get; set; }
        public float? Seconds { get; set; }
    }

    /// <summary>One passive trigger of a piece of gear: when it fires and what it does.</summary>
    public sealed class PassiveDefinition
    {
        /// <summary>When it fires: <c>on_hit</c>, <c>on_damaged</c> or <c>low_health</c>.</summary>
        public string? Trigger { get; set; }

        /// <summary>The status effect it applies (to the struck mob on a hit, to the wearer otherwise).</summary>
        public string? Effect { get; set; }

        /// <summary>The chance per trigger, 0..1 (default 1).</summary>
        public float? Chance { get; set; }

        /// <summary>The effect duration scale (default 1).</summary>
        public float? Scale { get; set; }

        /// <summary>For <c>low_health</c>: the health share under which it applies (default 0.3).</summary>
        public float? Below { get; set; }
    }

    /// <summary>
    /// The share of the mana pool one use restores, in (0, 1]; required by, and only legal with,
    /// <c>use.action: "restore_mana"</c>.
    /// </summary>
    public float? RestoresMana { get; set; }

    /// <summary>What a drink gives, <c>{"effect": "verdant", "seconds": 30, "returns": "item/tea_cup"}</c>, or on a vessel by
    /// the ml (<c>crucible</c>) what one sip takes and gives, <c>{"liquid": "milk", "ml": 250, "heals": 10}</c>; required by,
    /// and only legal with, <c>use.action: "drink"</c> (<see cref="DrinkParser"/>).</summary>
    public DrinkDefinition? Drink { get; set; }

    /// <summary>The <c>drink</c> object.</summary>
    public sealed class DrinkDefinition
    {
        /// <summary>File name of the status effect it gives.</summary>
        public string? Effect { get; set; }

        /// <summary>Seconds the effect lasts, above 0 and at most four times the effect's own duration.</summary>
        public float? Seconds { get; set; }

        /// <summary>The empty vessel left in the drinker's hands (<c>item/tea_cup</c>); omitted, nothing.</summary>
        public string? Returns { get; set; }

        /// <summary>A vessel's: the liquid drunk out of it, a molten material's file name.</summary>
        public string? Liquid { get; set; }

        /// <summary>A vessel's: the ml one drink takes, at most what the vessel holds.</summary>
        public int? Ml { get; set; }

        /// <summary>A vessel's: the health one drink restores, 0 or more.</summary>
        public int? Heals { get; set; }
    }

    /// <summary>
    /// The health one use restores, 1 or more; only legal with <c>use.action: "heal"</c>, where leaving it
    /// out heals the bandage's amount (<c>PlayerConfig.BandageHealAmount</c>).
    /// </summary>
    public int? Heals { get; set; }

    /// <summary>
    /// Optional <c>block/&lt;name&gt;</c> model under <c>assets/models</c>, baked into
    /// <see cref="Item.BakedModel"/> so the item can be drawn as real 3D geometry while it
    /// sits inside a station (a crucible standing in a kiln's hearth). The sprite stays the
    /// inventory icon; this only adds a mesh.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// With a <see cref="Model"/>: the copy carried in a player's hand is that block model (the crucible held as the
    /// very bowl that stands on the ground), posed by <see cref="Display"/> in the sprite's place. The sprite stays
    /// the icon and the drop. Not with a <see cref="HeldModel"/>, which already is the item's in-world shape.
    /// </summary>
    public bool ModelInHand { get; set; }

    /// <summary>
    /// With a <see cref="StandsAs"/>: the copy carried in a player's hand is the block it stands as, hung upright from
    /// the fist by its bail (every bucket). Not with <see cref="ModelInHand"/> or a <see cref="HeldModel"/>.
    /// </summary>
    public bool HangsInHand { get; set; }

    /// <summary>Carried one to a slot, apart from its kind, instead of stacking (<see cref="Items.Item.Single"/>).</summary>
    public bool Single { get; set; }

    /// <summary>Overrides whether the item is listed in the tools tab and takes its room
    /// (<see cref="Items.Item.TabCategory"/>); omitted, the rule there decides. Never on wearable gear.</summary>
    public bool? ToolsTab { get; set; }

    /// <summary>The waystone scroll the item becomes when it is used on a waystone its holder has discovered, e.g.
    /// <c>item/waystone_scroll</c> (<see cref="Items.Item.BindsToId"/>).</summary>
    public string? BindsTo { get; set; }

    /// <summary>What the item turns back into in restoring water (a fluid with <c>flow.restores</c>), one at a time: see
    /// <see cref="PetrifiedDefinition"/> and <see cref="Items.Item.Petrified"/>.</summary>
    public PetrifiedDefinition? Petrified { get; set; }

    /// <summary>The <c>petrified</c> object's fields, exactly one of them: <c>item</c> (<c>item/x</c> or <c>block/x</c>),
    /// <c>entity</c> (a file name under <c>assets/data/entities/</c>) or <c>key</c> true (a Lost Garden's small key, which only
    /// a waterfall room's water restores).</summary>
    public sealed class PetrifiedDefinition
    {
        public string? Item { get; set; }
        public string? Entity { get; set; }
        public bool Key { get; set; }
    }

    /// <summary>What the item does with the railway: <c>track</c> lays it, <c>cart</c> and <c>chest_cart</c> set a cart
    /// down on it (<see cref="Items.Item.Rail"/>).</summary>
    public string? Rail { get; set; }

    /// <summary>How the item is strung between electric connectors (<see cref="Items.WireProfile"/>); a metal that conducts
    /// poorly has none.</summary>
    public WireDefinition? Wire { get; set; }

    /// <summary>Whether a right-click with the item takes a strung wire down (the wirecutter).</summary>
    public bool CutsWire { get; set; }

    /// <summary>The <c>wire</c> object's fields.</summary>
    public sealed class WireDefinition
    {
        /// <summary>The most power it carries, in kilowatts.</summary>
        public float Flow { get; set; }

        /// <summary>Whether it is covered and never shocks.</summary>
        public bool Insulated { get; set; }

        /// <summary>The strand's texture, a path under the assets folder.</summary>
        public string? Strand { get; set; }
    }

    /// <summary>
    /// Optional Blockbench project (a path like <see cref="Texture"/>, e.g.
    /// <c>assets/models/item/javelin.bbmodel</c>) the item is drawn as in the world: in a hand, thrown and
    /// dropped. The sprite stays the inventory icon, and the model takes the sprite's place in its own
    /// space, so <see cref="Display"/> and <see cref="ThrowAligned"/> pose it the same way (see
    /// <see cref="VoxelEngine.Content.Models.HeldModel"/> for how to author one).
    /// </summary>
    public string? HeldModel { get; set; }

    /// <summary>
    /// With a <see cref="HeldModel"/>: the copy carried in a player's hand stays the flat sprite, and the model is
    /// what the item is everywhere else in the world (nocked on a bow, flying, stuck where it hit, lying as a drop).
    /// An arrow: a sprite in the hand, a 3D arrow once it is on the string.
    /// </summary>
    public bool SpriteInHand { get; set; }

    /// <summary>
    /// With a <see cref="HeldModel"/>, the reverse of <see cref="SpriteInHand"/>: the model is only what a player's hand
    /// carries, and the item is its flat sprite everywhere else in the world (lying as a drop). For a model built far
    /// larger than a sprite because its pose sizes it: the open Codex Arcana.
    /// </summary>
    public bool ModelOnlyInHand { get; set; }

    /// <summary>Seconds between uses of this item; omitted for the global click rate.</summary>
    public float? UseDelay { get; set; }

    /// <summary>
    /// How the item sits in the hand when held, Minecraft-style: rotation as
    /// [pitch, yaw, roll] degrees composed yaw, then pitch, then roll; translation in
    /// blocks of hand space applied after rotation and never scaled; scale multiplies the
    /// whole sprite. Omitted for the tool default: upright, sideways like a pickaxe and
    /// canted toward the viewer so it never goes edge-on.
    /// </summary>
    public DisplayDefinition? Display { get; set; }

    /// <summary>The <c>display</c> object: held-item rotation, translation and scale.</summary>
    public sealed class DisplayDefinition
    {
        /// <summary>[pitch, yaw, roll] degrees; default [-30, 10, 0].</summary>
        public float[]? Rotation { get; set; }

        /// <summary>Blocks in hand space; default [0, 0, 0].</summary>
        public float[]? Translation { get; set; }

        /// <summary>Uniform multiplier; default 1.</summary>
        public float? Scale { get; set; }
    }

    /// <summary>
    /// The <c>tool</c> object: an item's mining numbers. <c>power</c> is its mining tier, the
    /// number a block's <c>tools</c> requirement compares against (default 0.5, the bare-hand
    /// baseline); the damage a hit actually removes is the item's <see cref="BlockDamage"/>.
    /// <c>hitDelayMs</c> is the gap between hits in milliseconds (default 600), so 5000 is one
    /// hit per five seconds.
    /// </summary>
    public sealed class ToolDefinition
    {
        /// <summary>Mining tier compared against a block's <c>tools</c> requirement; default 0.5.</summary>
        public float? Power { get; set; }

        /// <summary>Milliseconds between hits; omitted, a punch takes 600 and a block hit 300.</summary>
        public float? HitDelayMs { get; set; }

        /// <summary>Milliseconds between block hits when it differs from <see cref="HitDelayMs"/>: a smithing hammer works an
        /// anvil a blow every couple of seconds but mines at a pickaxe's pace. Omitted, mining uses <see cref="HitDelayMs"/>.</summary>
        public float? MineDelayMs { get; set; }
    }

    /// <summary>
    /// Optional spritesheet: the texture holds a grid of frames instead of one sprite.
    /// Frames are row-major (frame 0 is the top-left cell) and picked per draw by
    /// <c>mode</c>: <c>heading</c> selects from the player's compass heading (north = 0),
    /// <c>loop</c> slides through them at <c>fps</c>, <c>clock</c> follows the time of day (its frames are laid out
    /// as <see cref="VoxelEngine.UI.Hud.ClockFace"/> says). Omit the whole object for a plain sprite.
    /// </summary>
    public SpritesheetDefinition? Spritesheet { get; set; }

    /// <summary>The <c>spritesheet</c> object: grid size plus how frames are picked.</summary>
    public sealed class SpritesheetDefinition
    {
        /// <summary>Cells across the texture.</summary>
        public int? Cols { get; set; }

        /// <summary>Cells down the texture.</summary>
        public int? Rows { get; set; }

        /// <summary>Frames used, from the top-left; defaults to the whole grid.</summary>
        public int? Frames { get; set; }

        /// <summary><c>heading</c>, <c>loop</c> or <c>clock</c>.</summary>
        public string? Mode { get; set; }

        /// <summary>Frames per second for <c>loop</c>; defaults to 8.</summary>
        public float? Fps { get; set; }
    }

    /// <summary>The <c>use</c> object: the action plus the block and item it works with.</summary>
    public sealed class UseDefinition
    {
        /// <summary><c>pickup_fluid</c>, <c>place_fluid</c>, <c>place_stack</c>,
        /// or <c>ignite_campfire</c>.</summary>
        public string? Action { get; set; }

        /// <summary>Item the use swaps this one for, e.g. <c>item/water_bucket</c>.</summary>
        public string? Result { get; set; }

        /// <summary>Fluid block the action picks up or places, e.g. <c>block/water</c>.</summary>
        public string? Fluid { get; set; }

        /// <summary>For <c>pickup_fluid</c>: whether it scoops its <see cref="Fluid"/> alone (a wooden bucket), instead of
        /// any fluid that has a full bucket of its own (<see cref="Items.Item.OnlyItsFluid"/>).</summary>
        public bool OnlyFluid { get; set; }

        /// <summary>
        /// Stackable block a <c>place_stack</c> action builds up, e.g. <c>block/pebble</c>
        /// for flint. Right-clicking the block adds one unit, right-clicking anything else
        /// grounds a fresh pile of one. For <c>ignite_campfire</c> it names the firepit
        /// block (a max-count branch pile) the spark can light.
        /// </summary>
        public string? Block { get; set; }

        /// <summary>For <c>upgrade_chest</c>: the chest blocks the kit works on, each with fewer slots than the
        /// <see cref="Block"/> it turns them into. Required with that action and refused with any other.</summary>
        public string[]? From { get; set; }

        /// <summary>
        /// For <c>place_ingot</c>: the data block whose cast model is drawn for this item in a
        /// pile, e.g. <c>block/copper_ingot_block</c>.
        /// </summary>
        public string? Ingot { get; set; }

        /// <summary>
        /// Per-use success chance 0..1 for <c>ignite_campfire</c>; omitted means always.
        /// </summary>
        public float? Chance { get; set; }
        /// <summary>
        /// Seconds the use takes: holding right-click plays a use pose and the use runs only when
        /// the hold completes, so letting go early cancels it and spends nothing. 0 (omitted) is
        /// the old instant use. See <see cref="Item.UseSeconds"/>.
        /// </summary>
        public float? Seconds { get; set; }

        /// <summary>The pose held while the timed use charges: <c>raise</c> (default), <c>eat</c> or <c>bow</c>. See
        /// <see cref="Content.Blocks.UsePose"/>; only meaningful with <see cref="Seconds"/>.</summary>
        public string? Pose { get; set; }

        /// <summary>Sound group played per bite for eating, otherwise when the use takes effect. Omitted: the action's own default
        /// (<see cref="Audio.ItemUseSounds.DefaultFor"/>: a heal eats, a bucket scoops or pours, a hoe tills);
        /// <c>"none"</c> is silence; an unknown group warns and falls back to the default.</summary>
        public string? Sfx { get; set; }

        /// <summary>
        /// Tree species an <c>plant_tree</c> use plants (an acorn plants an oak): the file name
        /// under <c>assets/data/trees/</c>, checked when the use runs.
        /// </summary>
        public string? Tree { get; set; }

        /// <summary>
        /// The entity a <c>summon</c> use wakes (a dragonfly wing wakes the sandworm): the entity file name under
        /// <c>assets/data/entities/</c>, checked when the use runs.
        /// </summary>
        public string? Entity { get; set; }

        /// <summary>The kind of place a <c>mark_place</c> map marks, such as <c>tower</c> or <c>den</c>
        /// (<see cref="Simulation.Maps.MapPlaces.NameOf"/>); required with that action and refused with any other.</summary>
        public string? Place { get; set; }
    }
}
