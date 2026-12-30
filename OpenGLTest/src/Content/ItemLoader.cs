using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Particles;
using VoxelEngine.Player.Climate;
using VoxelEngine.Player.Look;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Content;

/// <summary>Loads <c>data/items</c> into <see cref="VoxelEngine.Items.ItemRegistry"/> (use action, tool, attack, fuel, crucible, spritesheet, held display, optional model), and once every block exists checks each declared use against the finished tables.</summary>
internal static class ItemLoader
{
    internal static void LoadItems(List<(string Name, string Path)> files)
    {
        var types = new Dictionary<ushort, Item>();
        foreach (var (name, path) in files)
        {
            var definition = ContentFiles.ReadJson<ItemDefinition>(path);
            if (string.IsNullOrWhiteSpace(definition.Texture))
                throw new InvalidOperationException($"Item '{path}' has no texture.");

            var use = definition.Use;
            var action = use?.Action switch
            {
                null => ItemUseAction.None,
                "pickup_fluid" => ItemUseAction.PickupFluid,
                "place_fluid" => ItemUseAction.PlaceFluid,
                "place_stack" => ItemUseAction.PlaceStack,
                "place_ingot" => ItemUseAction.PlaceIngot,
                "ignite_campfire" => ItemUseAction.IgniteCampfire,
                "heal" => ItemUseAction.Heal,
                "grow" => ItemUseAction.Grow,
                "plant_tree" => ItemUseAction.PlantTree,
                "codex" => ItemUseAction.Codex,
                "field_guide" => ItemUseAction.FieldGuide,
                "restore_mana" => ItemUseAction.RestoreMana,
                "drink" => ItemUseAction.Drink,
                "summon" => ItemUseAction.Summon,
                "place_entity" => ItemUseAction.PlaceEntity,
                "mark_place" => ItemUseAction.MarkPlace,
                "discover_waystone" => ItemUseAction.DiscoverWaystone,
                "configure_sides" => ItemUseAction.ConfigureSides,
                "filter_chests" => ItemUseAction.FilterChests,
                "till" => ItemUseAction.Till,
                "plant_crop" => ItemUseAction.PlantCrop,
                "tap_sap" => ItemUseAction.TapSap,
                "upgrade_chest" => ItemUseAction.UpgradeChest,
                _ => throw new InvalidOperationException(
                    $"Item '{path}' has unknown use.action '{use.Action}'; expected pickup_fluid, place_fluid, place_stack, place_ingot, ignite_campfire, heal, grow, plant_tree, codex, field_guide, restore_mana, drink, summon, place_entity, mark_place, discover_waystone, configure_sides, filter_chests, till, plant_crop, tap_sap or upgrade_chest."),
            };
            var restoresMana = ParseRestoresMana(definition, action, path);
            var heals = ParseHeals(definition, action, path);

            var durability = definition.Durability ?? 0;
            if (durability < 0 || durability > 1000)
                throw new InvalidOperationException(
                    $"Item '{path}' has durability {durability}; expected 0..1000.");
            var useDelay = definition.UseDelay ?? 0f;
            if (!float.IsFinite(useDelay) || useDelay < 0f || useDelay > 60f)
                throw new InvalidOperationException(
                    $"Item '{path}' has useDelay {definition.UseDelay}; expected 0..60 seconds.");
            var useSeconds = use?.Seconds ?? 0f;
            if (!float.IsFinite(useSeconds) || useSeconds < 0f || useSeconds > 10f)
                throw new InvalidOperationException(
                    $"Item '{path}' has use.seconds {use?.Seconds}; expected 0..10 seconds.");
            var usePose = use?.Pose?.Trim().ToLowerInvariant() switch
            {
                // A heal that takes time and names no pose is wound on like a bandage, a drink is drunk
                null or "" when useSeconds > 0f && action == ItemUseAction.Heal => UsePose.Wrap,
                null or "" when useSeconds > 0f && action is ItemUseAction.Drink or ItemUseAction.RestoreMana => UsePose.Drink,
                null or "" => UsePose.Raise,
                "raise" => UsePose.Raise,
                "bow" => UsePose.Bow,
                "eat" => UsePose.Eat,
                "wrap" => UsePose.Wrap,
                "drink" => UsePose.Drink,
                _ => throw new InvalidOperationException(
                    $"Item '{path}' has unknown use.pose '{use!.Pose}'; expected raise, bow, eat, wrap or drink."),
            };
            if (usePose == UsePose.Bow && useSeconds <= 0f)
                throw new InvalidOperationException($"Item '{path}' has use.pose bow but no use.seconds to draw over.");
            if (usePose == UsePose.Eat && useSeconds <= 0f)
                throw new InvalidOperationException($"Item '{path}' needs positive use.seconds for eating.");
            if (usePose == UsePose.Drink && useSeconds <= 0f)
                throw new InvalidOperationException($"Item '{path}' has use.pose drink but no use.seconds to drink over.");
            if (usePose == UsePose.Wrap && useSeconds <= 0f)
                throw new InvalidOperationException($"Item '{path}' has use.pose wrap but no use.seconds to wind over.");
            var chance = use?.Chance ?? 1f;
            if (!float.IsFinite(chance) || chance <= 0f || chance > 1f)
                throw new InvalidOperationException(
                    $"Item '{path}' has use.chance {use?.Chance}; expected 0..1 exclusive of 0.");

            // A fuel item is anything declaring how long one unit burns; a kiln reads nothing else
            var fuelSeconds = 0f;
            if (definition.Fuel is { } fuel)
            {
                fuelSeconds = fuel.BurnSeconds ?? 0f;
                if (!float.IsFinite(fuelSeconds) || fuelSeconds < 1f || fuelSeconds > 3600f)
                    throw new InvalidOperationException(
                        $"Item '{path}' has fuel.burnSeconds {fuel.BurnSeconds}; expected 1..3600 seconds.");
            }

            // A vessel whose contents ride on its stack; the capacity is what the melt gate reads
            var crucibleCapacity = 0;
            if (definition.Crucible is { } crucible)
            {
                crucibleCapacity = crucible.CapacityMl ?? 0;
                if (crucibleCapacity < 100 || crucibleCapacity > 10000)
                    throw new InvalidOperationException(
                        $"Item '{path}' has crucible.capacityMl {crucible.CapacityMl}; expected 100..10000 milliliters.");
            }

            var staff = ParseStaff(definition, path);
            var equip = ParseEquip(definition, staff != null, path);
            if (definition.ToolsTab != null && equip != null)
                throw new InvalidOperationException($"Item '{path}' sets toolsTab but is wearable; gear has a tab of its own.");
            var rarity = ParseRarity(definition.Rarity, path);

            var id = ContentRegistry.ItemIds[name];

            // A 3D model for station display; the sprite above stays the inventory icon
            if (!string.IsNullOrWhiteSpace(definition.Model))
            {
                try
                {
                    ContentRegistry.ItemModels[id] = ContentRegistry.ModelFiles!.Resolve(definition.Model);
                }
                catch (Exception e) when (e is not InvalidOperationException)
                {
                    throw new InvalidOperationException($"Item '{path}': {e.Message}", e);
                }
            }

            var heldModel = LoadHeldModel(definition.HeldModel, path);
            if (definition.SpriteInHand && heldModel == null)
                throw new InvalidOperationException($"Item '{path}' sets spriteInHand but has no heldModel.");
            if (definition.ModelOnlyInHand && (heldModel == null || definition.SpriteInHand))
                throw new InvalidOperationException(
                    $"Item '{path}' sets modelOnlyInHand, which needs a heldModel and no spriteInHand.");
            if (definition.ModelInHand && (string.IsNullOrWhiteSpace(definition.Model) || heldModel != null))
                throw new InvalidOperationException(
                    $"Item '{path}' sets modelInHand, which needs a model and no heldModel.");
            if (definition.HangsInHand && (definition.StandsAs == null || definition.ModelInHand || heldModel != null))
                throw new InvalidOperationException(
                    $"Item '{path}' sets hangsInHand, which needs a standsAs and neither modelInHand nor a heldModel.");

            var sheet = ParseSpritesheet(definition.Spritesheet, path);
            var display = ParseDisplay(definition.Display, path);

            var tool = definition.Tool;
            var power = tool?.Power ?? Mining.DefaultPower;
            if (!float.IsFinite(power) || power <= 0f)
                throw new InvalidOperationException(
                    $"Item '{path}' has tool.power {tool?.Power}; expected a positive number.");
            // Null when the tool declares no pace: punches and block hits then use their own defaults
            var hitDelay = tool?.HitDelayMs;
            if (hitDelay is { } ms && (!float.IsFinite(ms) || ms < 1f || ms > 60000f))
                throw new InvalidOperationException(
                    $"Item '{path}' has tool.hitDelayMs {tool?.HitDelayMs}; expected 1..60000 milliseconds.");
            var mineDelay = tool?.MineDelayMs;
            if (mineDelay is { } mineMs && (!float.IsFinite(mineMs) || mineMs < 1f || mineMs > 60000f))
                throw new InvalidOperationException(
                    $"Item '{path}' has tool.mineDelayMs {tool?.MineDelayMs}; expected 1..60000 milliseconds.");

            var attack = definition.Attack?.Trim().ToLowerInvariant() switch
            {
                null or "" or "punch" => AttackPattern.Punch,
                "slice" => AttackPattern.Slice,
                "sword" => AttackPattern.Sword,
                "scythe" => AttackPattern.Scythe,
                "whip" => AttackPattern.Whip,
                _ => throw new InvalidOperationException(
                    $"Item '{path}' has unknown attack '{definition.Attack}'; expected punch, slice, sword, scythe or whip."),
            };
            // Only a scythe's swing cuts a sweep; a scythe without one strikes and reaps nothing
            if (definition.Sweep != null && attack != AttackPattern.Scythe)
                throw new InvalidOperationException($"Item '{path}' has a sweep, which needs attack scythe.");
            if (definition.Slays && attack == AttackPattern.Punch)
                throw new InvalidOperationException($"Item '{path}' sets slays, which needs attack slice, sword, scythe or whip.");
            var trailColor = ParseTrail(definition.Trail, attack, path);
            var shrapnel = ParseShrapnel(definition.Shrapnel, attack, path);
            var onHit = ParseOnHit(definition.OnHit, attack, definition.Tool != null, path);

            var blockDamage = definition.BlockDamage ?? Mining.DefaultBlockDamage;
            if (!float.IsFinite(blockDamage) || blockDamage <= 0f || blockDamage > 1000f)
                throw new InvalidOperationException(
                    $"Item '{path}' has blockDamage {definition.BlockDamage}; expected a positive number up to 1000.");
            var whip = WhipParser.Parse(definition, attack, path);
            var entityDamage = whip?.Damage ?? definition.EntityDamage ?? Mining.DefaultEntityDamage;
            if (!float.IsFinite(entityDamage) || entityDamage < 0f || entityDamage > 1000f)
                throw new InvalidOperationException(
                    $"Item '{path}' has entityDamage {definition.EntityDamage}; expected 0..1000.");
            float? throwDamage = null;
            if (definition.ThrowDamage.HasValue)
            {
                throwDamage = definition.ThrowDamage.Value;
                if (!float.IsFinite(throwDamage.Value) || throwDamage.Value < 0f || throwDamage.Value > 1000f)
                    throw new InvalidOperationException(
                        $"Item '{path}' has throwDamage {definition.ThrowDamage}; expected 0..1000.");
            }

            if (definition.ShotOnly && throwDamage != null)
                throw new InvalidOperationException(
                    $"Item '{path}' is shotOnly but has a throwDamage; a bow sets its shot's damage.");

            var shotDamage = definition.ShotDamage ?? 0f;
            if (definition.ShotDamage.HasValue && !definition.ShotOnly)
                throw new InvalidOperationException($"Item '{path}' sets shotDamage but is not shotOnly.");
            if (!(shotDamage >= 0f && shotDamage <= 1000f))
                throw new InvalidOperationException($"Item '{path}' has shotDamage {definition.ShotDamage}; expected 0..1000.");

            // An item that flies is either thrown by hand or shot from a bow
            var flies = throwDamage != null || definition.ShotOnly;
            if (definition.ThrowAligned && !flies)
                throw new InvalidOperationException($"Item '{path}' sets throwAligned but has no throwDamage and is not shotOnly.");

            if (definition.ThrowSticks && !flies)
                throw new InvalidOperationException($"Item '{path}' sets throwSticks but has no throwDamage and is not shotOnly.");

            var throwChargeNeeded = definition.ThrowChargeNeeded ?? 0f;
            if (definition.ThrowChargeNeeded.HasValue && throwDamage == null)
                throw new InvalidOperationException($"Item '{path}' sets throwChargeNeeded but has no throwDamage.");
            if (!(throwChargeNeeded >= 0f && throwChargeNeeded <= 1f))
                throw new InvalidOperationException(
                    $"Item '{path}' has throwChargeNeeded {definition.ThrowChargeNeeded}; expected 0..1.");

            var (emissive, emissiveMask) = ParseEmissive(definition, path);
            var throwSpeedScale = definition.ThrowSpeedScale ?? 1f;
            if (definition.ThrowSpeedScale.HasValue && throwDamage == null)
                throw new InvalidOperationException($"Item '{path}' sets throwSpeedScale but has no throwDamage.");
            if (!(throwSpeedScale > 0f))
                throw new InvalidOperationException(
                    $"Item '{path}' has throwSpeedScale {definition.ThrowSpeedScale}; expected above 0.");

            if (definition.ThrowBlock != null && throwDamage == null)
                throw new InvalidOperationException($"Item '{path}' sets throwBlock but has no throwDamage.");
            if (definition.ThrowSize.HasValue && definition.ThrowBlock == null)
                throw new InvalidOperationException($"Item '{path}' sets throwSize but has no throwBlock.");
            if (definition.ThrowSize is { } throwSize && !(throwSize >= 0.1f && throwSize <= 4f))
                throw new InvalidOperationException($"Item '{path}' has throwSize {throwSize}; expected 0.1..4.");

            var twoHanded = ParseHands(definition.Hands, path);
            var guard = ParseGuard(definition.Guard, path);
            var heavy = ParseHeavy(definition.Heavy, attack, path);
            var swingSeconds = ParseSwingSeconds(definition.SwingSeconds, attack, path);
            var reach = ParseReach(definition.Reach, attack, path);
            var sweep = ParseSweep(definition.Sweep, path);
            var bow = BowParser.Parse(definition.Bow, usePose, definition.Texture, path);
            var blade = BladeParser.Parse(definition.Blade, definition.Texture, path);
            var rod = RodParser.Parse(definition.Rod, heldModel, path);

            VesselLinkResolver.Note(id, definition, path);
            var spec = new ItemFactory.ItemSpec(
                id, definition.Name ?? name, definition.Texture,
                action,
                ResolveUseTarget(use?.Result, "use.result", path),
                ResolveUseTarget(use?.Fluid, "use.fluid", path),
                ResolveUseTarget(use?.Block, "use.block", path),
                chance, durability, useDelay,
                sheet.Cols, sheet.Rows, sheet.Frames, sheet.Mode, sheet.Fps,
                display.Rotation, display.Translation, display.Scale,
                tool != null, power, hitDelay, attack, blockDamage, entityDamage, throwDamage, name,
                FuelSeconds: fuelSeconds,
                CrucibleCapacityMl: crucibleCapacity,
                UseSeconds: useSeconds,
                TreeName: use?.Tree,
                EntityName: use?.Entity,
                TrailColor: trailColor,
                ThrowAligned: definition.ThrowAligned,
                ThrowBlockId: ResolveUseTarget(definition.ThrowBlock, "throwBlock", path),
                ThrowSize: definition.ThrowSize,
                ThrowModel: ThrowModelParser.Parse(definition, path),
                IngotBlockId: ResolveUseTarget(use?.Ingot, "use.ingot", path),
                UsePose: usePose,
                UseSfx: ResolveUseSfx(path, use?.Sfx, action),
                InsertSfx: ResolveInsertSfx(path, definition.InsertSfx),
                StaffSlots: staff?.Slots ?? 0,
                StaffTier: staff?.Tier ?? 0,
                StaffStages: staff?.Stages ?? 1,
                StaffReagents: staff?.Reagents ?? 0,
                StaffTags: staff?.Tags,
                StaffArcana: StaffArcanaParser.Parse(definition.Staff?.Arcana, path),
                RestoresMana: restoresMana,
                Drink: DrinkParser.Parse(definition, action, path),
                Sip: DrinkParser.ParseSip(definition, action, path),
                Heals: heals,
                Rarity: rarity,
                Equip: equip,
                Shrapnel: shrapnel,
                OnHit: onHit,
                HitSwarm: SwarmCallParser.ParseHit(definition.HitSwarm, attack, path),
                HeldModel: heldModel,
                SpriteInHand: definition.SpriteInHand,
                ModelOnlyInHand: definition.ModelOnlyInHand,
                ModelInHand: definition.ModelInHand,
                HangsInHand: definition.HangsInHand,
                // A bucket turns into its empty self, which only an item with an instance can
                Single: definition.Single || definition.Holds != null,
                Rail: ParseRail(definition.Rail, path),
                Wire: WireParser.Parse(definition.Wire, path),
                CutsWire: definition.CutsWire,
                ThrowChargeNeeded: throwChargeNeeded,
                ThrowSticks: definition.ThrowSticks,
                ShotOnly: definition.ShotOnly,
                ShotDamage: shotDamage,
                ThrowSpeedScale: throwSpeedScale,
                ThrowBolt: ThrowBoltParser.Parse(definition, path),
                Explosive: ExplosiveParser.ParseItem(definition, path),
                Emissive: emissive,
                EmissiveMaskPath: emissiveMask,
                FlightTrail: ParseFlightTrail(definition.FlightTrail, path),
                MissileEffect: definition.MissileEffect?.Trim(),
                TwoHanded: twoHanded,
                Guard: guard,
                Heavy: heavy,
                SwingSeconds: swingSeconds,
                Reach: reach,
                Sweep: sweep,
                Bow: bow,
                Blade: blade,
                Rod: rod,
                Bait: RodParser.ParseBait(definition.Bait, path),
                MineDelayMs: mineDelay,
                Description: definition.Description,
                Lore: definition.Lore,
                InGuide: definition.Guide ?? true,
                Place: ParsePlace(use, action, path),
                UpgradesFrom: use?.From?.Select(from => ResolveUseTarget(from, "use.from", path)).ToArray(),
                BindsToId: ResolveUseTarget(definition.BindsTo, "bindsTo", path),
                OnlyItsFluid: ParseOnlyFluid(use, action, path),
                Petrified: PetrifiedParser.Parse(definition.Petrified, target => ResolveUseTarget(target, "petrified.item", path), path),
                ToolsTab: definition.ToolsTab,
                Slays: definition.Slays,
                Age: ResolveAge(path, definition.Age),
                Whip: whip);
            types[id] = ItemFactory.Create(name, spec);
            if (HotMetals.SpecOf(spec) is not { } hot) continue;
            types[hot.Id] = ItemFactory.Create(hot.SourceName, hot);
            if (ContentRegistry.ItemModels.TryGetValue(id, out var model)) ContentRegistry.ItemModels[hot.Id] = model;
        }

        ItemRegistry.Publish(types, new Dictionary<string, ushort>(ContentRegistry.ItemIds, StringComparer.Ordinal));
    }

