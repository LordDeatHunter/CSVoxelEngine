using System.Collections.Generic;
using System.Text.Json;

namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of <c>assets/data/entities/&lt;name&gt;.json</c>.</summary>
public sealed class EntityDefinition
{
    /// <summary>Display name; defaults to the file name when omitted.</summary>
    public string? Name { get; set; }

    /// <summary>What the creature is and does, in a line or two on its Field Guide page. Every kind a player can hit has
    /// one.</summary>
    public string? Description { get; set; }

    /// <summary>A deeper text, which the Codex Arcana shows on the creature's page once it is studied; omitted for a
    /// creature with nothing more to say.</summary>
    public string? Lore { get; set; }

    /// <summary>
    /// Maximum (and starting) hit points of one spawn. Optional, at least 1 when present. An
    /// entity with no hp has no health pool and cannot back a mob.
    /// </summary>
    public int? Hp { get; set; }

    /// <summary>
    /// Loot table rolled when the entity dies, by file name. Omitted or <c>"none"</c> drops
    /// nothing. A named table must exist (same schema as block loot).
    /// </summary>
    public string? Loot { get; set; }

    /// <summary>
    /// How the entity treats a player, which picks its map pin's color: <c>"hostile"</c> (the default when omitted)
    /// attacks on sight, <c>"neutral"</c> leaves a player alone until provoked (or flees).
    /// </summary>
    public string? Attitude { get; set; }

    /// <summary>
    /// What a hit sprays off the entity. Omitted is red blood; <c>"none"</c> sprays nothing (bone, stone);
    /// <c>{"color": [r, g, b]}</c> (sRGB 0..255) sprays that color (a spider's blue ichor).
    /// </summary>
    public JsonElement? Blood { get; set; }

    /// <summary>The leaves painted on the entity's skin, which are drawn in the foliage color of the place it stands in.
    /// Omitted, the whole skin shows as painted.</summary>
    public FoliageDefinition? Foliage { get; set; }

    /// <summary>
    /// Status effect file names (<c>assets/data/effects</c>) this entity can never be given: an effect applied to it is
    /// refused (a frost wisp's <c>frostburn</c>). Omitted is immune to nothing; every name is
    /// checked against the loaded effects.
    /// </summary>
    public string[]? Immune { get; set; }

    /// <summary>
    /// Status effect file names this entity is weak to: their damage ticks bite <see cref="MobConfig.WeaknessDamageFactor"/>
    /// times as hard (the undead mummies and pharaoh burn fast). An entity weak to <c>soaked</c> is hurt by water: standing
    /// in it, a water spell and being wet through (the magmaborn). Omitted is weak to nothing; every name is checked
    /// against the loaded effects.
    /// </summary>
    public string[]? WeakTo { get; set; }

    /// <summary>Item tag (<c>assets/data/tags</c>: <c>axe</c>, <c>pickaxe</c>) to the factor on a blow struck or thrown with an
    /// item of it (the forest ent's wood takes <c>{"axe": 2}</c>). Omitted is no tool bites harder; every tag is checked
    /// against the loaded tags and every factor is above 0.</summary>
    public Dictionary<string, float>? ToolDamage { get; set; }

    /// <summary>Sound group of a landed blow from a tool <see cref="ToolDamage"/> favors, over the hit sound; omitted is
    /// none.</summary>
    public string? ToolSfx { get; set; }

    /// <summary>Whether fire does nothing at all to this entity (a creature of hell, or one made of fire): not lava, a
    /// burning block or a campfire, not the <c>burning</c> effect, and a spell or a bolt of fire glances off it. It stands
    /// for <c>burning</c> in <see cref="Immune"/> and for <see cref="LavaProof"/>, which need not be written then. Omitted is
    /// false.</summary>
    public bool FireProof { get; set; }

    /// <summary>Whether lava never burns this entity, though other fire does (a fixture). Omitted is false: it burns like any
    /// mob.</summary>
    public bool LavaProof { get; set; }

