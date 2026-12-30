using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Interaction;
using VoxelEngine.Particles;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Simulation.Swarms;
using VoxelEngine.Whips;

namespace VoxelEngine.Items;

/// <summary>How a spritesheet item picks its frame each draw.</summary>
public enum ItemAnimationMode
{
    /// <summary>No sheet: the whole texture is the sprite.</summary>
    None,
    /// <summary>Frame follows the player's compass heading, so frame 0 faces north.</summary>
    Heading,
    /// <summary>Frames slide by at <see cref="Item.AnimationFps"/>.</summary>
    Loop,
    /// <summary>Frame follows the world's time of day on the face the player picked (<see cref="ClockFace"/>).</summary>
    Clock,
}

/// <summary>
/// Source-of-truth data for one item: a static singleton built from
/// <c>assets/data/items/&lt;group&gt;/&lt;name&gt;.json</c> by <see cref="ItemFactory"/> and stored in
/// <see cref="ItemRegistry"/>. Instances never change after <see cref="ContentRegistry.Load"/> —
/// per-world state (count, durability, cooldown, rename, enchantments) lives on
/// <see cref="ItemStack"/> instead.
///
/// Behavior families subclass this (bucket pickup/place, stack placing, igniting) and a single
/// item can go further with its own code class registered in
/// <see cref="ItemFactory.CustomCreators"/> (see <see cref="FirestarterItem"/>). Gameplay asks
/// "what does this item do" through the virtuals below instead of branching on ids.
/// </summary>
public abstract class Item
{
    /// <summary>Id assigned at load; shares the block id space (air = 0).</summary>
    public ushort Id { get; }

    /// <summary>Display name for inventory rows and preview headings.</summary>
    public string Name { get; }

    /// <summary>Sprite source, relative to the working directory like every other asset.</summary>
    public string TexturePath { get; }

    /// <summary>
    /// File name (no extension) of the JSON under <c>assets/data/items</c> this item was built
    /// from; empty for synthetic items and block items, which own no item JSON. DevStudio
    /// writes a pure item's <c>display</c> block back to this file.
    /// </summary>
    public string SourceName { get; internal init; } = "";

    /// <summary>What the item does, from its JSON <c>description</c> (a block item's is its block's), shown on its
    /// hover tooltip; null for most items.</summary>
    public string? Description { get; internal init; }

    /// <summary>The Codex Arcana's deeper text about the item, from its JSON <c>lore</c> (a block item's is its block's);
    /// null for most items.</summary>
    public string? Lore { get; internal init; }

    /// <summary>Whether the Field Guide lists and counts the item, from its JSON <c>guide</c> (a block item's is its
    /// block's, <see cref="BlockType.InGuide"/>).</summary>
    public bool InGuide { get; internal init; } = true;

    /// <summary>What right-clicking with this item does; <see cref="ItemUseAction.None"/> for a
    /// plain pickup.</summary>
    public ItemUseAction UseAction { get; internal init; }

    /// <summary>Item id this one becomes after a successful use (a bucket becomes a water
    /// bucket); 0 when the item declares no use or never morphs.</summary>
    public ushort UseResultId { get; internal init; }

    /// <summary>Fluid block id the use picks up or places; 0 when the item declares no use.</summary>
    public ushort UseFluidId { get; internal init; }

    /// <summary>JSON <c>use.onlyFluid</c>: it scoops <see cref="UseFluidId"/> and no other fluid (a wooden bucket).</summary>
    public bool OnlyItsFluid { get; internal init; }

    /// <summary>What a unit of this item leaves in the crafter's inventory when a craft spends it: a full fluid bucket
    /// (<see cref="ItemUseAction.PlaceFluid"/>) leaves the empty one its pour turns it into (<see cref="UseResultId"/>),
    /// since only the fluid goes into the craft, and so does a whole bucket of liquid (<see cref="LiquidEmptiedId"/>); 0
    /// for everything else (<see cref="InventoryCrafting"/>).</summary>
    public ushort CraftRemainderId => UseAction == ItemUseAction.PlaceFluid ? UseResultId : LiquidEmptiedId;

    /// <summary>The cold molten material a whole container of it holds (<c>holds</c>, a creosote bucket); 0 for
    /// everything else. Such a container is full or it is another item.</summary>
    public byte LiquidId { get; internal set; }

    /// <summary>Milliliters of <see cref="LiquidId"/> in it.</summary>
    public int LiquidMl { get; internal set; }