    /// <summary>
    /// An item's <c>flightTrail</c>: the fire particle kinds a flying copy sheds, each named once; null when omitted.
    /// </summary>
    /// <summary>Whether an item's <c>hands</c> makes it two-handed: omitted or 1 is one-handed, 2 two-handed, and
    /// anything else is refused.</summary>
    // The railway role an item names (lays track, sets a cart down), or none
    internal static RailRole ParseRail(string? rail, string path) => rail switch
    {
        null => RailRole.None,
        "track" => RailRole.Track,
        "cart" => RailRole.Cart,
        "chest_cart" => RailRole.ChestCart,
        _ => throw new InvalidOperationException($"Item '{path}' has rail '{rail}'; expected track, cart or chest_cart."),
    };

    internal static bool ParseHands(int? hands, string path) => hands switch
    {
        null or 1 => false,
        2 => true,
        _ => throw new InvalidOperationException($"Item '{path}' has hands {hands}; expected 1 or 2."),
    };

    /// <summary>An item's <c>guard</c> object as a <see cref="GuardProfile"/>, or null when it names none. A block cost
    /// that is missing, not above zero or past the stamina pool, a raise time outside 0.01..1 seconds, or a raised
    /// rotation that is not three finite numbers, refuses the item.</summary>
    internal static GuardProfile? ParseGuard(ItemDefinition.GuardDefinition? guard, string path)
    {
        if (guard == null) return null;
        if (guard.StaminaPerBlock is not { } cost || !float.IsFinite(cost) || cost <= 0f || cost > CombatConfig.StaminaMax)
            throw new InvalidOperationException(
                $"Item '{path}' has guard.staminaPerBlock {guard.StaminaPerBlock}; expected above 0, at most {CombatConfig.StaminaMax}.");
        var raise = guard.RaiseSeconds ?? CombatConfig.DefaultGuardRaiseSeconds;
        if (!float.IsFinite(raise) || raise < 0.01f || raise > 1f)
            throw new InvalidOperationException(
                $"Item '{path}' has guard.raiseSeconds {guard.RaiseSeconds}; expected 0.01..1.");
        var sound = string.IsNullOrWhiteSpace(guard.Sound) ? CombatConfig.DefaultGuardSound : guard.Sound.Trim();
        var turn = guard.RaisedRotation;
        if (turn != null && (turn.Length != 3 || turn.Any(v => !float.IsFinite(v))))
            throw new InvalidOperationException(
                $"Item '{path}' has guard.raisedRotation with {turn.Length} entries; expected 3 finite numbers.");
        return new GuardProfile(cost, raise, guard.BlocksHeavy, sound,
            turn == null ? Vector3.Zero : new Vector3(turn[0], turn[1], turn[2]), guard.BlocksProjectiles);
    }

