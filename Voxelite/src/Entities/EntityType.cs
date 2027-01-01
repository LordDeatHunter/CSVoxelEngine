using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.Entities;

/// <summary>
/// One entity kind loaded from <c>assets/data/entities/&lt;name&gt;.json</c>: its display name,
/// health pool, death loot and the Blockbench model it draws from. Unlike blocks and items these
/// are not numeric ids — the handful of live entity kinds are addressed by name through
/// <see cref="EntityRegistry"/>, so an entity never eats a chunk-storage id.
/// </summary>
public sealed class EntityType
{
    /// <summary>File name the definition was loaded from, without extension.</summary>
    public required string Name { get; init; }

    /// <summary>Display name for logs and future UI.</summary>
    public required string DisplayName { get; init; }

    /// <summary>What the kind is and does, on its Field Guide page (the entity file's <c>description</c>); null for one the
    /// guide never lists.</summary>
    public string? Description { get; init; }

    /// <summary>The Codex Arcana's deeper text about the kind (the entity file's <c>lore</c>); null for most.</summary>
    public string? Lore { get; init; }

    /// <summary>Starting (and maximum) health of one spawn; 0 means the kind has no health pool
    /// (it cannot back a <see cref="Mob"/>).</summary>
    public required int MaxHealth { get; init; }

    /// <summary>Table rolled on death; null drops nothing.</summary>
    public LootTable? LootTable { get; init; }

    /// <summary>How this kind treats a player (the entity file's <c>attitude</c>, hostile when omitted).</summary>
    public EntityAttitude Attitude { get; init; }

    /// <summary>The flat sRGB color (0..1) a hit sprays off this kind (the entity file's
    /// <c>blood</c>); null sprays nothing.</summary>
    public Vector3? BloodColor { get; init; } = DefaultBloodColor;

    /// <summary>Red blood: what an entity file that omits <c>blood</c> sprays.</summary>
    public static readonly Vector3 DefaultBloodColor = new(0.6f, 0.04f, 0.04f);

    /// <summary>Multiplier on the size of each droplet a hit sprays (the entity file's <c>blood.size</c>); 1 when
    /// omitted, so a chunkier spray is authored in data rather than by kind.</summary>
    public float BloodSizeScale { get; init; } = 1f;

    /// <summary>Status effect names this kind is immune to (the entity file's <c>immune</c>); empty by default.</summary>
    public IReadOnlySet<string> Immune { get; init; } = new HashSet<string>();

    /// <summary>Status effect names this kind is weak to (the entity file's <c>weakTo</c>): their damage ticks bite
    /// <see cref="MobConfig.WeaknessDamageFactor"/> times as hard, and a kind weak to <c>soaked</c> is hurt by water itself
    /// (<see cref="Hazards.MobWater"/>). Empty by default.</summary>
    public IReadOnlySet<string> WeakTo { get; init; } = new HashSet<string>();

    /// <summary>Item tag to the factor on a blow with an item of it (the entity file's <c>toolDamage</c>); empty by
    /// default.</summary>
    public IReadOnlyDictionary<string, float> ToolDamage { get; init; } = new Dictionary<string, float>();

    /// <summary>Sound group of a blow from a favored tool (the entity file's <c>toolSfx</c>), null for none.</summary>
    public string? ToolSfx { get; init; }

    /// <summary>The factor on a blow struck with <paramref name="held"/>: the largest of <see cref="ToolDamage"/>'s whose
    /// tag holds it, 1 when none does (or nothing is held).</summary>
    public float ToolFactor(Item? held)
    {
        if (held == null) return 1f;
        float? best = null;
        foreach (var (tag, factor) in ToolDamage)
            if (ContentRegistry.IsInTag(tag, held.Id))
                best = MathF.Max(best ?? factor, factor);
        return best ?? 1f;
    }