    /// <summary>The item it is once its liquid is spent.</summary>
    public ushort LiquidEmptiedId { get; internal set; }

    /// <summary>
    /// Stackable block id an ignite/place_stack use works on (firepit block for
    /// <see cref="ItemUseAction.IgniteCampfire"/>); 0 for every other action.
    /// </summary>
    public ushort UseBlockId { get; internal init; }

    /// <summary>The chest blocks an <see cref="ItemUseAction.UpgradeChest"/> kit turns into its <see cref="UseBlockId"/>
    /// (<c>use.from</c>); empty for every other item.</summary>
    public IReadOnlyList<ushort> UpgradesFrom { get; internal init; } = [];

    /// <summary>Per-use success chance 0..1 for ignite uses; 1 for everything else.</summary>
    public float UseChance { get; internal init; } = 1f;

    /// <summary>Uses before this item breaks (10 for a firestarter); 0 means endless.</summary>
    public int MaxDurability { get; internal init; }

    /// <summary>Seconds one unit of this item keeps a kiln lit (coal 60); 0 = not a fuel.</summary>
    public float FuelSeconds { get; internal set; }

    /// <summary>Sound group played at a station this item is put into (a hearth, a quern, an anvil, a barrel): the
    /// item's <c>insertSfx</c>, else a block's by its material and any other item's by whether it burns
    /// (<see cref="Audio.BlockSounds.InsertGroupFor"/>, <see cref="Audio.BlockSounds.InsertGroupForItem"/>).</summary>
    public string InsertSfx { get; internal init; } = Audio.BlockSounds.InsertStoneGroup;

    /// <summary>Milliliters of molten metal one vessel holds, melted and pending together;
    /// 0 = not a crucible. See <see cref="CrucibleItem"/>.</summary>
    public int CrucibleCapacityMl { get; internal init; }

    /// <summary>Whether this vessel takes hot material (<c>crucible.heatproof</c>,
    /// true by default); meaningful only with a <see cref="CrucibleCapacityMl"/>.</summary>
    public bool CrucibleHeatproof { get; internal set; } = true;

    /// <summary>Whether this vessel hangs from a handle (<c>crucible.handle</c>, a bucket): what is in it never burns its
    /// carrier, and it never stands in a fire.</summary>
    public bool CrucibleHandle { get; internal set; }

    /// <summary>The liquid a filled bucket shows over its sprite (<c>fluidLayer</c>), or null. Resolved by
    /// <c>VesselLinkResolver</c> once the materials exist.</summary>
    public FluidLayer? FluidLayer { get; internal set; }

    /// <summary>The item this vessel turns back into once emptied (<c>crucible.emptyForm</c>), or 0 when it stays
    /// itself. Resolved by <c>VesselLinkResolver</c> once every item exists.</summary>
    public ushort VesselEmptyFormId { get; internal set; }

    /// <summary>The molten material a vessel named for its liquid comes full of (<c>fluidLayer.liquid</c>, a latex bucket),
    /// or 0. Resolved by <c>VesselLinkResolver</c> once the materials exist.</summary>
    public byte VesselLiquidId { get; internal set; }

    /// <summary>The block this vessel stands as when it is set down (<c>standsAs</c>), or 0 for an item that never is.
    /// Resolved by <c>VesselLinkResolver</c> once every block exists.</summary>
    public ushort StandsAsId { get; internal set; }

    /// <summary>The vessel this empty container turns into to take each liquid (<c>liquidForms</c>), by molten
    /// material id; empty for every other item. Resolved by <c>VesselLinkResolver</c> once the materials exist.</summary>
    public IReadOnlyDictionary<byte, ushort> LiquidForms { get; internal set; } = EmptyForms;

    private static readonly Dictionary<byte, ushort> EmptyForms = new();

    /// <summary>
    /// Baked geometry for an item that declares a <c>model</c>, so a station can draw it as
    /// real 3D (a crucible in a kiln's hearth) rather than as its flat sprite. Null for every
    /// item that names none; filled by <see cref="ContentRegistry.BakeModels"/>.
    /// </summary>
    public BakedModel? BakedModel { get; internal set; }

    /// <summary>
    /// The 3D shape this item is drawn as in the world (held, thrown, dropped) in place of its extruded
    /// sprite, from its JSON <c>heldModel</c>; null for a sprite item. The sprite stays the icon either way.
    /// </summary>
    public HeldModel? HeldModel { get; internal init; }