    /// <summary>A sword's <c>heavy</c> object as a <see cref="HeavyProfile"/>, or null when it names none. A heavy
    /// attack on anything but a sword, or a value missing or out of range, refuses the item.</summary>
    internal static HeavyProfile? ParseHeavy(ItemDefinition.HeavyDefinition? heavy, AttackPattern attack, string path)
    {
        if (heavy == null) return null;
        if (attack != AttackPattern.Sword)
            throw new InvalidOperationException($"Item '{path}' has a heavy attack but is not a sword.");
        if (heavy.ChargeSeconds is not { } charge || !(charge >= 0.1f && charge <= 3f))
            throw new InvalidOperationException($"Item '{path}' has heavy.chargeSeconds {heavy.ChargeSeconds}; expected 0.1..3.");
        if (heavy.DamageFactor is not { } factor || !(factor >= 1f && factor <= 10f))
            throw new InvalidOperationException($"Item '{path}' has heavy.damageFactor {heavy.DamageFactor}; expected 1..10.");
        if (heavy.StaminaCost is not { } cost || !(cost >= 0f && cost <= CombatConfig.StaminaMax))
            throw new InvalidOperationException(
                $"Item '{path}' has heavy.staminaCost {heavy.StaminaCost}; expected 0..{CombatConfig.StaminaMax}.");
        return new HeavyProfile(charge, factor, cost);
    }