    /// <summary>Whether fire does nothing at all to this kind (the entity file's <c>fireProof</c>, <see cref="Mob.IsFireProof"/>);
    /// it is then immune to <c>burning</c> and <see cref="LavaProof"/> too. False by default.</summary>
    public bool FireProof { get; init; }

    /// <summary>Whether lava never burns this kind (the entity file's <c>lavaProof</c> or <c>fireProof</c>); false by
    /// default.</summary>
    public bool LavaProof { get; init; }

    /// <summary>Whether blocks that prick mobs (thorns) spare this kind (the entity file's <c>thornProof</c>); false by
    /// default.</summary>
    public bool ThornProof { get; init; }

    /// <summary>Whether quicksand and deep mud (<see cref="Mires.MireRules"/>) carry this entity like any ground. False by
    /// default.</summary>
    public bool MireProof { get; init; }

    /// <summary>Whether the kind is pure ambience (the entity file's <c>ambient</c>): <see cref="Mob.IsAmbient"/>.
    /// False by default.</summary>
    public bool Ambient { get; init; }

    /// <summary>Whether the kind is a thing rather than a creature (the entity file's <c>fixture</c>):
    /// <see cref="Mob.IsFixture"/>. False by default.</summary>
    public bool Fixture { get; init; }

    /// <summary>The leaves on its skin, drawn in the foliage tint of where it stands (the entity file's
    /// <c>foliage</c>), or null for a kind without any.</summary>
    public FoliagePaint? Foliage { get; init; }

    /// <summary>The guard tuning this kind raises (the entity file's <c>guard</c>), or null for a kind that never blocks.</summary>
    public Guarding.GuardTuning? Guard { get; init; }

    /// <summary>Whether a player can stand on top of this kind's body (the entity file's <c>platform</c>,
    /// <see cref="MobPlatforms"/>); false by default.</summary>
    public bool IsPlatform { get; init; }

    /// <summary>Whether the kind is a miniboss (the entity file's <c>miniboss</c>), whose natural spawns
    /// <see cref="MobCaps.AllowsMiniboss"/> gates; false by default.</summary>
    public bool IsMiniboss { get; init; }

    /// <summary>Whether the kind is a dinosaur (the entity file's <c>dinosaur</c>): its natural spawns are decided in
    /// <c>Simulation.Dinosaurs.DinosaurSpawns</c>; false by default.</summary>
    public bool IsDinosaur { get; init; }

    /// <summary>Sound group of a hit that lands on this kind without killing it (the entity file's <c>hitSfx</c>),
    /// null for silence.</summary>
    public string? HitSfx { get; init; }

    /// <summary>Sound group of the hit that kills this kind (the entity file's <c>deathSfx</c>), null for silence.</summary>
    public string? DeathSfx { get; init; }

    /// <summary>Sound group of a body landing on top of this platform kind (the entity file's <c>landedOnSfx</c>: a
    /// sky jellyfish's bell squishes), null for silence.</summary>
    public string? LandedOnSfx { get; init; }

    /// <summary>The kind's calls, its hum and the sounds of its clips (the entity file's <c>voice</c>), null for none.</summary>
    public Voices.EntityVoice? Voice { get; init; }

    /// <summary>The track of this boss's fight (the entity file's <c>music</c>), null for none.</summary>
    public string? Music { get; init; }

    /// <summary>Blockbench project that supplies the entity's mesh and skin.</summary>
    public required string ModelPath { get; init; }

    /// <summary>How strongly the skin glows where <see cref="EmissiveMaskPath"/> says; 0 for a mob that does not
    /// glow. The renderer registers the skin with <c>EmissiveTextures</c> when it uploads it.</summary>
    public float Emissive { get; init; }

    /// <summary>The skin's emissive mask (the skin's size, red channel), set exactly when <see cref="Emissive"/> is.</summary>
    public string? EmissiveMaskPath { get; init; }

    /// <summary>
    /// The parsed Blockbench project — parts, skin pixels and animation clips — shared by the
    /// entity, the renderer and the debugger. Parsed once at content load, GL-free.
    /// </summary>
    public required BbmodelData Model { get; init; }