    /// <summary>Whether the copy in a player's hand stays the sprite although the item has a <see cref="HeldModel"/>
    /// (an arrow, which is 3D only once it is nocked, shot, stuck or dropped).</summary>
    public bool SpriteInHand { get; internal init; }

    /// <summary>Whether the <see cref="HeldModel"/> is only what a player's hand carries and the item is its sprite
    /// everywhere else in the world (the open Codex Arcana).</summary>
    public bool ModelOnlyInHand { get; internal init; }

    /// <summary>Whether the item is drawn as its <see cref="HeldModel"/> rather than its sprite: always for a 3D item,
    /// except <paramref name="inHand"/> (carried in a player's hand) for one that keeps its sprite there, and out of it
    /// for one that is a model only there.</summary>
    public bool DrawnAsModel(bool inHand) => HeldModel != null && !(inHand ? SpriteInHand : ModelOnlyInHand);

    /// <summary>Whether the copy in a player's hand is the item's <see cref="BakedModel"/> (its JSON <c>model</c>, the
    /// shape it stands as in a station or on the ground) posed by its <c>display</c> in the sprite's place, from its
    /// JSON <c>modelInHand</c>: a crucible is carried as its bowl. The sprite stays the icon and the drop.</summary>
    public bool ModelInHand { get; internal init; }

    /// <summary>Whether the copy in a player's hand is the block it stands as (<see cref="StandsAsId"/>), hung upright from
    /// the fist by its bail, from its JSON <c>hangsInHand</c>: a bucket. The sprite stays the icon and the drop.</summary>
    public bool HangsInHand { get; internal init; }

    /// <summary>The block model the copy in a player's hand is drawn as, or null for a sprite or a
    /// <see cref="HeldModel"/>.</summary>
    public BakedModel? HandModel =>
        ModelInHand ? BakedModel : HangsInHand ? BlockType.ById[StandsAsId]?.BakedModel : null;

    /// <summary>JSON <c>single</c>: every one is carried apart, one to a slot (a saddle), in the tools' pool, instead of
    /// stacking with its kind.</summary>
    public bool Single { get; internal init; }

    /// <summary>JSON <c>toolsTab</c>: whether the item belongs to the tools tab, for one the rule of
    /// <see cref="TabCategory"/> judges wrong (a handsaw, whose use is a workbench's); null leaves it to the rule.</summary>
    public bool? ToolsTab { get; internal init; }

    /// <summary>JSON <c>bindsTo</c>: the waystone scroll this item becomes when it is used on a waystone its holder has
    /// discovered (paper, or an empty scroll itself), or 0 for an item that binds to none.</summary>
    public ushort BindsToId { get; internal init; }

    /// <summary>JSON <c>petrified</c>: what this turns back into in restoring water
    /// (<see cref="Simulation.Garden.Restoration.PetrifiedRestorer"/>), or null for an item that is not petrified.</summary>
    public PetrifiedForm? Petrified { get; internal init; }

    /// <summary>JSON <c>rail</c>: what the item does with the railway (lays track, sets a cart down), or nothing.</summary>
    public RailRole Rail { get; internal init; }

    /// <summary>JSON <c>wire</c>: how the item is strung between electric connectors, or null.</summary>
    public WireProfile? Wire { get; internal init; }

    /// <summary>JSON <c>cutsWire</c>: whether a right-click with it takes a strung wire down.</summary>
    public bool CutsWire { get; internal init; }

    /// <summary>Whether the item declares a <c>tool</c> block and therefore mines as a tool
    /// rather than at the bare-hand baseline. Membership in tool tags comes from the tag
    /// files, not from this flag.</summary>
    public bool IsTool { get; internal init; }

    /// <summary>Mining tier: what a block's <c>tools</c> requirement is compared against, and
    /// nothing else. Not a damage number — a hit removes <see cref="BlockDamage"/>.</summary>
    public float ToolPower { get; internal init; } = Mining.DefaultPower;

    /// <summary>Milliseconds between hits the item's tool declares, or null when it declares none; see <see cref="Mining"/>.</summary>
    public float? HitDelayMs { get; internal init; }

    /// <summary>Milliseconds between block hits when the tool's mining pace differs from <see cref="HitDelayMs"/> (a smithing
    /// hammer), or null when it mines at that pace.</summary>
    public float? MineDelayMs { get; internal init; }