    /// <summary>A slice blade's <c>swingSeconds</c>, or null when it names none. On anything but a slice item, or outside
    /// 0.2..2 seconds, it refuses the item.</summary>
    internal static float? ParseSwingSeconds(float? seconds, AttackPattern attack, string path)
    {
        if (seconds == null) return null;
        if (attack is not (AttackPattern.Slice or AttackPattern.Sword))
            throw new InvalidOperationException($"Item '{path}' has swingSeconds but neither slices nor swings a sword's chain.");
        if (!(seconds >= 0.2f && seconds <= 2f))
            throw new InvalidOperationException($"Item '{path}' has swingSeconds {seconds}; expected 0.2..2.");
        return seconds;
    }

    /// <summary>A blade's melee <c>reach</c>, or null when it names none. On a punch item (whose cone always reaches
    /// <see cref="Combat.PunchReach"/>), or outside 1..<see cref="Combat.PunchReach"/>, it refuses the item.</summary>
    internal static float? ParseReach(float? reach, AttackPattern attack, string path)
    {
        if (reach == null) return null;
        if (attack == AttackPattern.Punch)
            throw new InvalidOperationException($"Item '{path}' has reach but only punches.");
        if (!(reach >= 1f && reach <= Combat.PunchReach))
            throw new InvalidOperationException($"Item '{path}' has reach {reach}; expected 1..{Combat.PunchReach}.");
        return reach;
    }

    /// <summary>A scythe's <c>sweep</c>, or null when it names none. A radius outside 1..<see cref="ScytheSweep.MaxRadius"/>
    /// or a missing tag refuses the item.</summary>
    internal static SweepProfile? ParseSweep(ItemDefinition.SweepDefinition? sweep, string path)
    {
        if (sweep == null) return null;
        if (sweep.Radius is not { } radius || radius < 1 || radius > ScytheSweep.MaxRadius)
            throw new InvalidOperationException($"Item '{path}' has sweep.radius {sweep.Radius}; expected 1..{ScytheSweep.MaxRadius}.");
        if (string.IsNullOrWhiteSpace(sweep.Tag))
            throw new InvalidOperationException($"Item '{path}' has a sweep without a tag.");
        return new SweepProfile(radius, sweep.Tag);
    }

    internal static IReadOnlyList<ParticleLook>? ParseFlightTrail(string[]? names, string path)
    {
        if (names == null) return null;
        var looks = new List<ParticleLook>();
        foreach (var name in names)
        {
            if (!ParticleLook.TryParse(name, out var look))
                throw new InvalidOperationException(
                    $"Item '{path}' has flightTrail '{name}'; expected one of {ParticleLook.KnownNames}.");
            if (looks.Contains(look))
                throw new InvalidOperationException($"Item '{path}' names flightTrail '{name}' twice.");
            looks.Add(look);
        }
        if (looks.Count == 0)
            throw new InvalidOperationException($"Item '{path}' has an empty flightTrail.");
        return looks;
    }

    /// <summary>
    /// An item's <c>emissive</c> strength (0 when omitted) and its mask, the sprite's namesake under
    /// <c>textures/items_emissive/</c>, or null when there is none (the whole sprite glows).
    /// </summary>
    internal static (float Strength, string? MaskPath) ParseEmissive(ItemDefinition definition, string path)
    {
        if (definition.Emissive is not { } value) return (0f, null);
        var strength = BlockSchemaParser.ParseEmissiveStrength(value, path);
        // The masks' folder is flat, while the sprite sits in a group folder of textures/items
        var mask = Path.Combine("assets", "textures", "items_emissive", Path.GetFileName(definition.Texture!));
        return (strength, File.Exists(mask) ? mask : null);
    }

    /// <summary>
    /// The <c>trail</c> object's color, opaque, or null when the item names none. Only a blade
    /// (a slice or sword attack) leaves a trail, so a trail on a punch item is refused.
    /// </summary>
    internal static Rgba? ParseTrail(ItemDefinition.TrailDefinition? trail, AttackPattern attack, string path)
    {
        if (trail == null) return null;
        if (attack == AttackPattern.Punch)
            throw new InvalidOperationException(
                $"Item '{path}' has a trail, but only slice and sword items leave one.");
        if (trail.Color is not { Length: 3 } color || color.Any(c => c is < 0 or > 255))
            throw new InvalidOperationException(
                $"Item '{path}' has a trail.color that is not three integers in 0..255.");
        return new Rgba((byte)color[0], (byte)color[1], (byte)color[2]);
    }

    /// <summary>
    /// The <c>shrapnel</c> object's profile, or null when the item names none. Only a blade (a slice or
    /// sword attack) sprays bone fragments, so a shrapnel object on a punch item is refused.
    /// </summary>
    internal static ShrapnelProfile? ParseShrapnel(ItemDefinition.ShrapnelDefinition? shrapnel,
        AttackPattern attack, string path)
    {
        if (shrapnel == null) return null;
        if (attack == AttackPattern.Punch)
            throw new InvalidOperationException(
                $"Item '{path}' has a shrapnel object, but only slice and sword items spray bone fragments.");
        if (shrapnel.Count is not { } count || count is < 1 or > 32)
            throw new InvalidOperationException(
                $"Item '{path}' has shrapnel.count {shrapnel.Count}; expected 1..32 fragments.");
        if (shrapnel.Damage is not { } damage || damage is < 1 or > 100)
            throw new InvalidOperationException(
                $"Item '{path}' has shrapnel.damage {shrapnel.Damage}; expected 1..100.");
        return new ShrapnelProfile(count, damage);
    }