    /// <summary>Whether blocks that prick mobs (thorns, a block's <c>contactDamage.hurtsMobs</c>) spare this entity: neither
    /// their damage nor their effect reaches it (the lost garden's own mobs and bosses). Omitted is false.</summary>
    public bool ThornProof { get; set; }

    /// <summary>Whether this entity never sinks into quicksand or deep mud (a block's <c>mire</c>): the natives of the
    /// desert, the swamp and the jungle, who know where to step. Flyers, slimes and crawlers never do, nor does an
    /// <see cref="Ambient"/> critter (too light) or a <see cref="Fixture"/>, which need not say so. Omitted is false.</summary>
    public bool MireProof { get; set; }

    /// <summary>Whether this entity is pure ambience (a pollen mote, a firefly): no health, never hurt, never
    /// hit-tested by a swing, a throw or a spell, no healthbar. Needs no <c>loot</c>. Omitted is false.</summary>
    public bool Ambient { get; set; }

    /// <summary>Whether this entity is a thing a player sets up (the training dummy) rather than a creature: an item's
    /// <c>place_entity</c> may name it, and hitting it earns nothing (<see cref="Entities.Mob.IsFixture"/>). Omitted is
    /// false.</summary>
    public bool Fixture { get; set; }

    /// <summary>The guard this kind raises against a player's frontal melee blows (CB-7, CB-11): the name
    /// of a <see cref="MobConfig.GuardTunings"/> entry (<c>shield</c>, <c>arms</c>, <c>chieftain</c>), or omitted for a kind
    /// that never blocks. Its model must have the <c>guard</c> and <c>guard_break</c> clips.</summary>
    public string? Guard { get; set; }

    /// <summary>Whether a player can stand on top of this entity's body and lands on it softly (a sky jellyfish's
    /// bell). Omitted is false: a body walks through it like any mob.</summary>
    public bool Platform { get; set; }

    /// <summary>Whether this is a miniboss (a dire boar, a goblin chieftain, a broodmother): its natural spawn waits out
    /// the world's first <see cref="MobConfig.MinibossGraceSeconds"/> and never lands near a living one
    /// (<see cref="Entities.MobCaps.AllowsMiniboss"/>). Omitted is false.</summary>
    public bool Miniboss { get; set; }

    /// <summary>Whether this is a dinosaur (<see cref="Entities.EntityType.IsDinosaur"/>). Omitted is false.</summary>
    public bool Dinosaur { get; set; }

    /// <summary>Sound group played when a hit lands on this entity without killing it. Omitted:
    /// <see cref="Audio.SfxLibrary.MobHitGroup"/>; <c>"none"</c> is silence; an unknown group warns and falls back
    /// to the default.</summary>
    public string? HitSfx { get; set; }

    /// <summary>Sound group played when a hit kills this entity. Omitted: <see cref="Audio.SfxLibrary.MobDeathGroup"/>;
    /// <c>"none"</c> is silence; an unknown group warns and falls back to the default.</summary>
    public string? DeathSfx { get; set; }

    /// <summary>Sound group played where a body lands on top of this entity, for a <see cref="Platform"/> one (a sky
    /// jellyfish's bell). Omitted is silence; an unknown group warns and is silent.</summary>
    public string? LandedOnSfx { get; set; }

    /// <summary>What it sounds like otherwise: its calls, a loop round it and the sounds of its clips. Omitted is silence
    /// (or a call wired in code, as the crow's is).</summary>
    public VoiceDefinition? Voice { get; set; }

    /// <summary>The music of this boss's fight, a track of <c>assets/sfx/music/tracks.json</c>, heard within its boss bar's
    /// range while it fights. Omitted is none; an unknown track warns and is none.</summary>
    public string? Music { get; set; }