    /// <summary>Attack behavior the left-click drives; see <see cref="AttackPattern"/>.</summary>
    public AttackPattern Attack { get; internal init; } = AttackPattern.Punch;

    /// <summary>sRGB color of the slice trail this blade's swings leave, from its JSON <c>trail</c>
    /// object; null when it names none (only a slice or sword item may).</summary>
    public Rgba? TrailColor { get; internal init; }

    /// <summary>The slice trail color a swing of this item is drawn with: its own
    /// <see cref="TrailColor"/>, else <see cref="ParticleConfig.SliceTrailDefaultColor"/>.</summary>
    public Rgba TrailColorOrDefault => TrailColor ?? ParticleConfig.SliceTrailDefaultColor;

    /// <summary>The bone fragments a landed hit with this blade sprays (see
    /// <see cref="ShrapnelProfile"/>), or null when it sprays none. Only a slice or sword item may
    /// name one.</summary>
    public ShrapnelProfile? Shrapnel { get; internal init; }

    /// <summary>The status effects a landed hit with this blade or tool puts on the enemy, each rolled on its own (its JSON
    /// <c>onHit</c>); empty for most items. Only a blade or a tool may name any.</summary>
    public IReadOnlyList<GearPassive> OnHit { get; internal init; } = [];

    /// <summary>The swarm a landed hit with this blade calls onto the enemy (its JSON <c>hitSwarm</c>), or null.</summary>
    public SwarmCall? HitSwarm { get; internal init; }

    /// <summary>Whether a landed hit with this blade kills outright (its JSON <c>slays</c>), ruled on by
    /// <see cref="Interaction.MobStrikes.StrikeMob"/>.</summary>
    public bool Slays { get; internal init; }

    /// <summary>The age a player who makes one has reached (<see cref="InventoryPanel.Inventory.NoteMade"/>): that of the metal it
    /// is made of, Oak for everything that marks none.</summary>
    public MaterialAge Age { get; internal init; }

    /// <summary>Damage one left-click hit removes from a block's hardness; the bare-hand
    /// baseline by default.</summary>
    public float BlockDamage { get; internal init; } = Mining.DefaultBlockDamage;

    /// <summary>Damage one punch deals to an enemy; the bare-hand baseline by default.</summary>
    public float EntityDamage { get; internal init; } = Mining.DefaultEntityDamage;

    /// <summary>Damage a full-charge throw deals; null when this item cannot be thrown.</summary>
    public float? ThrowDamage { get; internal init; }

    /// <summary>Whether right-click in the air can charge and release this item as a projectile.</summary>
    public bool IsThrowable => ThrowDamage.HasValue;

    /// <summary>Whether a thrown copy flies point first along its velocity (a javelin) rather than tumbling, and is aimed that way in the hand while it is wound up.</summary>
    public bool ThrowAligned { get; internal init; }

    /// <summary>The share of the throw charge (0..1) a release needs to throw this item; an earlier release cancels.</summary>
    public float ThrowChargeNeeded { get; internal init; }

    /// <summary>Multiplier on the launch speed of a thrown copy (1 = the shared throw speed).</summary>
    public float ThrowSpeedScale { get; internal init; } = 1f;

    /// <summary>How the item flies when a right-click throws it at once, with no wind-up (JSON <c>throwBolt</c>), or null for
    /// a throw that is charged.</summary>
    public ThrowBolt? ThrowBolt { get; internal init; }

    /// <summary>What goes off when the item has been thrown and its fuse has burnt down (JSON <c>explosive</c>), or null for
    /// an item that is no explosive. It flies as a <see cref="Entities.LitStick"/>.</summary>
    public ExplosiveProfile? Explosive { get; internal init; }

    /// <summary>How strongly the item's sprite (or held model) glows in the world; 0 for one that does not.
    /// <see cref="VoxelEngine.Graphics.ItemMeshCache"/> registers its textures with
    /// <see cref="VoxelEngine.Rendering.EmissiveTextures"/>.</summary>
    public float Emissive { get; internal init; }

    /// <summary>The sprite's emissive mask (red channel, laid out like the sprite and its frames), or null
    /// for a glowing item whose whole sprite glows.</summary>
    public string? EmissiveMaskPath { get; internal init; }