    /// <summary>
    /// The <c>staff</c> object's slots, tier and allowed tags, or null when the item is not a staff.
    /// Checks the shape only: spell parts load after items, so the tags are not matched against
    /// any part here. A staff is neither a crucible nor a <c>use</c> item (its right-click is its cast).
    /// </summary>
    internal static (int Slots, int Tier, IReadOnlySet<string> Tags, int Stages, int Reagents)? ParseStaff(ItemDefinition definition,
        string path)
    {
        if (definition.Staff is not { } staff) return null;
        if (definition.Crucible != null)
            throw new InvalidOperationException($"Item '{path}' is both a staff and a crucible.");
        if (definition.Use != null)
            throw new InvalidOperationException(
                $"Item '{path}' is a staff but declares a use; a staff's right-click is its cast.");
        if (staff.Slots is not { } slots || slots < 1 || slots > SpellConfig.StaffMaxSlots)
            throw new InvalidOperationException(
                $"Item '{path}' has staff.slots {staff.Slots}; expected 1..{SpellConfig.StaffMaxSlots}.");
        if (staff.Tier is not { } tier || tier < 1)
            throw new InvalidOperationException($"Item '{path}' has staff.tier {staff.Tier}; expected 1 or more.");
        var stages = staff.Stages ?? 1;
        if (stages < 1 || stages > SpellConfig.MaxStages)
            throw new InvalidOperationException(
                $"Item '{path}' has staff.stages {staff.Stages}; expected 1..{SpellConfig.MaxStages}.");
        var reagents = staff.Reagents ?? 0;
        if (reagents < 0 || reagents > SpellConfig.MaxReagentSockets)
            throw new InvalidOperationException(
                $"Item '{path}' has staff.reagents {staff.Reagents}; expected 0..{SpellConfig.MaxReagentSockets}.");
        if (staff.Tags is not { Length: > 0 } tags)
            throw new InvalidOperationException($"Item '{path}' has a staff with no tags; it would allow no spell part.");

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
                throw new InvalidOperationException($"Item '{path}' has a blank staff tag.");
            if (!set.Add(tag))
                throw new InvalidOperationException($"Item '{path}' lists staff tag '{tag}' twice.");
        }
        return (slots, tier, set, stages, reagents);
    }

    /// <summary>The item's rarity, common when it names none; an unknown name is refused naming the file.</summary>
    internal static Rarity ParseRarity(string? text, string path)
    {
        if (string.IsNullOrWhiteSpace(text)) return Rarity.Common;
        if (Rarities.TryParse(text, out var rarity)) return rarity;
        throw new InvalidOperationException(
            $"Item '{path}' has unknown rarity '{text}'; expected common, uncommon, rare, epic or legendary.");
    }

    /// <summary>
    /// The <c>equip</c> object compiled, or null when the item is not wearable. Gear is neither a staff, a
    /// crucible nor a <c>use</c> item; its slot is required, its modifiers must name known stats with finite
    /// values, its passives known triggers and its abilities known names. Status effect names are matched in <see cref="ValidateGear"/>,
    /// once the effects have loaded.
    /// </summary>
    internal static GearInfo? ParseEquip(ItemDefinition definition, bool isStaff, string path)
    {
        if (definition.Equip is not { } equip) return null;
        if (isStaff || definition.Crucible != null || definition.Use != null)
            throw new InvalidOperationException(
                $"Item '{path}' is wearable gear but also declares a use, staff or crucible.");
        if (!GearSlots.TryParse(equip.Slot, out var slot))
            throw new InvalidOperationException(
                $"Item '{path}' has equip.slot '{equip.Slot}'; expected head, chest, legs, feet, gloves, accessory or grapple.");

        var modifiers = new List<GearModifier>();
        if (equip.Armor is { } armor)
        {
            if (armor < 0 || armor > GearConfig.ArmorCap)
                throw new InvalidOperationException(
                    $"Item '{path}' has equip.armor {armor}; expected 0..{GearConfig.ArmorCap}.");
            if (armor > 0) modifiers.Add(new GearModifier(GearStat.Armor, armor));
        }
        if (equip.Modifiers != null)
            foreach (var (statName, value) in equip.Modifiers)
            {
                if (!GearStats.TryParse(statName, out var stat))
                    throw new InvalidOperationException(
                        $"Item '{path}' has equip.modifiers stat '{statName}'; expected armor, maxHealth, maxMana, "
                        + "manaRegen, moveSpeed, miningSpeed, attackSpeed, attackDamage, undeadDamage, healthRegen, healing or woundedDamage.");
                if (!float.IsFinite(value) || MathF.Abs(value) > 1000f)
                    throw new InvalidOperationException(
                        $"Item '{path}' has equip.modifiers.{statName} {value}; expected a finite number up to 1000.");
                if (equip.Armor != null && stat == GearStat.Armor)
                    throw new InvalidOperationException(
                        $"Item '{path}' sets armor both as equip.armor and in equip.modifiers.");
                modifiers.Add(new GearModifier(stat, value));
            }

        var immune = new HashSet<string>(StringComparer.Ordinal);
        if (equip.Immune != null)
            foreach (var effect in equip.Immune)
            {
                if (string.IsNullOrWhiteSpace(effect))
                    throw new InvalidOperationException($"Item '{path}' has a blank equip.immune entry.");
                immune.Add(effect.Trim());
            }

        var passives = new List<GearPassive>();
        if (equip.Passives != null)
            foreach (var passive in equip.Passives)
                passives.Add(PassiveParser.Parse(passive, path));

        if (string.IsNullOrWhiteSpace(equip.Set) && equip.Set != null)
            throw new InvalidOperationException($"Item '{path}' has a blank equip.set.");
        var abilities = GearAbility.None;
        foreach (var name in equip.Abilities ?? [])
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException($"Item '{path}' has a blank equip.abilities entry.");
        if (!GearAbilities.TryParse(name, out var ability))
            throw new InvalidOperationException(
                $"Item '{path}' has equip.abilities '{name}'; expected one of {string.Join(", ", GearAbilities.All.Select(GearAbilities.Name))}.");
            abilities |= ability;
        }
        var cooling = ParseShare(equip.Cooling, "cooling", path);
        var climate = new ClimateProtection(ParseShare(equip.Warmth, "warmth", path), cooling,
            equip.DeepCooling is null ? cooling : ParseShare(equip.DeepCooling, "deepCooling", path));
        if ((equip.HidesHair == true || equip.HidesFace == true) && slot != GearSlot.Head)
            throw new InvalidOperationException($"Item '{path}' has equip.hidesHair or equip.hidesFace but is no head piece.");
        if (equip.Heatproof is not null && slot is not (GearSlot.Gloves or GearSlot.Feet))
            throw new InvalidOperationException($"Item '{path}' has equip.heatproof but is no pair of gloves or boots.");
        if (equip.Eyewear is not null && slot != GearSlot.Accessory)
            throw new InvalidOperationException($"Item '{path}' has equip.eyewear but is no accessory.");
        return new GearInfo(slot, modifiers, equip.Set?.Trim(), equip.Visible ?? false, immune, passives, abilities, climate,
            GrappleParser.Parse(equip.Grapple, slot, path), FistsParser.Parse(equip.Fists, slot, path),
            GlideParser.Parse(equip.Glide, slot, path), equip.HidesHair ?? false,
            equip.HidesFace ?? false, ParseShare(equip.Heatproof, "heatproof", path), equip.Eyewear);
    }

    // One share of an equip object (warmth, cooling, deepCooling, heatproof): omitted is 0, else 0..1
    private static float ParseShare(float? share, string field, string path)
    {
        if (share is not { } value) return 0f;
        if (!float.IsFinite(value) || value < 0f || value > 1f)
            throw new InvalidOperationException($"Item '{path}' has equip.{field} {value}; expected 0..1.");
        return value;
    }

    /// <summary>
    /// The <c>onHit</c> effects (one object or an array), empty when the item names none. Only a weapon (a slice,
    /// sword, scythe or whip attack) or a tool puts an effect on what it hits, and each must be an <c>on_hit</c> trigger.
    /// </summary>
    internal static IReadOnlyList<GearPassive> ParseOnHit(ItemDefinition.PassiveDefinition[]? onHit, AttackPattern attack,
        bool isTool, string path)
    {
        if (onHit is not { Length: > 0 }) return [];
        if (attack == AttackPattern.Punch && !isTool)
            throw new InvalidOperationException(
                $"Item '{path}' has an onHit object, but only blades, whips and tools put an effect on what they hit.");
        return PassiveParser.OnHitList(onHit, "onHit", path);
    }

    /// <summary>
    /// Matches every gear item's eyewear against the loaded styles, and its immunities, passive effects and hook strike, every blade's hits and every volley bow's
    /// pin against the loaded status effects, so a typo fails content load naming the item.
    /// </summary>
    internal static void ValidateGear()
    {
        foreach (var item in ItemRegistry.All)
        {
            foreach (var onHit in item.OnHit)
                if (!StatusEffectRegistry.TryGet(onHit.Effect, out _))
                    throw new InvalidOperationException(
                        $"Item '{item.SourceName}' hits with unknown status effect '{onHit.Effect}'.");
            if (item.MissileEffect is { } carried && !StatusEffectRegistry.TryGet(carried, out _))
                throw new InvalidOperationException(
                    $"Item '{item.SourceName}' carries unknown missile effect '{carried}'.");
            if (item.Bow?.Pin is { } pin && !StatusEffectRegistry.TryGet(pin.Effect, out _))
                throw new InvalidOperationException(
                    $"Item '{item.SourceName}' pins with unknown status effect '{pin.Effect}'.");
            if (item is not GearItem gear) continue;
            if (gear.Info.Eyewear is { } eyewear && LookStyles.In(LookSlot.Eyewear).All(style => style.Id != eyewear))
                throw new InvalidOperationException(
                    $"Item '{item.SourceName}' shows as unknown eyewear '{eyewear}'.");
            if (gear.Info.Grapple?.Strike is { } strike && !StatusEffectRegistry.TryGet(strike.Effect, out _))
                throw new InvalidOperationException(
                    $"Item '{item.SourceName}' strikes with unknown status effect '{strike.Effect}'.");
            foreach (var effect in gear.Info.Immune)
                if (!StatusEffectRegistry.TryGet(effect, out _))
                    throw new InvalidOperationException(
                        $"Item '{item.SourceName}' is immune to unknown status effect '{effect}'.");
            foreach (var passive in gear.Info.Passives.Concat(gear.Info.Fists?.OnHit ?? []))
                if (!StatusEffectRegistry.TryGet(passive.Effect, out _))
                    throw new InvalidOperationException(
                        $"Item '{item.SourceName}' has a passive applying unknown status effect '{passive.Effect}'.");
        }
    }

    /// <summary>
    /// The <c>restoresMana</c> share, 0 when the item has none. It belongs to, and is required by,
    /// <c>use.action: "restore_mana"</c>, and must lie in (0, 1].
    /// </summary>
    internal static float ParseRestoresMana(ItemDefinition definition, ItemUseAction action, string path)
    {
        var share = definition.RestoresMana;
        if (action != ItemUseAction.RestoreMana)
        {
            if (share != null)
                throw new InvalidOperationException($"Item '{path}' has restoresMana but its use.action is not restore_mana.");
            return 0f;
        }
        if (share is not { } value || !float.IsFinite(value) || value <= 0f || value > 1f)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'restore_mana' without a restoresMana share in (0, 1].");
        return value;
    }

    /// <summary>
    /// The health a heal item restores: its <c>heals</c>, or the bandage's amount when it declares none; 0 for
    /// an item that does not heal. <c>heals</c> belongs only to <c>use.action: "heal"</c> and must be 1 or more.
    /// </summary>
    internal static int ParseHeals(ItemDefinition definition, ItemUseAction action, string path)
    {
        var heals = definition.Heals;
        if (action != ItemUseAction.Heal)
        {
            if (heals != null)
                throw new InvalidOperationException($"Item '{path}' has heals but its use.action is not heal.");
            return 0;
        }
        if (heals is not { } value) return PlayerConfig.BandageHealAmount;
        if (value < 1)
            throw new InvalidOperationException($"Item '{path}' has heals {value}; expected 1 or more.");
        return value;
    }

    private readonly record struct ParsedSheet(int Cols, int Rows, int Frames, ItemAnimationMode Mode, float Fps);

    private static ParsedSheet ParseSpritesheet(ItemDefinition.SpritesheetDefinition? sheet, string path)
    {
        if (sheet == null) return new ParsedSheet(1, 1, 1, ItemAnimationMode.None, 8f);

        if (sheet.Cols is not { } cols || cols < 1)
            throw new InvalidOperationException(
                $"Item '{path}' has a spritesheet without a positive cols.");
        if (sheet.Rows is not { } rows || rows < 1)
            throw new InvalidOperationException(
                $"Item '{path}' has a spritesheet without a positive rows.");
        var frames = sheet.Frames ?? cols * rows;
        if (frames < 1 || frames > cols * rows)
            throw new InvalidOperationException(
                $"Item '{path}' has spritesheet.frames {sheet.Frames}; expected 1..{cols * rows}.");
        var mode = sheet.Mode?.Trim().ToLowerInvariant() switch
        {
            "heading" => ItemAnimationMode.Heading,
            "loop" => ItemAnimationMode.Loop,
            "clock" => ItemAnimationMode.Clock,
            _ => throw new InvalidOperationException(
                $"Item '{path}' has spritesheet.mode '{sheet.Mode}'; expected heading, loop or clock."),
        };
        const int clockFrames = ClockFace.HandFrames + ClockFace.DiscFrames;
        if (mode == ItemAnimationMode.Clock && frames != clockFrames)
            throw new InvalidOperationException(
                $"Item '{path}' has {frames} spritesheet frames; a clock needs {clockFrames}.");
        var fps = sheet.Fps ?? 8f;
        if (!float.IsFinite(fps) || fps <= 0f)
            throw new InvalidOperationException(
                $"Item '{path}' has spritesheet.fps {sheet.Fps}; expected a positive number.");

        return new ParsedSheet(cols, rows, frames, mode, fps);
    }

    internal readonly record struct ParsedDisplay(Vector3 Rotation, Vector3 Translation, float Scale)
    {
        /// <summary>The transform these values compose to (<see cref="Item.ComposeDisplay"/>).</summary>
        public Matrix4x4 Matrix => Item.ComposeDisplay(Rotation, Translation, Scale);
    }

    /// <summary>
    /// Reads a held-in-hand transform (an item's <c>display</c>, or an entity's <c>held.display</c>),
    /// defaulting to the upright side-facing tool pose when the file says nothing.
    /// </summary>
    // The Blockbench project an item's heldModel names, or null when it names none; a failure names the item
    private static HeldModel? LoadHeldModel(string? modelPath, string path)
    {
        if (string.IsNullOrWhiteSpace(modelPath)) return null;
        try
        {
            return HeldModel.Load(modelPath);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Item '{path}' heldModel: {e.Message}", e);
        }
    }

    internal static ParsedDisplay ParseDisplay(ItemDefinition.DisplayDefinition? display, string path)
    {
        if (display == null)
            return new ParsedDisplay(new Vector3(-30f, 10f, 0f), Vector3.Zero, 1f);

        var scale = display.Scale ?? 1f;
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new InvalidOperationException(
                $"'{path}' has display.scale {display.Scale}; expected a positive number.");

        return new ParsedDisplay(ReadTriple(display.Rotation, "rotation"),
            ReadTriple(display.Translation, "translation"), scale);

        Vector3 ReadTriple(float[]? values, string field)
        {
            if (values == null) return field == "rotation" ? new Vector3(-30f, 10f, 0f) : Vector3.Zero;
            if (values.Length != 3 || values.Any(v => !float.IsFinite(v)))
                throw new InvalidOperationException(
                    $"'{path}' has display.{field} with {values?.Length ?? 0} entries; expected 3 finite numbers.");
            return new Vector3(values[0], values[1], values[2]);
        }
    }

    // Items are parsed before blocks, so only the id maps exist here; what those ids turn out
    // to be is checked in ValidateItemUses once the runtime tables are filled.
    // An item's use sound: unset is its action's default, "none" silence, unknown a warning and the default
    private static string? ResolveUseSfx(string path, string? name, ItemUseAction action)
    {
        var fallback = ItemUseSounds.DefaultFor(action);
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        if (name == "none") return null;
        if (ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Item '{path}' names use.sfx group '{name}', which has no .wav files under assets/sfx; using '{fallback ?? "none"}'.");
        return fallback;
    }

    // An item's own insert sound: unset leaves the default to the item (by whether it burns), unknown is a warning
    // and that default
    private static MaterialAge ResolveAge(string path, string? name)
    {
        if (name == null) return MaterialAge.Oak;
        if (Enum.TryParse<MaterialAge>(name, ignoreCase: true, out var age) && Enum.IsDefined(age)) return age;
        throw new InvalidDataException($"{path}: unknown age '{name}'; expected one of: {string.Join(", ", Enum.GetNames<MaterialAge>())}.");
    }

    private static string? ResolveInsertSfx(string path, string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || ContentRegistry.SfxGroups.ContainsKey(name)) return name;

        Log.Warn($"Item '{path}' names insertSfx group '{name}', which has no .wav files under assets/sfx; using its default.");
        return null;
    }

    private static ushort ResolveUseTarget(string? name, string field, string path)
    {
        if (name == null) return 0;

        if (ContentFiles.TryResolve(name, out var id)) return id;
        throw new InvalidOperationException(
            $"Item '{path}' names '{name}' in {field}, which is not a registered block or item.");
    }

    /// <summary>
    /// Checks each item's declared use against the finished tables: a fluid action needs a real
    /// fluid block to work on and an item to turn into (the hotbar swaps one for the other),
    /// while a stack action needs a real stackable block and no result (it spends from its
    /// own stack instead of morphing, so it stays a plain pickup).
    /// Runs after <see cref="BlockLoader.LoadBlocks"/>, which is when the fluid and stack flags first exist.
    /// </summary>
    internal static void ValidateItemUses(List<(string Name, string Path)> files)
    {
        foreach (var (name, path) in files)
        {
            var item = ItemRegistry.ById[ContentRegistry.ItemIds[name]];
            if (item.BindsToId != 0 && ItemRegistry.TryGet(item.BindsToId) is not WaystoneScrollItem)
                throw new InvalidOperationException(
                    $"Item '{path}' has a bindsTo that is not a waystone scroll (an item with use.action 'discover_waystone').");
            PetrifiedParser.Validate(item, path);
            if (item.UpgradesFrom.Count > 0 && item.UseAction != ItemUseAction.UpgradeChest)
                throw new InvalidOperationException($"Item '{path}' has a use.from without use.action 'upgrade_chest'.");
            switch (item.UseAction)
            {
                case ItemUseAction.None:
                    break;
                case ItemUseAction.PlaceStack:
                    ValidatePlaceStack(item, path);
                    break;
                case ItemUseAction.PlaceIngot:
                    ValidatePlaceIngot(item, path);
                    break;
                case ItemUseAction.IgniteCampfire:
                    ValidateIgniteCampfire(item, path);
                    break;
                case ItemUseAction.Heal:
                    ValidateHeal(item, path, "heal");
                    break;
                case ItemUseAction.RestoreMana:
                    ValidateHeal(item, path, "restore_mana");
                    break;
                case ItemUseAction.Drink:
                    ValidateHeal(item, path, "drink");
                    DrinkParser.Validate(item, path);
                    break;
                case ItemUseAction.Grow:
                    ValidateGrow(item, path);
                    break;
                case ItemUseAction.PlantTree:
                    ValidatePlantTree(item, path);
                    break;
                case ItemUseAction.Codex:
                    ValidateHeal(item, path, "codex");
                    break;
                case ItemUseAction.FieldGuide:
                    ValidateHeal(item, path, "field_guide");
                    break;
                case ItemUseAction.ConfigureSides:
                    ValidateHeal(item, path, "configure_sides");
                    break;
                case ItemUseAction.FilterChests:
                    ValidateHeal(item, path, "filter_chests");
                    break;
                case ItemUseAction.Summon:
                    ValidateSummon(item, path);
                    break;
                case ItemUseAction.PlaceEntity:
                    ValidatePlaceEntity(item, path);
                    break;
                case ItemUseAction.MarkPlace:
                    ValidateMarkPlace(item, path);
                    break;
                case ItemUseAction.DiscoverWaystone:
                    ValidateDiscoverWaystone(item, path);
                    break;
                case ItemUseAction.Till:
                    ValidateHeal(item, path, "till");
                    break;
                case ItemUseAction.TapSap:
                    ValidateHeal(item, path, "tap_sap");
                    break;
                case ItemUseAction.PlantCrop:
                    ValidatePlantCrop(item, path);
                    break;
                case ItemUseAction.UpgradeChest:
                    ValidateUpgradeChest(item, path);
                    break;
                default:
                    ValidateFluidAction(item, path);
                    break;
            }
        }
    }

    private static void ValidateUpgradeChest(Item item, string path)
    {
        if (BlockType.ById[item.UseBlockId]?.Chest is not { } result)
            throw new InvalidOperationException($"Item '{path}' has use.action 'upgrade_chest' but its use.block is not a chest.");
        if (item.UpgradesFrom.Count == 0)
            throw new InvalidOperationException($"Item '{path}' has use.action 'upgrade_chest' without a use.from.");
        foreach (var from in item.UpgradesFrom)
            if (BlockType.ById[from]?.Chest is not { } chest || chest.Slots >= result.Slots)
                throw new InvalidOperationException(
                    $"Item '{path}' upgrades '{BlockType.ById[from]?.Name}', which is not a chest with fewer slots than its use.block.");
        if (item.UseResultId != 0 || item.UseFluidId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'upgrade_chest' with a use.result or use.fluid: a kit spends from its stack.");
    }

    private static void ValidatePlaceStack(Item item, string path)
    {
        var target = BlockType.ById[item.UseBlockId];
        if (target == null)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_stack' but its use.block is not a block.");
        if (target.Fluid)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_stack' but '{target.Name}' is a fluid, whose state byte holds levels.");
        if (target.StackMax < 2)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_stack' but block '{target.Name}' sets no stackMax.");
        if (item.UseResultId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_stack' with a use.result: a stack action spends from its stack, it never morphs.");
        if (item.UseFluidId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_stack' with a use.fluid: that field belongs to the bucket actions.");
    }

    private static void ValidatePlaceIngot(Item item, string path)
    {
        if (BlockType.ById[item.UseBlockId] is not { Renderer: BlockRenderer.IngotPile })
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_ingot' but its use.block is not a block with the ingot_pile renderer.");
        if (BlockType.ById[item.IngotBlockId] == null)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_ingot' but its use.ingot is not a block.");
        if (item.UseResultId != 0 || item.UseFluidId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_ingot' with a use.result or use.fluid: placing spends from the stack.");
    }

    private static void ValidateIgniteCampfire(Item item, string path)
    {
        var target = BlockType.ById[item.UseBlockId];
        if (target == null)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'ignite_campfire' but its use.block is not a block.");
        if (target.StackMax < 2)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'ignite_campfire' but block '{target.Name}' sets no stackMax: the firepit must be a max-count pile.");
        if (item.UseResultId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'ignite_campfire' with a use.result: an ignite action spends durability or its own stack, it never morphs.");
        if (item.UseFluidId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'ignite_campfire' with a use.fluid: that field belongs to the bucket actions.");
        if (item.MaxDurability < 1 && item.UseChance < 1f)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'ignite_campfire' with neither durability nor a use.chance of 1: an ignite item wears out over its uses, or is spent on a spark that always catches.");
    }

    // A use that needs no target (heal, restore_mana, codex) never morphs and names no fluid or block
    private static void ValidateHeal(Item item, string path, string action)
    {
        if (item.UseResultId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action '{action}' with a use.result: it spends from its stack, it never morphs.");
        if (item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action '{action}' with a use.fluid or use.block: it targets nobody.");
    }

    private static void ValidateGrow(Item item, string path)
    {
        if (item.UseResultId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'grow' with a use.result: a growth spends from its stack, it never morphs.");
        if (item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'grow' with a use.fluid or use.block: the tree or crop is read from the aimed cell.");
    }

    private static void ValidateSummon(Item item, string path)
    {
        if (string.IsNullOrWhiteSpace(item.UseEntityName))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'summon' without use.entity: name the entity file under assets/data/entities/.");
        if (EntityRegistry.TryGet(item.UseEntityName) == null)
            throw new InvalidOperationException(
                $"Item '{path}' summons entity '{item.UseEntityName}', which is not under assets/data/entities/.");
        if (item.UseResultId != 0 || item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'summon' with a use.result, use.fluid or use.block: summoning spends from its stack, it never morphs.");
    }

    private static void ValidatePlaceEntity(Item item, string path)
    {
        if (item.UseEntityName == null || EntityRegistry.TryGet(item.UseEntityName) is not { Fixture: true })
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_entity' and names '{item.UseEntityName}': use.entity must be a fixture under assets/data/entities/.");
        if (item.UseResultId != 0 || item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'place_entity' with a use.result, use.fluid or use.block: it spends from its stack, it never morphs.");
    }

    private static void ValidateMarkPlace(Item item, string path)
    {
        if (item.UseResultId != 0 || item.UseFluidId != 0 || item.UseBlockId != 0 || item.UseEntityName != null)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'mark_place' with a use.result, use.fluid, use.block or use.entity: a map spends from its stack and targets nothing.");
        if (item is not PlaceMapItem)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'mark_place' but is not built as a map (gear or a tool cannot mark places).");
    }

    private static void ValidateDiscoverWaystone(Item item, string path)
    {
        if (item is not WaystoneScrollItem)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'discover_waystone' but is not built as a scroll (gear or a tool cannot be bound).");
        if (!ItemRegistry.IsItem(item.UseResultId) || Inventory.IsInstanceKind(item.UseResultId))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'discover_waystone' but its use.result is not a stackable item: a read scroll leaves its paper.");
        if (item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'discover_waystone' with a use.fluid or use.block: a scroll targets nothing.");
    }

    // The kind of place a mark_place map marks (use.place), which it alone names
    private static MapPlace? ParsePlace(ItemDefinition.UseDefinition? use, ItemUseAction action, string path)
    {
        if (action != ItemUseAction.MarkPlace)
        {
            if (use?.Place != null)
                throw new InvalidOperationException($"Item '{path}' has a use.place but its use.action is not mark_place.");
            return null;
        }
        if (!MapPlaces.TryParse(use?.Place, out var place))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'mark_place' with use.place '{use?.Place}'; expected {string.Join(" or ", MapPlaces.All.Select(MapPlaces.NameOf))}.");
        return place;
    }

    private static void ValidatePlantCrop(Item item, string path)
    {
        if (BlockType.ById[item.UseBlockId] is not { Harvest: not null, SupportBlockId: not 0 })
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'plant_crop' whose use.block is not a crop (a block with a harvest and a supportBlock soil).");
        if (item.UseResultId != 0 || item.UseFluidId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'plant_crop' with a use.result or use.fluid: planting spends from its stack, it never morphs.");
    }

    private static void ValidatePlantTree(Item item, string path)
    {
        if (string.IsNullOrWhiteSpace(item.UseTreeName))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'plant_tree' without use.tree: name the species file under assets/data/trees/.");
        if (item.UseResultId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'plant_tree' with a use.result: planting spends from its stack, it never morphs.");
        if (item.UseFluidId != 0 || item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action 'plant_tree' with a use.fluid or use.block: the ground is read from the aimed cell.");
    }

    private static bool ParseOnlyFluid(ItemDefinition.UseDefinition? use, ItemUseAction action, string path)
    {
        if (use is not { OnlyFluid: true }) return false;
        if (action != ItemUseAction.PickupFluid)
            throw new InvalidOperationException($"Item '{path}' sets use.onlyFluid, which belongs to pickup_fluid.");
        return true;
    }

    // The bucket actions: pour or scoop a fluid block, morphing into the use.result item.
    private static void ValidateFluidAction(Item item, string path)
    {
        if (item.UseBlockId != 0)
            throw new InvalidOperationException(
                $"Item '{path}' has use.action '{item.UseAction}' with a use.block: that field belongs to place_stack.");

        if (!BlockType.IsFluid(item.UseFluidId))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action '{item.UseAction}' but its use.fluid is not a fluid block.");

        if (!ItemRegistry.IsItem(item.UseResultId))
            throw new InvalidOperationException(
                $"Item '{path}' has use.action '{item.UseAction}' but its use.result is not an item.");
    }
}