    private IReadOnlyList<string>? _variantPaths;
    private IReadOnlyList<BbmodelData>? _variants;

    /// <summary>
    /// The Blockbench project of every variant (size class or look), index-parallel to
    /// <see cref="Variants"/>. A kind without authored variants has exactly one,
    /// <see cref="ModelPath"/>.
    /// </summary>
    public IReadOnlyList<string> VariantPaths
    {
        get => _variantPaths ??= [ModelPath];
        init => _variantPaths = value;
    }

    /// <summary>
    /// The parsed model of every variant. Never empty: <c>Variants[0]</c> is always
    /// <see cref="Model"/>, so a kind without authored variants has exactly that one.
    /// </summary>
    public IReadOnlyList<BbmodelData> Variants
    {
        get => _variants ??= [Model];
        init => _variants = value;
    }

    /// <summary>The items every spawn carries (the entity file's <c>held</c>, then its <c>offhand</c>); empty for none.</summary>
    public IReadOnlyList<EntityHeldItem> Held { get; init; } = [];

    /// <summary>How much larger than its model the kind's body is drawn and collides (the entity file's <c>scale</c>, a
    /// chieftain's bulk); 1 by default. A champion grows on top of it.</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>The factor on every blow the kind deals (the entity file's <c>damage</c>); 1 by default.</summary>
    public float DamageFactor { get; init; } = 1f;

    /// <summary>The regional danger tier the kind's numbers are made for (the entity file's <c>homeTier</c>): the ladder
    /// raises a natural spawn only by how far the spot's tier lies past it (<see cref="RegionDanger.TierFor"/>). 0 by
    /// default.</summary>
    public int HomeTier { get; init; }

    /// <summary>Whether a plain arrow glances off the kind unhurt (the entity file's <c>arrowProof</c>,
    /// <see cref="ThrownProjectile.IsPlainArrow"/>); false by default.</summary>
    public bool ArrowProof { get; init; }

    /// <summary>Whether a spell of an effect in <see cref="Immune"/> deals the kind no damage either (the entity file's
    /// <c>effectProof</c>, <see cref="Mob.ShrugsOff"/>); false by default.</summary>
    public bool EffectProof { get; init; }

    /// <summary>What tames the kind (the entity file's <c>tame</c>), or null for a kind never tamed.</summary>
    public Taming.TameSpec? Tame { get; init; }

    /// <summary>What the kind gives when it is milked (the entity file's <c>milk</c>), or null for a kind without.</summary>
    public Milking.MilkSpec? Milk { get; init; }

    /// <summary>How the kind carries a rider (the entity file's <c>mount</c>), or null for one nobody rides.</summary>
    public Taming.MountSpec? Mount { get; init; }
}

/// <summary>
/// Static registry of every <see cref="EntityType"/>, published once by
/// <see cref="ContentRegistry.Load"/> before the <see cref="World"/> (and any worker thread)
/// exists, then read-only. Gameplay asks for a kind by name rather than holding a definition.
/// </summary>
public static class EntityRegistry
{
    private static Dictionary<string, EntityType> _byName = new(StringComparer.Ordinal);

    /// <summary>Every registered entity kind by file name.</summary>
    public static IReadOnlyDictionary<string, EntityType> ByName => _byName;

    /// <summary>The kind registered under that file name, or null.</summary>
    public static EntityType? TryGet(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The kind registered under that file name; throws naming the missing content at
    /// startup instead of silently spawning nothing.</summary>
    public static EntityType Require(string name)
    {
        if (_byName.TryGetValue(name, out var type)) return type;
        throw new InvalidOperationException($"No entity named '{name}' is registered.");
    }

    internal static void Publish(Dictionary<string, EntityType> types) => _byName = types;

    internal static void Reset() => _byName = new Dictionary<string, EntityType>(StringComparer.Ordinal);
}