    /// <summary>The particles a flying copy sheds along its path and bursts into where it ends
    /// (<see cref="ProjectileTrails"/>); empty for an item that leaves none.</summary>
    public IReadOnlyList<ParticleLook> FlightTrail { get; internal init; } = [];

    /// <summary>The status effect a mob's missile of this item is made of (JSON <c>missileEffect</c>), which decides what
    /// shrugs it off (<see cref="Entities.Mob.ShrugsOff"/>), or null for a plain one.</summary>
    public string? MissileEffect { get; internal init; }

    /// <summary>Whether holding the item takes both hands (JSON <c>hands: 2</c>): while it is the selected item the
    /// offhand is disabled (<see cref="UI.InventoryPanel.Inventory.OffhandUsable"/>).</summary>
    public bool TwoHanded { get; internal init; }

    /// <summary>How the item guards when raised (JSON <c>guard</c>: a shield, a sword), or null when it does not.</summary>
    public GuardProfile? Guard { get; internal init; }

    /// <summary>A sword's charged heavy attack (JSON <c>heavy</c>), or null when it has none.</summary>
    public HeavyProfile? Heavy { get; internal init; }

    /// <summary>A slice blade's own swing length (JSON <c>swingSeconds</c>), or null for the shared one
    /// (<see cref="Interaction.Combat.SliceSeconds"/> resolves it).</summary>
    public float? SwingSeconds { get; internal init; }

    /// <summary>The weapon's own melee reach (JSON <c>reach</c>), or null for the full one
    /// (<see cref="Interaction.Combat.ReachOf"/> resolves it).</summary>
    public float? Reach { get; internal init; }

    /// <summary>A scythe's sweep (JSON <c>sweep</c>), or null: breaking a block of its tag breaks the tagged blocks around
    /// it too (<see cref="Interaction.ScytheSweep"/>). A scythe without one only strikes.</summary>
    public SweepProfile? Sweep { get; internal init; }

    /// <summary>A whip's reach, timing and lash (JSON <c>whip</c>), or null (<see cref="WhipAttack"/>).</summary>
    public WhipProfile? Whip { get; internal init; }

    /// <summary>A bow's shot and string (JSON <c>bow</c>), or null: releasing its draw shoots its ammo
    /// (<see cref="Interaction.BowShot"/>).</summary>
    public BowProfile? Bow { get; internal init; }

    /// <summary>How a blade sits in the fist and which side is sharp (JSON <c>blade</c>), or null: drawn in a hand, the
    /// sprite turns about its grip and the display translation places the grip (<see cref="Player.HeldItemPose.SpriteSpace"/>).</summary>
    public BladeHold? Blade { get; internal init; }

    /// <summary>A fishing rod's cast and line (JSON <c>rod</c>), or null: its right-click winds up and casts a lure
    /// (<see cref="Simulation.Fishing.FishingCast"/>).</summary>
    public RodProfile? Rod { get; internal init; }

    /// <summary>What the item does on a rod's hook (JSON <c>bait</c>), or null when it is no bait.</summary>
    public BaitProfile? Bait { get; internal init; }

    /// <summary>Whether a thrown copy stays stuck where it lands (terrain or a mob) rather than becoming a loose drop.</summary>
    public bool ThrowSticks { get; internal init; }

    /// <summary>Whether the item only flies off a bow (a bow's ammo): never thrown by hand, so it has no
    /// <see cref="ThrowDamage"/> and is not <see cref="IsThrowable"/>.</summary>
    public bool ShotOnly { get; internal init; }

    /// <summary>What this ammo adds to the full-draw damage of the bow that shoots it; 0 for anything else.</summary>
    public float ShotDamage { get; internal init; }

    /// <summary>Whether a release at <paramref name="charge01"/> throws this item rather than canceling the wind-up.</summary>
    public bool ThrowsAt(float charge01) => IsThrowable && charge01 >= ThrowChargeNeeded;

    /// <summary>The block whose cube a thrown copy is drawn as instead of this item's sprite, or 0 for the sprite.</summary>
    public ushort ThrowBlockId { get; internal init; }

    /// <summary>The edge, in blocks, a thrown copy's <see cref="ThrowBlockId"/> cube is drawn at, or null for a drop's size.</summary>
    public float? ThrowSize { get; internal init; }

    /// <summary>The 3D shape a flying copy is drawn as in place of the sprite, with how it turns in the air, from the
    /// item's JSON <c>throwModel</c>; null for an item that flies as what it is everywhere else.</summary>
    public ThrowModel? ThrowModel { get; internal init; }

