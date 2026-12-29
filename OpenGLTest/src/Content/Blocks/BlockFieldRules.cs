using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Effects.Water.Shores;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Content.Blocks;

/// <summary>The tuning of a fluid block's <c>flow</c>: its sideways flow (<c>tickDivisor</c>, <c>range</c>) and what a body
/// in it meets (<c>swimSpeed</c>, <c>wets</c>, <c>eyeFog</c>, linear 0..1 sRGB).</summary>
internal readonly record struct FlowTuning(int TickDivisor, int Range, float SwimSpeed, bool Wets, Vector3? EyeFog);

/// <summary>A block's stack limits: <c>stackMax</c> (0 = not a stack) and the count at which it turns solid.</summary>
internal readonly record struct StackLimits(int StackMax, int StackSolidAt);

/// <summary>The support flags of a block: whether it pops without a holder, whether a flow may wash it away and whether
/// only a full block face holds it.</summary>
internal readonly record struct SupportRules(bool NeedsSupport, bool FlowResistant, bool FullFace);

/// <summary>How a body moves over and through a block: speed, grip, pebbles and footfall dust.</summary>
internal readonly record struct GroundTraits(
    float MovementSpeed, float Friction, float PebbleWeight, bool FootstepDust, float FallSpeed);

/// <summary>How the player body meets a block's top: the soft layer it sinks into and whether a landing on it is free.</summary>
internal readonly record struct BodySurface(float Sink, bool SoftLanding);

/// <summary>
/// The plain per-field rules of a block JSON that <see cref="BlockLoader"/> applies: each method
/// reads one group of <see cref="BlockDefinition"/> fields, throws a content error naming the file
/// for a bad value or a forbidden combination, and returns the validated value. The shape-related
/// fields (hitboxes, facing, panes, wood) live in <see cref="BlockSchemaParser"/>.
/// </summary>
internal static class BlockFieldRules
{
    /// <summary>The block's renderer, defaulting to the baked <see cref="BlockRenderer.Model"/>.</summary>
    internal static BlockRenderer ParseRenderer(BlockDefinition definition, string path) =>
        definition.Renderer switch
        {
            null or "model" => BlockRenderer.Model,
            "tree_wood" => BlockRenderer.TreeWood,
            "pebbles" => BlockRenderer.Pebbles,
            "branch_pile" => BlockRenderer.BranchPile,
            "ingot_pile" => BlockRenderer.IngotPile,
            "snow_layers" => BlockRenderer.SnowLayers,
            "fluid" => BlockRenderer.Fluid,
            "quern" => BlockRenderer.Quern,
            "multiblock" => BlockRenderer.Multiblock,
            "multiblock_part" => BlockRenderer.MultiblockPart,
            "pane" => BlockRenderer.Pane,
            "beam" => BlockRenderer.Beam,
            "pipe" => BlockRenderer.Pipe,
            "wheel_rim" => BlockRenderer.WheelRim,
            "building_site" => BlockRenderer.BuildingSite,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has unknown renderer '{definition.Renderer}'; expected model, tree_wood, pebbles, branch_pile, ingot_pile, snow_layers, fluid, quern, multiblock, multiblock_part, pane, beam, pipe, wheel_rim or building_site."),
        };

