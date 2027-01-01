using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Loads <c>data/entities</c> into <see cref="VoxelEngine.Entities.EntityRegistry"/>, resolving each entity's loot table and parsing its Blockbench model once.</summary>
internal static class EntityLoader
{
    /// <summary>
    /// Parses <c>data/entities</c> into <see cref="EntityType"/>s: display name, health and the
    /// loot table rolled on death, resolved against the already-compiled tables. The model is
    /// checked and parsed here (<see cref="EntityType.Model"/>) so a missing or malformed
    /// Blockbench project fails at startup naming the file.
    /// </summary>
    internal static void LoadEntities(string assetsRoot)
    {
        var types = new Dictionary<string, EntityType>(StringComparer.Ordinal);
        foreach (var (name, path) in ContentFiles.JsonFilesIn(Path.Combine(assetsRoot, "data", "entities")))
        {
            var definition = ContentFiles.ReadJson<EntityDefinition>(path);

            // No hp is no health pool (MaxHealth 0), which a mob refuses; an authored hp is 1+.
            var hp = definition.Hp ?? 0;
            if (definition.Hp is < 1)
                throw new InvalidOperationException($"Entity '{path}' has hp {hp}; expected 1 or more.");

            LootTable? loot = null;
            if (definition.Loot is { Length: > 0 } lootName && lootName != "none")
            {
                loot = ContentRegistry.LootTables.GetValueOrDefault(lootName)
                    ?? throw new InvalidOperationException(
                        $"Entity '{path}' names loot table '{lootName}', which does not exist.");
            }

            var blood = ParseBlood(definition.Blood, path);
            var bloodSize = ParseBloodSize(definition.Blood, path);
            var immune = (definition.Immune ?? []).Select(effect => effect.Trim()).ToHashSet(StringComparer.Ordinal);
            // What stands fire can never be set burning either
            if (definition.FireProof) immune.Add(RegionDanger.BurningEffect);
            var weakTo = (definition.WeakTo ?? []).Select(effect => effect.Trim()).ToHashSet(StringComparer.Ordinal);
            var attitude = ParseAttitude(definition.Attitude, path);
            if (definition.Ambient && loot != null)
                throw new InvalidOperationException($"Entity '{path}' is ambient but names loot table '{definition.Loot}'; an ambient kind drops nothing.");

            if (definition.Variants != null)
            {
                types[name] = LoadVariants(name, path, definition, hp, loot, blood, bloodSize, immune, weakTo, attitude);
                continue;
            }

            var model = definition.Model is { Length: > 0 } authored
                ? authored
                : Path.Combine(assetsRoot, "models", "entity", name + ".bbmodel");
            if (!File.Exists(model))
                throw new InvalidOperationException($"Entity '{path}' names model '{model}', which does not exist.");
            // Parsed once here, GL-free, so the entity, the renderer and the debugger share one
            // parse; the loader's own errors already name the model file.
            var parsed = BbmodelLoader.Load(model, Array.Empty<string>());
            var held = ParseHeldItems(definition, path, [parsed]);
            var (emissive, emissiveMask) = ParseEmissive(definition.Emissive, assetsRoot, model, parsed, path);
            var guard = ParseGuard(definition.Guard, path, parsed);

            types[name] = new EntityType
            {
                Name = name,
                DisplayName = definition.Name ?? name,
                Description = definition.Description,
                Lore = definition.Lore,
                MaxHealth = hp,
                LootTable = loot,
                Attitude = attitude,
                BloodColor = blood,
                BloodSizeScale = bloodSize,
                Immune = immune,
                WeakTo = weakTo,
                ToolDamage = ParseToolDamage(definition.ToolDamage, path),
                ToolSfx = ResolveOptionalSfx(path, "toolSfx", definition.ToolSfx),
                FireProof = definition.FireProof,
                LavaProof = definition.LavaProof || definition.FireProof,
                ThornProof = definition.ThornProof,
                MireProof = definition.MireProof || definition.Ambient || definition.Fixture,
                Ambient = definition.Ambient,
                Fixture = definition.Fixture,
                IsPlatform = definition.Platform,
                IsMiniboss = definition.Miniboss,
                IsDinosaur = definition.Dinosaur,
                HitSfx = ResolveSfx(path, "hitSfx", definition.HitSfx, SfxLibrary.MobHitGroup),
                DeathSfx = ResolveSfx(path, "deathSfx", definition.DeathSfx, SfxLibrary.MobDeathGroup),
                LandedOnSfx = ResolveOptionalSfx(path, "landedOnSfx", definition.LandedOnSfx),
                Voice = VoiceParser.Parse(definition.Voice, parsed.Animations, path),
                Music = ResolveMusic(path, definition.Music),
                ModelPath = model,
                Model = parsed,
                Emissive = emissive,
                EmissiveMaskPath = emissiveMask,
                Held = held,
                Scale = PositiveOrOne(definition.Scale, "scale", path),
                DamageFactor = PositiveOrOne(definition.Damage, "damage", path),
                HomeTier = ParseHomeTier(definition.HomeTier, path),
                ArrowProof = definition.ArrowProof,
                EffectProof = definition.EffectProof,
                Guard = guard,
                Foliage = ParseFoliage(definition.Foliage, path, parsed),
                Tame = TamingParser.ParseTame(definition.Tame, path),
                Milk = MilkParser.Parse(definition.Milk, path),
                Mount = TamingParser.ParseMount(definition.Mount, path),
            };
        }

        EntityRegistry.Publish(types);
    }