    /// <summary>The data block whose model represents this ingot in a pile (<see cref="ItemUseAction.PlaceIngot"/>), or 0.</summary>
    public ushort IngotBlockId { get; internal init; }

    /// <summary>Seconds between uses of this item; 0 means the global click rate applies.</summary>
    public float UseDelaySeconds { get; internal init; }

    /// <summary>
    /// Seconds holding right-click takes before this item's use runs (a bandage wrap, a
    /// firestarter strike): the world plays a use pose while the button is held and only runs the
    /// use at completion, so letting go early cancels it and spends nothing. 0 is an instant use.
    /// </summary>
    public float UseSeconds { get; internal init; }

    /// <summary>
    /// Whether right-click means something for this item on its own (a use action, a timed use, a staff's cast), even
    /// when it has nothing to act on right now. Such an item in the main hand keeps the click from falling through to the
    /// offhand, so a finished firestarter or bandage never fires the offhand item.
    /// </summary>
    public bool HasRightClickAction => UseAction != ItemUseAction.None || UseSeconds > 0f || this is StaffItem;

    /// <summary>The pose held while the timed use charges (<see cref="UseSeconds"/>).</summary>
    public UsePose UsePose { get; internal init; }

    /// <summary>Sound group for each bite or other right-click use effect (the item's <c>use.sfx</c>, else
    /// its action's default, <see cref="Audio.ItemUseSounds.DefaultFor"/>); null for silence.</summary>
    public string? UseSfx { get; internal init; }

    /// <summary>The tree species an <c>plant_tree</c> use plants (an acorn plants an oak), or null.</summary>
    public string? UseTreeName { get; internal init; }

    /// <summary>The entity a <c>summon</c> use wakes (a dragonfly wing wakes the sandworm) or a <c>place_entity</c> use sets up, or
    /// null.</summary>
    public string? UseEntityName { get; internal init; }

    /// <summary>Cells across the spritesheet texture; 1 for a plain sprite.</summary>
    public int SpriteCols { get; internal init; } = 1;

    /// <summary>Cells down the spritesheet texture; 1 for a plain sprite.</summary>
    public int SpriteRows { get; internal init; } = 1;

    /// <summary>Frames used from the top-left, row-major; 1 for a plain sprite.</summary>
    public int FrameCount { get; internal init; } = 1;

    /// <summary>How the frame is picked each draw; <see cref="ItemAnimationMode.None"/> for a plain sprite.</summary>
    public ItemAnimationMode Animation { get; internal init; } = ItemAnimationMode.None;

    /// <summary>Frames per second for <see cref="ItemAnimationMode.Loop"/>; ignored otherwise.</summary>
    public float AnimationFps { get; internal init; } = 8f;

    /// <summary>Held-item rotation as [pitch, yaw, roll] degrees; the default [-30, 10, 0]
    /// stands the sprite nearly upright over the hand with a slight sideways cant, like a
    /// pickaxe, without ever going edge-on.</summary>
    public Vector3 DisplayRotation { get; internal init; } = new(-30f, 10f, 0f);

    /// <summary>Held-item offset in blocks of hand space, applied after the rotation.</summary>
    public Vector3 DisplayTranslation { get; internal init; } = Vector3.Zero;

    /// <summary>Held-item uniform scale multiplier.</summary>
    public float DisplayScale { get; internal init; } = 1f;

    /// <summary>Which inventory pool this item stores into: Tools for one with a state of its own, which is carried as
    /// separate instances, Misc for one that stacks (a pickaxe too). Which tab it belongs to is <see cref="TabCategory"/>.</summary>
    public virtual InventoryCategory StorageCategory =>
        UseResultId != 0 || MaxDurability > 0 || Single ? InventoryCategory.Tools : InventoryCategory.Misc;

    /// <summary>Which panel tab lists this item (<see cref="InventoryTabs"/>) and whose room it takes
    /// (<see cref="Inventory.RoomOf"/>), apart from the pool it is stored in: the tools' for whatever is held as a tool or
    /// a weapon (<see cref="ToolsTab"/> overrides), else the materials'.</summary>
    public virtual InventoryCategory TabCategory =>
        (ToolsTab ?? HeldAsTool) ? InventoryCategory.Tools : InventoryCategory.Misc;