    /// <summary>How strongly the entity's skin glows on its own where its mask says (eyes, cracks, crystals): a
    /// strength above 0, at most <c>BlockEmissive.MaxStrength</c>. The mask is required (a mob never glows
    /// whole): <c>assets/textures/entities_emissive/&lt;model file name&gt;.png</c>, the skin's size, red channel.</summary>
    public float? Emissive { get; set; }

    /// <summary>
    /// Blockbench project to render the entity from, relative to the working directory.
    /// Omitted means <c>assets/models/entity/&lt;name&gt;.bbmodel</c>. The project's own
    /// <c>textures</c> entry supplies the skin, resolved next to the model file.
    /// </summary>
    public string? Model { get; set; }

    /// <summary>
    /// Blockbench projects to render the entity from, relative to the working directory, one per
    /// size class or look; each supplies its own skin like <see cref="Model"/>. When present the
    /// list is non-empty and <see cref="Model"/> must be omitted; the first entry is the model.
    /// </summary>
    public string[]? Variants { get; set; }

    /// <summary>
    /// An item every spawn holds in one hand (the skeleton warrior's copper dagger), drawn from its own
    /// sprite at that hand by the entity, shadow and dev-studio passes. Omitted holds nothing.
    /// </summary>
    public HeldDefinition? Held { get; set; }

    /// <summary>A second item every spawn holds, in its other hand (the goblin chieftain's shield), the same shape as
    /// <see cref="Held"/>. Omitted holds nothing there.</summary>
    public HeldDefinition? Offhand { get; set; }

    /// <summary>How much larger than its model the body is drawn and collides (a goblin chieftain's bulk), above 0.
    /// Omitted is 1.</summary>
    public float? Scale { get; set; }

    /// <summary>The factor on every blow the entity deals (a chieftain hits harder than its goblins), above 0. Omitted
    /// is 1.</summary>
    public float? Damage { get; set; }

    /// <summary>The regional danger tier (0..3, <see cref="Entities.RegionDanger"/>) the kind's own numbers are made for: a
    /// native of a dangerous biome (the jungle's 2, the charred land's 3) is scaled only past it, so its home biome does
    /// not raise it twice. Omitted is 0.</summary>
    public int? HomeTier { get; set; }

    /// <summary>Whether a plain arrow (a bow's shot with no effect of its own) glances off this entity unhurt (a body of
    /// stone). Omitted is false.</summary>
    public bool ArrowProof { get; set; }

    /// <summary>Whether a spell of an effect in <see cref="Immune"/> does this entity no damage either, not only no effect
    /// (fire on stone). Omitted is false: the spell's blow still lands.</summary>
    public bool EffectProof { get; set; }

    /// <summary>What tames the kind: <c>{"items", "chance"}</c>, <c>items</c> an item name, an item tag as
    /// <c>"#tag"</c>, or a list of either (<see cref="Entities.EntityType.Tame"/>).</summary>
    public TameDefinition? Tame { get; set; }

    /// <summary>How the kind carries a rider (<see cref="Entities.EntityType.Mount"/>).</summary>
    public MountDefinition? Mount { get; set; }

    /// <summary>What the kind gives when it is milked (<see cref="Entities.EntityType.Milk"/>).</summary>
    public MilkDefinition? Milk { get; set; }

    /// <summary>The <c>milk</c> object: the cold molten material it gives, how much one animal holds, how many seconds an
    /// empty one takes to fill, how fast it runs and where the teats are (model units, 16 a block).</summary>
    public sealed class MilkDefinition
    {
        public string? Liquid { get; set; }
        public int? CapacityMl { get; set; }
        public float? RefillSeconds { get; set; }
        public float? FlowMlPerSecond { get; set; }
        public float[]? Udder { get; set; }
    }

    public sealed class TameDefinition
    {
        public JsonElement? Items { get; set; }
        public float? Chance { get; set; }

        /// <summary>A tamed one is an unkillable companion that fetches drops for its owner
        /// (<see cref="Entities.Taming.TameSpec.Companion"/>).</summary>
        public bool? Companion { get; set; }