    /// <summary>The pipe kind of a <c>pipe</c> block (<see cref="PipeKind.None"/> for every other renderer), refusing a
    /// pipe object anywhere else and a pipe without one.</summary>
    internal static PipeKind ParsePipe(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (renderer != BlockRenderer.Pipe)
            return definition.Pipe == null ? PipeKind.None
                : throw new InvalidOperationException($"Block '{path}' declares a pipe object without renderer \"pipe\".");
        return definition.Pipe?.Kind switch
        {
            "item" => PipeKind.Item,
            "fluid" => PipeKind.Fluid,
            "gas" => PipeKind.Gas,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has renderer \"pipe\" with pipe.kind '{definition.Pipe?.Kind}'; expected item, fluid or gas."),
        };
    }

    /// <summary>The pane profile of a <c>pane</c> block (null for every other renderer), refusing a pane object anywhere else.</summary>
    internal static PaneProfile? ParsePane(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        var pane = renderer == BlockRenderer.Pane;
        if (pane)
            BlockSchemaParser.ValidatePane(definition, path);
        else if (definition.Pane != null)
            throw new InvalidOperationException(
                $"Block '{path}' declares a pane object without renderer \"pane\"; pane.* only shapes a pane.");
        return pane ? BlockSchemaParser.ParsePaneProfile(definition.Pane, path) : null;
    }

    /// <summary>
    /// A multiblock is a structure built out of a cube of cells: the anchor names the part that fills
    /// the others and the plain block it is built from and reverts to, and only an anchor can
    /// be a kiln. Both halves are ordinary solid full cells to everything but the mesher, so the
    /// anchor's surface may cover its neighbors (unless its shape steps in, <c>multiblock.boxes</c>)
    /// - which cutout, translucent and fluid would all break.
    /// </summary>
    internal static void ValidateMultiblock(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        var isMultiblock = renderer is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart;
        if ((renderer == BlockRenderer.Multiblock) != (definition.Multiblock != null))
            throw new InvalidOperationException(
                $"Block '{path}' {(definition.Multiblock != null ? "declares multiblock.* without renderer: \"multiblock\"" : "uses renderer \"multiblock\" without a multiblock object naming its part and source")}.");
        // A kiln off a multiblock is a one-cell stove (KilnLayout.Stove), whose hearth only burns and bakes
        if (definition.Kiln != null && renderer != BlockRenderer.Multiblock
            && (definition.Kiln.CanAlloy == true || definition.Kiln.VesselMl > 0 || definition.Kiln.Carburize != null))
            throw new InvalidOperationException(
                $"Block '{path}' declares a one-cell kiln (no renderer \"multiblock\") that alloys, is a vessel or carburizes; only a multiblock smeltery does.");
        if (definition.Bloomery != null && renderer != BlockRenderer.Multiblock)
            throw new InvalidOperationException(
                $"Block '{path}' declares a bloomery object without renderer \"multiblock\"; only a multiblock anchor can be a bloomery.");
        if (definition.CokeOven != null && renderer != BlockRenderer.Multiblock)
            throw new InvalidOperationException(
                $"Block '{path}' declares a cokeOven object without renderer \"multiblock\"; only a multiblock anchor can be a coke oven.");
        if ((definition.Bloomery != null ? 1 : 0) + (definition.Kiln != null ? 1 : 0) + (definition.CokeOven != null ? 1 : 0) > 1)
            throw new InvalidOperationException(
                $"Block '{path}' declares more than one of kiln, bloomery and cokeOven; a structure is one of them.");
        if (!isMultiblock) return;

        if (definition.HasItem ?? true)
            throw new InvalidOperationException(
                $"Block '{path}' uses a multiblock renderer without hasItem: false; a structure is built from its source block, never held.");
        if ((definition.Cutout ?? false) || (definition.Translucent ?? false) || (definition.Fluid ?? false))
            throw new InvalidOperationException(
                $"Block '{path}' uses a multiblock renderer with cutout, translucent or fluid; a multiblock cell must be an opaque solid.");
    }

    /// <summary>
    /// <c>oneSided</c> only on a translucent block that is not a fluid: an opaque block's back faces are
    /// culled anyway, and a fluid's surface must stay visible from below.
    /// </summary>
    internal static void ValidateOneSided(BlockDefinition definition, string path)
    {
        if (!(definition.OneSided ?? false)) return;
        if (!(definition.Translucent ?? false) || (definition.Fluid ?? false))
            throw new InvalidOperationException(
                $"Block '{path}' sets oneSided without translucent, or on a fluid; only a translucent solid draws front faces only.");
    }

    /// <summary>
    /// The fire and status-effect block interaction flags (<c>flammable</c>, <c>freezesTo</c>,
    /// <c>meltsTo</c>): a fluid never burns and a multiblock cell never burns out of its structure,
    /// only a fluid freezes, and only a non-fluid melts. The freeze and melt targets themselves are
    /// resolved once every block is loaded (<see cref="BlockLinkResolver"/>).
    /// </summary>
    internal static void ValidateStatusFlags(BlockDefinition definition, string path)
    {
        var fluid = definition.Fluid ?? false;
        if (definition.Flammable is { Burns: true })
        {
            if (fluid)
                throw new InvalidOperationException(
                    $"Block '{path}' sets flammable on a fluid; only a block can burn away.");
            if (ParseRenderer(definition, path) is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
                throw new InvalidOperationException(
                    $"Block '{path}' sets flammable on a multiblock cell; burning one cell would leave the structure broken.");
        }
        if ((definition.Shatters ?? false)
            && (fluid || ParseRenderer(definition, path) is BlockRenderer.Multiblock or BlockRenderer.MultiblockPart))
            throw new InvalidOperationException(
                $"Block '{path}' sets shatters on a fluid or a multiblock cell; only a whole block can shatter.");
        if (definition.FreezesTo != null && !fluid)
            throw new InvalidOperationException(
                $"Block '{path}' sets freezesTo without fluid: true; only a fluid freezes.");
        if (definition.MeltsTo != null && fluid)
            throw new InvalidOperationException(
                $"Block '{path}' sets meltsTo on a fluid; only a solid block melts into a fluid.");
    }

    /// <summary>The <c>waystoneName</c> pattern: only on a waystone, holding its <c>{name}</c> placeholder exactly
    /// once.</summary>
    internal static string? ParseWaystoneName(BlockDefinition definition, string path)
    {
        if (definition.WaystoneName is not { } pattern) return null;
        if (!(definition.Waystone ?? false))
            throw new InvalidOperationException($"Block '{path}' sets waystoneName without waystone.");
        const string placeholder = "{name}";
        var at = pattern.IndexOf(placeholder, StringComparison.Ordinal);
        if (at < 0 || pattern.IndexOf(placeholder, at + 1, StringComparison.Ordinal) >= 0)
            throw new InvalidOperationException($"Block '{path}' waystoneName must hold {placeholder} exactly once.");
        return pattern;
    }

    /// <summary>
    /// The <c>unbreakable</c> flag. Every field refused here would hand the cell to a raw-write
    /// path the unbreakable guards do not cover: the fluid tick (fluid), toppling (falls), support
    /// and flow pops (needsSupport), placement takeover (replaceableByPlacement), burning and
    /// thawing (flammable, meltsTo), felling, decay and growth (tree wood), multiblock convert and
    /// revert (multiblock renderers), two-cell removal (upperHalf, sideHalf) and priming (prime_tnt).
    /// A <c>siteLocked</c> block may need support when it is also <c>flowResistant</c>: every support pop asks
    /// <c>ChunkManager.IsUnbreakableAt</c>, and no flow washes it away.
    /// </summary>
    internal static void ValidateUnbreakable(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (!(definition.Unbreakable ?? false) && !(definition.SiteLocked ?? false)) return;

        string? field = null;
        if (definition.Fluid ?? false) field = "fluid (a fluid cannot be unbreakable)";
        else if (definition.Falls ?? false) field = "falls";
        else if ((definition.NeedsSupport ?? false)
                 && ((definition.Unbreakable ?? false) || !(definition.FlowResistant ?? false))) field = "needsSupport";
        else if (definition.ReplaceableByPlacement ?? false) field = "replaceableByPlacement";
        else if (definition.Flammable is { Burns: true }) field = "flammable";
        else if (definition.Shatters ?? false) field = "shatters";
        else if (definition.MeltsTo != null) field = "meltsTo";
        else if (renderer is BlockRenderer.TreeWood or BlockRenderer.Multiblock or BlockRenderer.MultiblockPart)
            field = $"renderer \"{definition.Renderer}\"";
        // A site-locked pair is locked as one (ChunkManager.IsUnbreakableAt); an unbreakable one has no such guard
        else if (definition.UpperHalf != null && (definition.Unbreakable ?? false)) field = "upperHalf";
        else if (definition.SideHalf != null && (definition.Unbreakable ?? false)) field = "sideHalf";
        else if (definition.OnBreak == "prime_tnt") field = "onBreak \"prime_tnt\"";
        if (field != null)
            throw new InvalidOperationException(
                $"Block '{path}' sets unbreakable or siteLocked with {field}; that path would remove the block anyway.");
    }

    /// <summary>
    /// The legacy <c>coversSky</c> marker remains legal only on an opaque, plain full cell.
    /// Actual sky cover follows the block's light-passing property for every block.
    /// </summary>
    internal static void ValidateCoversSky(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (!(definition.CoversSky ?? false)) return;

        string? field = null;
        if (definition.Fluid ?? false) field = "fluid";
        else if (definition.Cutout ?? false) field = "cutout";
        else if (definition.Translucent ?? false) field = "translucent";
        else if (!(definition.Solid ?? true)) field = "solid: false";
        else if (definition.Light?.Passes == true) field = "light.passes: true";
        else if (renderer != BlockRenderer.Model) field = $"renderer \"{definition.Renderer}\"";
        if (field != null)
            throw new InvalidOperationException(
                $"Block '{path}' sets coversSky with {field}; only an opaque, plain full cell can shade the cells under it.");
    }

    /// <summary>What mining the block does: roll its loot, or prime TNT.</summary>
    internal static BlockBreakAction ParseOnBreak(BlockDefinition definition, string path) =>
        definition.OnBreak switch
        {
            null or "drop" => BlockBreakAction.Drop,
            "prime_tnt" => BlockBreakAction.PrimeTnt,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has unknown onBreak '{definition.OnBreak}'; expected drop or prime_tnt."),
        };

    /// <summary>
    /// Tree wood carries its thickness and parent direction in the state byte; its wood object
    /// tunes how hardness and loot follow that thickness, so it means nothing on any other renderer.
    /// </summary>
    internal static (float TipHardness, WoodLootBand[]? LootBands, int HandMaxThickness, LootTable? ShellLoot) ParseWood(
        BlockDefinition definition, BlockRenderer renderer, string path)
    {
        var treeWood = renderer == BlockRenderer.TreeWood;
        if (!treeWood && definition.Wood != null)
            throw new InvalidOperationException(
                $"Block '{path}' declares a wood object without renderer \"tree_wood\"; wood.* only tunes tree wood.");
        return treeWood
            ? BlockSchemaParser.ParseTreeWood(definition, path)
            : (0.25f, (WoodLootBand[]?)null, -1, null);
    }

    /// <summary>The block's <c>light.emission</c>, 0..15.</summary>
    internal static byte ParseEmission(BlockDefinition definition, string path)
    {
        var emission = definition.Light?.Emission ?? 0;
        if (emission > 15)
            throw new InvalidOperationException($"Block '{path}' has light.emission {emission}; expected 0..15.");
        if (definition.Light?.Natural == true && emission == 0)
            throw new InvalidOperationException(
                $"Block '{path}' sets light.natural but emits no light; light.natural needs light.emission > 0.");
        return emission;
    }

    /// <summary>The <c>flow.*</c> tuning, only legal on a fluid.</summary>
    internal static FlowTuning ParseFlow(BlockDefinition definition, string path)
    {
        var flow = definition.Flow;
        if (flow != null && !(definition.Fluid ?? false))
            throw new InvalidOperationException(
                $"Block '{path}' sets flow.* without fluid: true; flow tuning only applies to fluids.");
        var tickDivisor = flow?.TickDivisor ?? 1;
        if (tickDivisor is < 1 or > 8)
            throw new InvalidOperationException(
                $"Block '{path}' has flow.tickDivisor {tickDivisor}; expected 1..8.");
        var range = flow?.Range ?? 7;
        if (range is < 1 or > 7)
            throw new InvalidOperationException(
                $"Block '{path}' has flow.range {range}; expected 1..7 (the state byte holds levels 1..7).");
        if (flow?.Still == true && (flow.TickDivisor ?? flow.Range) != null)
            throw new InvalidOperationException(
                $"Block '{path}' has flow.still with a tickDivisor or a range; a still fluid never moves.");
        if (flow?.Still == true && (flow.HardensTo ?? flow.HardensTouching) != null)
            throw new InvalidOperationException($"Block '{path}' has flow.still with a hardening; a still fluid never changes.");
        if (flow?.Frays == true && flow.Still != true)
            throw new InvalidOperationException($"Block '{path}' has flow.frays without flow.still; a fluid that flows owns its levels.");
        var swimSpeed = flow?.SwimSpeed ?? 1f;
        if (!float.IsFinite(swimSpeed) || swimSpeed <= 0f || swimSpeed > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has flow.swimSpeed {flow?.SwimSpeed}; expected above 0, at most 1.");
        var glows = (definition.Light?.Emission ?? 0) > 0;
        if (glows && flow?.Wets == true)
            throw new InvalidOperationException($"Block '{path}' sets flow.wets on a glowing fluid: lava never wets.");
        var wets = (definition.Fluid ?? false) && (flow?.Wets ?? !glows);
        Vector3? eyeFog = null;
        if (flow?.EyeFog is { } fog)
        {
            if (fog.Length != 3 || fog.Any(c => !float.IsFinite(c) || c < 0f || c > 255f))
                throw new InvalidOperationException($"Block '{path}' has flow.eyeFog; expected [r, g, b] in 0..255.");
            eyeFog = new Vector3(fog[0], fog[1], fog[2]) / 255f;
        }
        return new FlowTuning(tickDivisor, range, swimSpeed, wets, eyeFog);
    }

    /// <summary>The <c>flow.waves</c> object, or null without one.</summary>
    internal static ShoreProfile? ParseWaves(BlockDefinition.WavesDefinition? waves, string path)
    {
        if (waves == null) return null;
        var profile = new ShoreProfile(Read(waves.Every, "every", 1f, 60f), Read(waves.From, "from", 1f, 6f),
            Read(waves.Approach, "approach", 0.2f, 60f), Read(waves.Reach, "reach", 0f, 2f), Read(waves.Wash, "wash", 0.2f, 60f),
            Read(waves.Height, "height", 0f, 0.25f), Read(waves.Foam, "foam", 0f, 1f),
            Read(waves.Climb, "climb", 0f, 2f),
            ReadPair(waves.Room, "room", 1f, 8f) ?? new Vector2(ShoreConfig.RoomNone, ShoreConfig.RoomFull),
            Read(waves.Thickness ?? 0f, "thickness", 0f, 0.25f), ReadMark(waves.Mark));
        if (profile.Approach + profile.Wash > profile.Every)
            throw new InvalidOperationException(
                $"Block '{path}' has flow.waves whose approach and wash take longer than every: a wave must be back before the next.");
        if (profile.Room.X >= profile.Room.Y)
            throw new InvalidOperationException($"Block '{path}' has flow.waves.room {profile.Room}; expected less room for none than for whole waves.");
        return profile;

        ShoreMark ReadMark(BlockDefinition.WaveMarkDefinition? mark)
        {
            var damp = ShoreMark.Damp;
            if (mark == null) return damp;
            var dry = ReadPair(mark.Dry, "mark.dry", 0.05f, 3f) ?? new Vector2(damp.DryFastest, damp.DrySlowest);
            var edge = ReadPair(mark.Edge, "mark.edge", 0f, 2f) ?? new Vector2(damp.Edge, damp.EdgeBlocks);
            var glow = Vector3.Zero;
            if (mark.Glow is { } color)
            {
                if (color.Length != 3 || color.Any(c => !float.IsFinite(c) || c < 0f || c > 255f))
                    throw new InvalidOperationException($"Block '{path}' has flow.waves.mark.glow; expected [r, g, b] in 0..255.");
                glow = ColorSpace.SrgbToLinear(new Vector3(color[0], color[1], color[2]) / 255f);
            }

            return new ShoreMark(dry.X, dry.Y, Read(edge.X, "mark.edge", 0f, 1f), Read(edge.Y, "mark.edge", 0.05f, 2f),
                Read(mark.Darken ?? damp.Darken, "mark.darken", 0f, 1f), Read(mark.Richness ?? damp.Richness, "mark.richness", -1f, 2f),
                Read(mark.Sheen ?? damp.Sheen, "mark.sheen", 0f, 1f), Read(mark.Film ?? 0f, "mark.film", 0f, 1f),
                glow, Read(mark.GlowShare ?? 0f, "mark.glowShare", 0f, 1f));
        }

        Vector2? ReadPair(float[]? value, string field, float least, float most) => value switch
        {
            null => null,
            { Length: 2 } => new Vector2(Read(value[0], field, least, most), Read(value[1], field, least, most)),
            _ => throw new InvalidOperationException($"Block '{path}' has flow.waves.{field}; expected two numbers."),
        };

        float Read(float? value, string field, float least, float most) =>
            value is { } v && v >= least && v <= most
                ? v
                : throw new InvalidOperationException($"Block '{path}' has flow.waves.{field} {value}; expected {least}..{most}.");
    }

    /// <summary>The <c>stackMax</c> / <c>stackSolidAt</c> pair, refusing the fluid and falls combinations a stack cannot honor.</summary>
    internal static StackLimits ParseStacking(BlockDefinition definition, bool fluid, bool falls, string path)
    {
        if (fluid && falls)
            throw new InvalidOperationException(
                $"Block '{path}' sets both fluid and falls: a fluid cell has no block to topple.");
        var stackMax = definition.StackMax ?? 0;
        if (definition.StackMax.HasValue && (stackMax < 2 || stackMax > 16))
            throw new InvalidOperationException(
                $"Block '{path}' has stackMax {stackMax}; expected 2..16.");
        if (stackMax >= 2 && fluid)
            throw new InvalidOperationException(
                $"Block '{path}' sets stackMax on a fluid: the state byte already holds its levels.");
        if (stackMax >= 2 && falls)
            throw new InvalidOperationException(
                $"Block '{path}' sets stackMax with falls: a toppled pile would lose its count.");
        var stackSolidAt = definition.StackSolidAt ?? 0;
        if (definition.StackSolidAt.HasValue && (stackMax < 2 || stackSolidAt < 1 || stackSolidAt > stackMax))
            throw new InvalidOperationException(
                $"Block '{path}' has stackSolidAt {stackSolidAt}; expected 1..stackMax on a stack block.");
        return new StackLimits(stackMax, stackSolidAt);
    }

    /// <summary>The <c>needsSupport</c> / <c>flowResistant</c> / <c>supportFullFace</c> flags. A fluid is never support-fragile (it is what pops those blocks).</summary>
    internal static SupportRules ParseSupport(BlockDefinition definition, bool fluid, bool falls, string path)
    {
        var needsSupport = !fluid && (definition.NeedsSupport ?? false);
        if (falls && needsSupport)
            throw new InvalidOperationException(
                $"Block '{path}' sets both falls and needsSupport: a falling block topples instead of popping.");
        var flowResistant = definition.FlowResistant ?? false;
        if (flowResistant && !needsSupport)
            throw new InvalidOperationException(
                $"Block '{path}' sets flowResistant without needsSupport: only a fragile block has a wash-away rule to opt out of.");
        var fullFace = definition.SupportFullFace ?? false;
        if (fullFace && !needsSupport)
            throw new InvalidOperationException(
                $"Block '{path}' sets supportFullFace without needsSupport: only a fragile block has a holder to be picky about.");
        return new SupportRules(needsSupport, flowResistant, fullFace);
    }

    /// <summary>State-dependent solidity (<c>stackSolidAt</c>) needs a non-solid block to switch on.</summary>
    internal static void ValidateStackSolidity(int stackSolidAt, bool solid, string path)
    {
        if (stackSolidAt > 0 && solid)
            throw new InvalidOperationException(
                $"Block '{path}' sets stackSolidAt on a solid block; state-dependent solidity needs solid: false.");
    }

    /// <summary>
    /// A placement only takes over a non-solid cell, so an always-solid block could never honor the
    /// flag: the author's intent cannot work, so it is a content error rather than an inert extra.
    /// </summary>
    internal static bool ParseReplaceableByPlacement(BlockDefinition definition, bool fluid, bool solid, string path)
    {
        var replaceable = !fluid && (definition.ReplaceableByPlacement ?? false);
        if (replaceable && solid)
            throw new InvalidOperationException(
                $"Block '{path}' sets replaceableByPlacement but is always solid; a placement only takes over a non-solid cell, so the flag needs solid: false.");
        return replaceable;
    }

    /// <summary>Movement speed, friction, pebble weight and footstep dust, with the fluid exclusions.</summary>
    internal static GroundTraits ParseGroundTraits(BlockDefinition definition, bool fluid, string path)
    {
        var movementSpeed = definition.MovementSpeed ?? 0f;
        if (!float.IsFinite(movementSpeed) || movementSpeed < 0f || movementSpeed > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has movementSpeed {definition.MovementSpeed}; expected 0..1.");
        if (movementSpeed > 0f && fluid)
            throw new InvalidOperationException(
                $"Block '{path}' sets movementSpeed on a fluid: swimming handles how fast a body moves through it.");

        var friction = definition.Friction ?? BlockType.DefaultFriction;
        if (!float.IsFinite(friction) || friction < 0f || friction > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has friction {definition.Friction}; expected 0..1.");

        var pebbleWeight = definition.PebbleWeight ?? 0f;
        if (!float.IsFinite(pebbleWeight) || pebbleWeight < 0f || pebbleWeight > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has pebbleWeight {definition.PebbleWeight}; expected 0..1.");
        // A fluid is never the ground beneath a pebble cell, like its other forced-off traits
        if (fluid) pebbleWeight = 0f;

        // Nor is it ground a footfall scuffs: a swimmer kicks up no dust
        if (fluid && definition.FootstepDust == true)
            throw new InvalidOperationException(
                $"Block '{path}' sets footstepDust on a fluid: nobody runs on a fluid, so it can never puff.");
        var footstepDust = definition.FootstepDust ?? false;

        var fallSpeed = definition.FallSpeed ?? 0f;
        if (!float.IsFinite(fallSpeed) || fallSpeed < 0f || fallSpeed > 50f)
            throw new InvalidOperationException(
                $"Block '{path}' has fallSpeed {definition.FallSpeed}; expected 0..50 blocks per second.");
        if (fallSpeed > 0f && movementSpeed <= 0f)
            throw new InvalidOperationException(
                $"Block '{path}' sets fallSpeed but no movementSpeed: only a block the body passes through can hold its fall.");

        return new GroundTraits(movementSpeed, friction, pebbleWeight, footstepDust, fallSpeed);
    }

    /// <summary>The block's <c>contactDamage</c>, or null when touching it is harmless. The effect's name is checked once
    /// the status effects are loaded (<see cref="ValidateContactEffects"/>).</summary>
    internal static ContactProfile? ParseContact(BlockDefinition definition, string path)
    {
        if (definition.ContactDamage is not { } contact) return null;
        if (!(contact.Damage is >= 0f and <= 100f) || contact.Damage != MathF.Floor(contact.Damage))
            throw new InvalidOperationException(
                $"Block '{path}' has contactDamage {contact.Damage}; expected a whole number in 0..100.");
        if (contact.Damage == 0f) return null;

        var seconds = contact.Seconds ?? ContactDamage.TickSeconds;
        if (!(seconds is >= 0.1f and <= 60f))
            throw new InvalidOperationException(
                $"Block '{path}' has contactDamage.seconds {contact.Seconds}; expected 0.1..60.");
        if (contact.EffectSeconds != null && (contact.Effect == null || !(contact.EffectSeconds is > 0f and <= 600f)))
            throw new InvalidOperationException(
                $"Block '{path}' has contactDamage.effectSeconds {contact.EffectSeconds}; expected above 0 and up to 600, beside an effect.");
        // Only what a body can be inside can be moved through
        if (contact.WhileMoving == true && (definition.Solid ?? true))
            throw new InvalidOperationException(
                $"Block '{path}' sets contactDamage.whileMoving but is solid: no body moves inside it.");
        return new ContactProfile((int)contact.Damage, seconds, contact.WhileMoving ?? false, contact.HurtsMobs ?? false,
            contact.Effect, contact.EffectSeconds);
    }

    /// <summary>The block's <c>hotGround</c>, 0 when it is cool to stand on.</summary>
    internal static float ParseHotGround(BlockDefinition definition, bool solid, string path)
    {
        if (definition.HotGround is not { } heat) return 0f;
        if (!(heat is > 0f and <= 100f))
            throw new InvalidOperationException(
                $"Block '{path}' has hotGround {heat}; expected above 0 and up to 100 damage a second.");
        if (!solid)
            throw new InvalidOperationException($"Block '{path}' sets hotGround but is not solid: no body stands on it.");
        return heat;
    }

    /// <summary>Matches every block's <c>contactDamage.effect</c> against the loaded status effects, so a typo fails
    /// content load naming the block.</summary>
    internal static void ValidateContactEffects()
    {
        foreach (var block in BlockType.ById)
            if (block?.Contact?.Effect is { } effect && !StatusEffectRegistry.Contains(effect))
                throw new InvalidOperationException(
                    $"Block '{block.Name}' applies unknown status effect '{effect}' on contact.");
    }

    /// <summary>The block's <c>hangsFromItself</c> flag: only a block hanging from the cell above can chain downward.</summary>
    internal static bool ParseHangsFromItself(BlockDefinition definition, bool supportAbove, string path)
    {
        if (definition.HangsFromItself != true) return false;
        if (!supportAbove)
            throw new InvalidOperationException(
                $"Block '{path}' sets hangsFromItself without support \"above\": only a hanging block chains downward.");
        return true;
    }

    /// <summary>The block's <c>hangsOrStands</c> flag, which a <c>lantern</c> implies: only a block that hangs from the
    /// cell above, with bit 0 of its state byte left for it (no stages, or its two looks).</summary>
    internal static bool ParseHangsOrStands(BlockDefinition definition, bool supportAbove, int stageCount, string path)
    {
        if (definition.Lantern) return true;
        if (definition.HangsOrStands != true) return false;
        if (!supportAbove || definition.HangsFromItself == true || stageCount is not (0 or 2))
            throw new InvalidOperationException(
                $"Block '{path}' sets hangsOrStands; it needs support \"above\", no hangsFromItself, and its hanging and standing look as its only stages.");
        return true;
    }

    /// <summary>The block's <c>bell</c> flag: its state byte holds the last stroke, so nothing else may.</summary>
    internal static bool ParseBell(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing, int stageCount,
        string path)
    {
        if (definition.Bell != true) return false;
        if (renderer != BlockRenderer.Model || horizontalFacing || stageCount > 0 || definition.Lantern
            || definition.HangsOrStands == true)
            throw new InvalidOperationException(
                $"Block '{path}' sets bell; it needs the model renderer and its state byte to itself (no facing, stages or hangsOrStands).");
        return true;
    }

    /// <summary>The block's <c>supportKin</c> family: only a support-fragile block is held by its kin.</summary>
    internal static string? ParseSupportKin(BlockDefinition definition, bool needsSupport, string path)
    {
        if (definition.SupportKin is null) return null;
        if (!needsSupport || definition.SupportKin.Length == 0)
            throw new InvalidOperationException(
                $"Block '{path}' sets supportKin '{definition.SupportKin}' without needsSupport, or empty: only a support-fragile block is held by its kin.");
        return definition.SupportKin;
    }

    /// <summary>
    /// The <c>randomTick.behavior</c> name as a <see cref="RandomTickKind"/>, checking which other
    /// <c>randomTick</c> fields that behavior needs (its block links resolve later, in
    /// <see cref="BlockLinkResolver"/>): <c>grassSpread</c>, <c>soak</c> and <c>farmland</c> need a <c>target</c> and a
    /// <c>becomes</c>, <c>growCrust</c> a <c>becomes</c> alone, <c>growDown</c> and <c>ripen</c> neither. <c>growDown</c> only fits a block hanging from the cell
    /// above (<c>support: "above"</c>), so each cell it grows is held by the one before; <c>farmland</c> keeps its
    /// moisture as its stage (dry 0, wet 1), so it needs two <c>stages</c>; <c>ripen</c> grows a <c>harvest</c> back.
    /// </summary>
    internal static RandomTickKind ParseRandomTick(BlockDefinition definition, bool supportAbove, string path)
    {
        if (definition.RandomTick is not { } tick) return RandomTickKind.None;
        var kind = tick.Behavior switch
        {
            "grassSpread" => RandomTickKind.GrassSpread,
            "soak" => RandomTickKind.Soak,
            "growDown" => RandomTickKind.GrowDown,
            "farmland" => RandomTickKind.Farmland,
            "ripen" => RandomTickKind.Ripen,
            "melt" => RandomTickKind.Melt,
            "growCrust" => RandomTickKind.GrowCrust,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has randomTick.behavior '{tick.Behavior}'; expected grassSpread, soak, growDown, farmland, ripen, melt or growCrust."),
        };
        if (kind == RandomTickKind.GrowCrust)
        {
            if (tick.Target != null || tick.Becomes == null)
                throw new InvalidOperationException(
                    $"Block '{path}' grows a crust by random tick; that takes a randomTick.becomes and no randomTick.target.");
            return kind;
        }
        var linked = kind is not (RandomTickKind.GrowDown or RandomTickKind.Ripen or RandomTickKind.Melt);
        if (linked && (tick.Target == null || tick.Becomes == null))
            throw new InvalidOperationException(
                $"Block '{path}' sets randomTick.behavior {tick.Behavior} without both randomTick.target and randomTick.becomes.");
        if (!linked && (tick.Target != null || tick.Becomes != null))
            throw new InvalidOperationException(
                $"Block '{path}' sets randomTick.target or randomTick.becomes, which {tick.Behavior} never reads.");
        if (kind == RandomTickKind.GrowDown && !supportAbove)
            throw new InvalidOperationException(
                $"Block '{path}' grows down by random tick without support \"above\": only a hanging block grows downward.");
        if (kind == RandomTickKind.Farmland && definition.Stages?.Length != 2)
            throw new InvalidOperationException(
                $"Block '{path}' is farmland by random tick without exactly two stages; its stage is its moisture (dry, wet).");
        if (kind == RandomTickKind.Ripen && definition.Harvest == null)
            throw new InvalidOperationException($"Block '{path}' ripens by random tick without a harvest to ripen toward.");
        if (kind == RandomTickKind.Melt && (definition.StackMax ?? 0) < 2 && definition.MeltsTo == null)
            throw new InvalidOperationException(
                $"Block '{path}' melts by random tick without stackMax layers to lose or a meltsTo to melt into.");
        return kind;
    }

    /// <summary>The <c>warms.radius</c>: 0 when the block names no <c>warms</c>, else 1..<see cref="ClimateConfig.MaxWarmRadius"/>
    /// (the climate probe scans no farther).</summary>
    internal static int ParseWarmRadius(BlockDefinition definition, string path)
    {
        if (definition.Warms is not { } warms) return 0;
        if (warms.Radius is not { } radius || radius < 1 || radius > ClimateConfig.MaxWarmRadius)
            throw new InvalidOperationException(
                $"Block '{path}' has warms.radius {warms.Radius}; expected 1..{ClimateConfig.MaxWarmRadius}.");
        return radius;
    }

    /// <summary>The <c>heatsWater</c> reach: 0 when omitted, else 1..<see cref="SimulationConfig.HeatsWaterReachLimit"/>, on a
    /// solid non-fluid block only (the water it heats stands over it).</summary>
    internal static byte ParseHeatsWater(BlockDefinition definition, bool solid, bool fluid, string path)
    {
        if (definition.HeatsWater is not { } reach) return 0;
        if (reach < 1 || reach > SimulationConfig.HeatsWaterReachLimit)
            throw new InvalidOperationException(
                $"Block '{path}' has heatsWater {reach}; expected 1..{SimulationConfig.HeatsWaterReachLimit}.");
        if (!solid || fluid)
            throw new InvalidOperationException($"Block '{path}' heats water but is not a solid block.");
        return (byte)reach;
    }

    /// <summary>The block's <c>climbable</c> flag: only a block the body can be inside (not solid, not a fluid) is climbed.</summary>
    internal static bool ParseClimbable(BlockDefinition definition, bool solid, bool fluid, string path)
    {
        if (definition.Climbable != true) return false;
        if (solid || fluid)
            throw new InvalidOperationException(
                $"Block '{path}' is climbable but solid or a fluid: a body climbs only a block it can be inside.");
        return true;
    }

    /// <summary>
    /// The <c>softLanding</c> and <c>sink</c> flags. A sink layer is cut off the top of a plain
    /// full-cell collider, so it is refused on anything that collides by another shape or not at
    /// all (a fluid, a non-solid or pass-through block, a stack, tree wood, a hitbox collider), and
    /// on a bounce block, whose spring would fight the slow sink.
    /// </summary>
    internal static BodySurface ParseBodySurface(BlockDefinition definition, BlockRenderer renderer, bool fluid,
        bool solid, float movementSpeed, bool collidesByHitbox, int stackMax, string path)
    {
        if (fluid && definition.SoftLanding == true)
            throw new InvalidOperationException(
                $"Block '{path}' sets softLanding on a fluid: a body never lands on a fluid.");

        var sink = definition.Sink ?? 0f;
        if (!float.IsFinite(sink) || sink < 0f || sink > SinkLayer.MaxSink)
            throw new InvalidOperationException(
                $"Block '{path}' has sink {definition.Sink}; expected 0..{SinkLayer.MaxSink}.");
        if (sink > 0f && (fluid || !solid || movementSpeed > 0f || collidesByHitbox || stackMax > 0
                          || renderer == BlockRenderer.TreeWood || definition.Bounce == true))
            throw new InvalidOperationException(
                $"Block '{path}' sets sink but is not a plain solid full-cell collider (a fluid, non-solid, pass-through, stack, tree wood, hitbox collider or bounce block); the soft layer is cut off the top of a whole solid cell.");

        return new BodySurface(sink, definition.SoftLanding ?? false);
    }

    /// <summary>The block's <c>hardness</c>, 0 or more.</summary>
    internal static float ParseHardness(BlockDefinition definition, string path)
    {
        var hardness = definition.Hardness ?? BlockType.DefaultHardness;
        if (!float.IsFinite(hardness) || hardness < 0f)
            throw new InvalidOperationException(
                $"Block '{path}' has hardness {definition.Hardness}; expected 0 or more.");
        return hardness;
    }

    /// <summary>The <c>targetable</c> flag: false only on a block that does not collide and has no item, since nothing
    /// could ever stand on, mine or pick it.</summary>
    internal static bool ParseTargetable(BlockDefinition definition, bool solid, string path)
    {
        var targetable = definition.Targetable ?? true;
        if (!targetable && (solid || definition.HasItem != false))
            throw new InvalidOperationException(
                $"Block '{path}' sets targetable false but collides or has an item; an untargetable block is passed through.");
        return targetable;
    }

    /// <summary>The <c>bladeFactor</c>: how many times faster a bladed item cuts the block, 1 when omitted.</summary>
    internal static float ParseBladeFactor(BlockDefinition definition, string path)
    {
        var factor = definition.BladeFactor ?? 1f;
        if (!float.IsFinite(factor) || factor < 1f || factor > 20f)
            throw new InvalidOperationException(
                $"Block '{path}' has bladeFactor {definition.BladeFactor}; expected 1..20.");
        return factor;
    }

    /// <summary>The <c>waspNest</c>: how many wasps live in the block, or null for no part of a nest.</summary>
    internal static int? ParseWaspNest(BlockDefinition definition, string path)
    {
        if (definition.WaspNest is < 0 or > 8)
            throw new InvalidOperationException($"Block '{path}' has waspNest {definition.WaspNest}; expected 0..8.");
        return definition.WaspNest;
    }

    /// <summary>The <c>hatch</c>: what the block hatches when it breaks, or null. The entity name is checked against the
    /// loaded entities later (<see cref="EntityLoader.ValidateHatches"/>).</summary>
    internal static HatchProfile? ParseHatch(BlockDefinition definition, string path)
    {
        if (definition.Hatch is not { } hatch) return null;
        if (string.IsNullOrWhiteSpace(hatch.Entity))
            throw new InvalidOperationException($"Block '{path}' has a hatch without an entity.");
        var min = hatch.Min ?? 1;
        var max = hatch.Max ?? min;
        if (min < 1 || max < min || max > 8)
            throw new InvalidOperationException($"Block '{path}' hatches {min}..{max}; expected 1..8 with min at most max.");
        return new HatchProfile(hatch.Entity, min, max);
    }

    /// <summary>The <c>requiresTool</c> gate and its <c>tools</c> tag table (null when none is listed).</summary>
    internal static (bool RequiresTool, IReadOnlyDictionary<string, float>? Tools) ParseTools(
        BlockDefinition definition, string path)
    {
        var requiresTool = definition.RequiresTool ?? false;
        IReadOnlyDictionary<string, float>? tools = null;
        if (definition.Tools is { Count: > 0 } authoredTools)
        {
            var table = new Dictionary<string, float>(authoredTools.Count, StringComparer.Ordinal);
            foreach (var (tag, required) in authoredTools)
            {
                if (string.IsNullOrWhiteSpace(tag))
                    throw new InvalidOperationException($"Block '{path}' has a tools entry with no tag name.");
                if (!float.IsFinite(required) || required < 0f)
                    throw new InvalidOperationException(
                        $"Block '{path}' has tools.{tag} {required}; expected 0 or more.");
                table[tag] = required;
            }
            tools = table;
        }
        if (requiresTool && tools == null)
            Log.Warn($"Block '{path}' sets requiresTool but lists no tools; the gate is inert and any tool mines it.");
        return (requiresTool, tools);
    }
}