    /// <summary>An entity's <c>guard</c> as its tuning, or null when it names none. An unknown name, or a model without
    /// the <c>guard</c> and <c>guard_break</c> clips the guard plays, refuses the entity.</summary>
    internal static Entities.Guarding.GuardTuning? ParseGuard(string? guard, string path, BbmodelData model)
    {
        if (string.IsNullOrWhiteSpace(guard)) return null;
        if (!MobConfig.GuardTunings.TryGetValue(guard.Trim(), out var tuning))
            throw new InvalidOperationException(
                $"Entity '{path}' has guard '{guard}'; expected one of {string.Join(", ", MobConfig.GuardTunings.Keys)}.");
        foreach (var clip in new[] { RiggedMob.GuardClip, RiggedMob.GuardBreakClip })
            if (!model.Animations.Exists(a => string.Equals(a.Name, clip, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Entity '{path}' guards but its model has no '{clip}' clip.");
        return tuning;
    }

    /// <summary>
    /// An entity's <c>emissive</c> strength (0 when omitted) and its mask,
    /// <c>textures/entities_emissive/&lt;model file name&gt;.png</c>, which must exist and match the skin's size:
    /// a mob never glows whole, and a mask laid out unlike the skin would light the wrong texels.
    /// </summary>
    internal static (float Strength, string? MaskPath) ParseEmissive(float? value, string assetsRoot, string model,
        BbmodelData parsed, string path)
    {
        if (value is not { } authored) return (0f, null);
        var strength = BlockSchemaParser.ParseEmissiveStrength(authored, path);
        var mask = Path.Combine(assetsRoot, "textures", "entities_emissive", Path.GetFileNameWithoutExtension(model) + ".png");
        if (!File.Exists(mask))
            throw new InvalidOperationException($"Entity '{path}' glows but has no emissive mask '{mask}'.");
        using var stream = File.OpenRead(mask);
        var info = StbImageSharp.ImageInfo.FromStream(stream)
            ?? throw new InvalidOperationException($"Entity '{path}' has an emissive mask '{mask}' that is not an image.");
        if (info.Width != parsed.TextureWidth || info.Height != parsed.TextureHeight)
            throw new InvalidOperationException(
                $"Entity '{path}' has an emissive mask of {info.Width}x{info.Height}; its skin is {parsed.TextureWidth}x{parsed.TextureHeight}.");
        return (strength, mask);
    }

    // An entity's toolDamage, every factor a finite number above 0; the tags are checked with the effects
    private static Dictionary<string, float> ParseToolDamage(Dictionary<string, float>? authored, string path)
    {
        var factors = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var (tag, factor) in authored ?? [])
        {
            if (!float.IsFinite(factor) || factor <= 0f)
                throw new InvalidOperationException($"Entity '{path}' has toolDamage {factor} for '{tag}'; expected above 0.");
            factors[tag] = factor;
        }
        return factors;
    }

    /// <summary>Matches every entity's <c>immune</c> and <c>weakTo</c> names against the loaded status effects and its
    /// <c>toolDamage</c> tags against the loaded tags, so a typo fails content load naming the entity.</summary>
    internal static void ValidateImmunities()
    {
        foreach (var type in EntityRegistry.ByName.Values)
        {
            foreach (var effect in type.Immune)
                if (!StatusEffectRegistry.TryGet(effect, out _))
                    throw new InvalidOperationException(
                        $"Entity '{type.Name}' is immune to unknown status effect '{effect}'.");
            foreach (var effect in type.WeakTo)
                if (!StatusEffectRegistry.TryGet(effect, out _))
                    throw new InvalidOperationException(
                        $"Entity '{type.Name}' is weak to unknown status effect '{effect}'.");
            foreach (var tag in type.ToolDamage.Keys)
                if (!ContentRegistry.Tags.ContainsKey(tag))
                    throw new InvalidOperationException($"Entity '{type.Name}' has toolDamage for unknown item tag '{tag}'.");
        }
    }

    /// <summary>Matches every block's <c>hatch</c> entity against the loaded entities, so a typo fails content load naming
    /// the block.</summary>
    internal static void ValidateHatches()
    {
        foreach (var block in BlockType.ById)
            if (block?.Hatch is { } hatch && EntityRegistry.TryGet(hatch.Entity) == null)
                throw new InvalidOperationException($"Block '{block.Name}' hatches unknown entity '{hatch.Entity}'.");
    }

    /// <summary>An entity's <c>attitude</c>: omitted is hostile; anything but <c>"hostile"</c> or <c>"neutral"</c> is
    /// refused naming the file.</summary>
    internal static EntityAttitude ParseAttitude(string? attitude, string path) => attitude switch
    {
        null or "hostile" => EntityAttitude.Hostile,
        "neutral" => EntityAttitude.Neutral,
        _ => throw new InvalidOperationException(
            $"Entity '{path}' has attitude '{attitude}'; expected \"hostile\" or \"neutral\"."),
    };

    /// <summary>
    /// An entity's <c>blood.size</c>: the multiplier on each droplet's size, 1 when omitted (or when the blood is
    /// <c>"none"</c>, or a bare color isn't an object). Zero or negative is refused naming the file.
    /// </summary>
    internal static float ParseBloodSize(JsonElement? blood, string path)
    {
        if (blood is not { ValueKind: JsonValueKind.Object } element || !element.TryGetProperty("size", out var size))
            return 1f;
        if (size.ValueKind != JsonValueKind.Number || !size.TryGetSingle(out var scale) || !(scale > 0f))
            throw new InvalidOperationException($"Entity '{path}' has a blood.size that is not a positive number.");
        return scale;
    }

    /// <summary>
    /// An entity's <c>blood</c>: omitted is <see cref="EntityType.DefaultBloodColor"/>, <c>"none"</c> is null (no
    /// spray), an object's <c>color</c> is three integers in 0..255 read as sRGB.
    /// </summary>
    internal static Vector3? ParseBlood(JsonElement? blood, string path)
    {
        if (blood is not { } element) return EntityType.DefaultBloodColor;
        if (element.ValueKind == JsonValueKind.String && element.GetString() == "none") return null;
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("color", out var color)
            || color.ValueKind != JsonValueKind.Array || color.GetArrayLength() != 3)
            throw new InvalidOperationException(
                $"Entity '{path}' has a blood that is neither \"none\" nor {{\"color\": [r, g, b]}}.");
        var channels = new float[3];
        var i = 0;
        foreach (var channel in color.EnumerateArray())
        {
            if (channel.ValueKind != JsonValueKind.Number || !channel.TryGetInt32(out var value) || value is < 0 or > 255)
                throw new InvalidOperationException($"Entity '{path}' has a blood.color that is not three integers in 0..255.");
            channels[i++] = value / 255f;
        }
        return new Vector3(channels[0], channels[1], channels[2]);
    }

    /// <summary>An entity's <c>foliage</c>, or null when it names none. A paint that is not three integers in 1..255, or a
    /// group the model does not have, refuses the entity.</summary>
    internal static FoliagePaint? ParseFoliage(FoliageDefinition? foliage, string path, BbmodelData model)
    {
        if (foliage == null) return null;
        if (foliage.Paint is not { Length: 3 } paint || paint.Any(channel => channel is < 1 or > 255))
            throw new InvalidOperationException($"Entity '{path}' has a foliage.paint that is not three integers in 1..255.");
        if (foliage.Parts is not { Length: > 0 } parts)
            throw new InvalidOperationException($"Entity '{path}' has a foliage without parts.");
        foreach (var part in parts)
            if (!model.Parts.ContainsKey(part))
                throw new InvalidOperationException($"Entity '{path}' has foliage on '{part}', which is no group of its model.");
        return new FoliagePaint(new Vector3(paint[0], paint[1], paint[2]) / 255f, parts.ToHashSet(StringComparer.Ordinal));
    }

    /// <summary>
    /// An entity authored as a list of <c>variants</c>: every project must exist and carry a skin,
    /// and the first one is the kind's <see cref="EntityType.Model"/>.
    /// </summary>
    private static EntityType LoadVariants(string name, string path, EntityDefinition definition, int hp, LootTable? loot,
        Vector3? blood, float bloodSize, IReadOnlySet<string> immune, IReadOnlySet<string> weakTo, EntityAttitude attitude)
    {
        var variants = definition.Variants!;
        if (variants.Length == 0)
            throw new InvalidOperationException($"Entity '{path}' has an empty variants list.");
        if (definition.Model is { Length: > 0 })
            throw new InvalidOperationException($"Entity '{path}' sets both model and variants; use one.");
        if (definition.Emissive != null)
            throw new InvalidOperationException($"Entity '{path}' sets emissive on variants, whose skins have no masks.");
        if (definition.Foliage != null)
            throw new InvalidOperationException($"Entity '{path}' sets foliage on variants, which are painted apart.");

        var parsed = new BbmodelData[variants.Length];
        for (var i = 0; i < variants.Length; i++)
        {
            var variant = variants[i];
            if (string.IsNullOrEmpty(variant) || !File.Exists(variant))
                throw new InvalidOperationException($"Entity '{path}' names variant '{variant}', which does not exist.");
            parsed[i] = BbmodelLoader.Load(variant, Array.Empty<string>());
            EntityModel.RequireTexture(parsed[i], variant);
        }
        var held = ParseHeldItems(definition, path, parsed);

        return new EntityType
        {
            Name = name,
            DisplayName = definition.Name ?? name,
            Description = definition.Description,
            Lore = definition.Lore,
            MaxHealth = hp,
            LootTable = loot,
            Attitude = attitude,
            BloodColor = blood,
            BloodSizeScale = bloodSize,
            Immune = immune,
            WeakTo = weakTo,
            ToolDamage = ParseToolDamage(definition.ToolDamage, path),
            ToolSfx = ResolveOptionalSfx(path, "toolSfx", definition.ToolSfx),
            FireProof = definition.FireProof,
            LavaProof = definition.LavaProof || definition.FireProof,
            ThornProof = definition.ThornProof,
            MireProof = definition.MireProof || definition.Ambient || definition.Fixture,
            Ambient = definition.Ambient,
            Fixture = definition.Fixture,
            IsPlatform = definition.Platform,
            IsMiniboss = definition.Miniboss,
            IsDinosaur = definition.Dinosaur,
            HitSfx = ResolveSfx(path, "hitSfx", definition.HitSfx, SfxLibrary.MobHitGroup),
            DeathSfx = ResolveSfx(path, "deathSfx", definition.DeathSfx, SfxLibrary.MobDeathGroup),
            LandedOnSfx = ResolveOptionalSfx(path, "landedOnSfx", definition.LandedOnSfx),
            Voice = VoiceParser.Parse(definition.Voice, parsed[0].Animations, path),
            Music = ResolveMusic(path, definition.Music),
            ModelPath = variants[0],
            Model = parsed[0],
            VariantPaths = variants,
            Variants = parsed,
            Held = held,
            Scale = PositiveOrOne(definition.Scale, "scale", path),
            DamageFactor = PositiveOrOne(definition.Damage, "damage", path),
            HomeTier = ParseHomeTier(definition.HomeTier, path),
            ArrowProof = definition.ArrowProof,
            EffectProof = definition.EffectProof,
            Tame = TamingParser.ParseTame(definition.Tame, path),
            Milk = MilkParser.Parse(definition.Milk, path),
            Mount = TamingParser.ParseMount(definition.Mount, path),
        };
    }

    /// <summary>An entity's <c>held</c> and <c>offhand</c> items, in that order (either may be omitted).</summary>
    private static IReadOnlyList<EntityHeldItem> ParseHeldItems(EntityDefinition definition, string path,
        IReadOnlyList<BbmodelData> models)
    {
        var items = new List<EntityHeldItem>(2);
        if (ParseHeld(definition.Held, path, models) is { } main) items.Add(main);
        if (ParseHeld(definition.Offhand, path, models) is { } off) items.Add(off);
        return items;
    }

    // A size or damage factor: omitted is 1, anything else must be above 0
    // A kind's homeTier: 0 when omitted, else one of the regional danger ladder's tiers
    private static int ParseHomeTier(int? tier, string path) =>
        tier switch
        {
            null => 0,
            >= 0 and <= RegionDanger.MaxTier => tier.Value,
            _ => throw new InvalidOperationException($"Entity '{path}' has homeTier {tier}; expected 0..{RegionDanger.MaxTier}."),
        };

    private static float PositiveOrOne(float? value, string field, string path) =>
        value switch
        {
            null => 1f,
            > 0f => value.Value,
            _ => throw new InvalidOperationException($"Entity '{path}' has {field} {value}; expected above 0."),
        };

    /// <summary>
    /// One held item: a registered pure item (items load before entities) in a hand that every one of the entity's
    /// models has, posed by the same <c>display</c> shape and parser as an item file. Null when omitted.
    /// </summary>
    private static EntityHeldItem? ParseHeld(EntityDefinition.HeldDefinition? held,
        string path, IReadOnlyList<BbmodelData> models)
    {
        if (held == null) return null;

        if (string.IsNullOrEmpty(held.Item) || !ContentRegistry.ItemIds.TryGetValue(held.Item, out var id)
            || !ItemRegistry.IsItem(id))
            throw new InvalidOperationException($"Entity '{path}' holds '{held.Item}', which is not a registered item.");
        if (string.IsNullOrEmpty(held.Part))
            throw new InvalidOperationException($"Entity '{path}' has a held item without a part.");
        foreach (var model in models)
            if (!model.Parts.ContainsKey(held.Part))
                throw new InvalidOperationException(
                    $"Entity '{path}' holds an item in part '{held.Part}', which its model does not have.");

        // A blade turns about its grip and its display translation places the grip, as in a player's hand
        var sprite = ItemRegistry.TryGet(id)?.Blade?.SpriteSpace() ?? Matrix4x4.Identity;
        return new EntityHeldItem(id, held.Part, sprite * ItemLoader.ParseDisplay(held.Display, path).Matrix);
    }

    // An optional group of an entity (its landedOnSfx): unset is silence, unknown a warning and silence
    private static string? ResolveOptionalSfx(string path, string field, string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Entity '{path}' names {field} group '{name}', which has no .wav files under assets/sfx; it stays silent.");
        return null;
    }

    // An entity's hit or death group: unset is the shared default, "none" silence, unknown a warning and the default
    private static string? ResolveSfx(string path, string field, string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        if (name == "none") return null;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Entity '{path}' names {field} group '{name}', which has no .wav files under assets/sfx; using '{fallback}'.");
        return fallback;
    }

    private static string? ResolveMusic(string path, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || ContentRegistry.MusicTracks.ContainsKey(name)) return name;
        Log.Warn($"Entity '{path}' names music '{name}', which assets/sfx/music/tracks.json does not list; it fights in silence.");
        return null;
    }
}