    // Mines, fights, shoots, fishes or guards in the hand, works what it is used on without being spent, or carries a
    // state of its own. An action that spends the item (planting, eating, laying a pebble) leaves it a material.
    private bool HeldAsTool =>
        StorageCategory == InventoryCategory.Tools || IsTool || Attack != AttackPattern.Punch
        || Bow != null || Rod != null || Guard != null
        || UseAction is ItemUseAction.Till or ItemUseAction.ConfigureSides or ItemUseAction.FilterChests
            or ItemUseAction.TapSap;

    /// <summary>
    /// Whether holding this item should make the block selection raycast see fluids. Only an
    /// item that scoops one needs to aim at water; for everything else the water is aimed
    /// through, so a pond never blocks placing a block on its floor.
    /// </summary>
    public virtual bool TargetsFluids => false;

    /// <summary>Whether a use that took effect ends the right-click hold, so holding the button never repeats it (a map
    /// read once per press, one paper bound to a waystone).</summary>
    public virtual bool UseEndsHold => BindsToId != 0;

    /// <summary>
    /// Right-click behavior while holding this item, against whatever the player is aiming
    /// at. Pure decision + effect logic through <paramref name="ctx"/>; the caller
    /// (<c>WorldItemUse.DispatchUse</c>) applies the returned morph and punch. The base answers
    /// "nothing happens" so plain pickups need no override. <paramref name="stack"/> is the
    /// selected tool instance, or null for stackable (misc) items like flint.
    /// </summary>
    public virtual ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack) => ItemUseResult.Ignored;

    /// <summary>
    /// Whether a timed use (<see cref="UseSeconds"/>) may begin charging against what the player aims at: an item whose
    /// use only works on some target (a firestarter on a full branch pile) answers false elsewhere, so no wind-up plays
    /// for a strike that could never land. The base answers true (a bandage needs no target).
    /// </summary>
    public virtual bool HasUseTarget(ItemUseContext ctx) => true;

    /// <summary>Held-item transform in hand space: scaled, rotated (yaw, then pitch, then roll),
    /// then translated. The renderer composes it under the hand matrix, so the item rides
    /// the arm swing and the mine pump. <paramref name="rotationOffsetDegrees"/> is what the pose adds to
    /// the display rotation for this frame (<c>PlayerModel.HeldItemRotationOffset</c>, the same
    /// <c>[pitch, yaw, roll]</c> degrees), zero by default.</summary>
    public Matrix4x4 DisplayMatrix(Vector3 rotationOffsetDegrees = default) =>
        ComposeDisplay(DisplayRotation + rotationOffsetDegrees, DisplayTranslation, DisplayScale);

    /// <summary>The one display-transform formula, shared by an item's held pose and an entity's held item
    /// (<c>EntityType.HeldTransform</c>): scaled, rotated by <paramref name="rotationDegrees"/> as
    /// <c>[pitch, yaw, roll]</c> (yaw, then pitch, then roll), then translated.</summary>
    public static Matrix4x4 ComposeDisplay(Vector3 rotationDegrees, Vector3 translation, float scale)
    {
        var radians = rotationDegrees * (MathF.PI / 180f);
        return Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z)
            * Matrix4x4.CreateTranslation(translation);
    }

    /// <summary>Frame to draw for this item at this moment.</summary>
    /// <param name="timeSeconds">Scene clock, driving <see cref="ItemAnimationMode.Loop"/>.</param>
    /// <param name="headingDegrees">Compass heading (0 = north), driving <see cref="ItemAnimationMode.Heading"/>.</param>
    public int FrameAt(float timeSeconds, float headingDegrees) => Animation switch
    {
        ItemAnimationMode.Heading => Compass.HeadingFrame(headingDegrees, FrameCount),
        ItemAnimationMode.Loop => LoopFrame(timeSeconds, AnimationFps, FrameCount),
        ItemAnimationMode.Clock => ClockFace.CurrentFrame(),
        _ => 0,
    };

    /// <summary>Loop frame at a moment: frame 0 at t = 0, advancing at <paramref name="fps"/>.</summary>
    public static int LoopFrame(float timeSeconds, float fps, int frameCount)
    {
        if (frameCount <= 0 || fps <= 0f || !float.IsFinite(timeSeconds)) return 0;
        return MathUtils.Mod(MathUtils.FloorToInt(timeSeconds * fps), frameCount);
    }

    /// <summary>Minimal member for synthetic items (see <see cref="BlockItem"/>).</summary>
    protected Item(ushort id, string name)
    {
        Id = id;
        Name = name;
        TexturePath = "";
    }

    /// <summary>Data-driven member: every JSON-backed item is built from one of these by
    /// <see cref="ItemFactory"/>.</summary>
    protected Item(ItemFactory.ItemSpec spec)
    {
        Id = spec.Id;
        Name = spec.Name;
        TexturePath = spec.TexturePath;
        SourceName = spec.SourceName;
        Description = spec.Description;
        Lore = spec.Lore;
        InGuide = spec.InGuide;
        UseAction = spec.Action;
        UseResultId = spec.ResultId;
        UseFluidId = spec.FluidId;
        UseBlockId = spec.BlockId;
        UpgradesFrom = spec.UpgradesFrom ?? [];
        UseChance = spec.Chance;
        MaxDurability = spec.Durability;
        FuelSeconds = spec.FuelSeconds;
        InsertSfx = spec.InsertSfx ?? Audio.BlockSounds.InsertGroupForItem(spec.FuelSeconds);
        CrucibleCapacityMl = spec.CrucibleCapacityMl;
        UseDelaySeconds = spec.UseDelay;
        UseSeconds = spec.UseSeconds;
        UsePose = spec.UsePose;
        UseSfx = spec.UseSfx;
        UseTreeName = spec.TreeName;
        UseEntityName = spec.EntityName;
        SpriteCols = spec.SpriteCols;
        SpriteRows = spec.SpriteRows;
        FrameCount = spec.FrameCount;
        Animation = spec.Animation;
        AnimationFps = spec.AnimationFps;
        DisplayRotation = spec.Rotation;
        DisplayTranslation = spec.Translation;
        DisplayScale = spec.Scale;
        IsTool = spec.IsTool;
        ToolPower = spec.ToolPower;
        HitDelayMs = spec.HitDelayMs;
        MineDelayMs = spec.MineDelayMs;
        Attack = spec.Attack;
        TrailColor = spec.TrailColor;
        Shrapnel = spec.Shrapnel;
        OnHit = spec.OnHit ?? [];
        HitSwarm = spec.HitSwarm;
        Slays = spec.Slays;
        Age = spec.Age;
        BlockDamage = spec.BlockDamage;
        EntityDamage = spec.EntityDamage;
        ThrowDamage = spec.ThrowDamage;
        ThrowAligned = spec.ThrowAligned;
        ThrowBlockId = spec.ThrowBlockId;
        ThrowSize = spec.ThrowSize;
        ThrowModel = spec.ThrowModel;
        IngotBlockId = spec.IngotBlockId;
        HeldModel = spec.HeldModel;
        SpriteInHand = spec.SpriteInHand;
        ModelOnlyInHand = spec.ModelOnlyInHand;
        ModelInHand = spec.ModelInHand;
        HangsInHand = spec.HangsInHand;
        Single = spec.Single;
        ToolsTab = spec.ToolsTab;
        BindsToId = spec.BindsToId;
        OnlyItsFluid = spec.OnlyItsFluid;
        Petrified = spec.Petrified;
        Rail = spec.Rail;
        Wire = spec.Wire;
        CutsWire = spec.CutsWire;
        ThrowChargeNeeded = spec.ThrowChargeNeeded;
        ThrowSpeedScale = spec.ThrowSpeedScale;
        ThrowBolt = spec.ThrowBolt;
        Explosive = spec.Explosive;
        Emissive = spec.Emissive;
        EmissiveMaskPath = spec.EmissiveMaskPath;
        FlightTrail = spec.FlightTrail ?? [];
        MissileEffect = spec.MissileEffect;
        TwoHanded = spec.TwoHanded;
        Guard = spec.Guard;
        Heavy = spec.Heavy;
        SwingSeconds = spec.SwingSeconds;
        Reach = spec.Reach;
        Sweep = spec.Sweep;
        Whip = spec.Whip;
        Bow = spec.Bow;
        Blade = spec.Blade;
        Rod = spec.Rod;
        Bait = spec.Bait;
        ThrowSticks = spec.ThrowSticks;
        ShotOnly = spec.ShotOnly;
        ShotDamage = spec.ShotDamage;
        Rarity = spec.Rarity;
    }

    /// <summary>The item's base rarity (a rolled instance may carry its own, see <c>ModifiersComponent</c>).</summary>
    public Rarity Rarity { get; internal init; }
}