        /// <summary>A wild one comes for its food on the ground (<see cref="Entities.Taming.TameSpec.EatsOffGround"/>).</summary>
        public bool? EatsOffGround { get; set; }

        /// <summary>It eats from nobody's hand until it has worn itself out
        /// (<see cref="Entities.Taming.TameSpec.OnlyWornOut"/>).</summary>
        public bool? OnlyWornOut { get; set; }
    }

    public sealed class MountDefinition
    {
        /// <summary><c>ground</c> or <c>flying</c>.</summary>
        public string? Kind { get; set; }

        /// <summary>The top of the saddle in the unanimated model, in model units (16 a block): a mount of one seat.</summary>
        public float[]? Seat { get; set; }

        /// <summary>The saddle's top at each seat, front (the steering seat) first, in place of <see cref="Seat"/>.</summary>
        public float[][]? Seats { get; set; }

        public float? Speed { get; set; }

        /// <summary>A walker's pace without a sprint; absent, it walks at <see cref="Speed"/> and never sprints.</summary>
        public float? Walk { get; set; }

        public StaminaDefinition? Stamina { get; set; }
        public float? Jump { get; set; }
        public float? Climb { get; set; }
        public float? StepUp { get; set; }
        public float? Swim { get; set; }
        public float? Ceiling { get; set; }

        /// <summary>A flyer that glides nose first turns at most this many degrees a second and never lands.</summary>
        public float? Turn { get; set; }

        /// <summary>Whether a flyer's ceiling ends over the clouds.</summary>
        public bool? OpenSky { get; set; }

        /// <summary><c>astride</c> (a ground mount's default), <c>leaning</c> (a flyer's) or <c>flat</c>.</summary>
        public string? Pose { get; set; }

        /// <summary>How much further back and higher the shoulder camera stands, in blocks: two numbers.</summary>
        public float[]? View { get; set; }

        /// <summary>The chests it can be given to carry; absent, it carries none.</summary>
        public MountChestDefinition? Chests { get; set; }
    }

    /// <summary>A mount's <c>chests</c> object (<see cref="Entities.Taming.MountChestSpec"/>).</summary>
    public sealed class MountChestDefinition
    {
        /// <summary>The chest block put on it (<c>block/wooden_chest</c>), given back when it is taken off.</summary>
        public string? Item { get; set; }

        /// <summary>How many slots they hold between them.</summary>
        public int? Slots { get; set; }

        /// <summary>The middle of the chest on its right side and its size, each three numbers in model units; the other hangs
        /// opposite.</summary>
        public float[]? At { get; set; }
        public float[]? Size { get; set; }
    }

    /// <summary>A mount's <c>stamina</c> object (<see cref="Entities.Taming.MountStaminaSpec"/>).</summary>
    public sealed class StaminaDefinition
    {
        public float? Max { get; set; }
        public float? Sprint { get; set; }
        public float? Jump { get; set; }
        public float? Climb { get; set; }
        public float? Regen { get; set; }
        public float? AirRegen { get; set; }
    }

    /// <summary>The <c>held</c> object: the item, the rig group whose hand holds it and how it sits there.</summary>
    public sealed class HeldDefinition
    {
        /// <summary>A pure item's file name (required).</summary>
        public string? Item { get; set; }

        /// <summary>The model group holding it (required, in every variant): the item rides the bottom of
        /// that group's lowest cube (<c>EntityAnimator.HandAnchor</c>).</summary>
        public string? Part { get; set; }

        /// <summary>The item's transform in that hand's space, the same shape and composition as an item
        /// file's <c>display</c> (rotation [pitch, yaw, roll] degrees, translation in blocks, scale of the
        /// one-block sprite); omitted takes the same defaults.</summary>
        public ItemDefinition.DisplayDefinition? Display { get; set; }
    }
}
