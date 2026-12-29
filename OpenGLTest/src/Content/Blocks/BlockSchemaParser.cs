using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Models;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Graphics;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Content.Blocks;

/// <summary>Reads and validates the shape-related fields of a block's JSON (material, flame, facing and support, multiblock size, pane, facingFromLook, open, tree wood, collidesByHitbox and hitboxes), each error naming the block file.</summary>
internal static class BlockSchemaParser
{
    /// <summary>
    /// Reads a block's <c>material</c> object, or null when it declared none. Every field is
    /// range-checked here rather than clamped in the shader, so a typo names its file at startup
    /// instead of quietly rendering wrong.
    /// </summary>
    /// <summary>
    /// Reads a block's <c>emissive</c>: a bare strength (<c>1.5</c>) that lights every face tile, or
    /// <c>{"strength": 1.5, "tiles": ["..."]}</c> naming the tiles that glow (checked against the block's
    /// faces once the atlas is known, in <see cref="TileMaterials.Build"/>). Null when omitted.
    /// </summary>
    internal static BlockEmissive? ParseEmissive(JsonElement element, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Undefined or JsonValueKind.Null:
                return null;
            case JsonValueKind.Number:
                return new BlockEmissive(ParseEmissiveStrength(element.GetDouble(), path), null);
            case JsonValueKind.Object:
                if (!element.TryGetProperty("strength", out var strength) || strength.ValueKind != JsonValueKind.Number)
                    throw new InvalidOperationException($"Block '{path}' has an emissive object without a numeric 'strength'.");
                string[]? tiles = null;
                if (element.TryGetProperty("tiles", out var list))
                {
                    if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
                        throw new InvalidOperationException($"Block '{path}' has emissive.tiles that is not a non-empty array of tile names.");
                    tiles = [.. list.EnumerateArray().Select(t => t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } s
                        ? s
                        : throw new InvalidOperationException($"Block '{path}' has an emissive tile that is not a tile name."))];
                }
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name is not ("strength" or "tiles"))
                        throw new InvalidOperationException($"Block '{path}' has an unknown emissive field '{property.Name}'.");
                }
                return new BlockEmissive(ParseEmissiveStrength(strength.GetDouble(), path), tiles);
            default:
                throw new InvalidOperationException(
                    $"Block '{path}' has emissive {element}; expected a strength or {{\"strength\", \"tiles\"}}.");
        }
    }

    /// <summary>One emissive strength (a block's, an item's or an entity's): above 0 and at most
    /// <see cref="BlockEmissive.MaxStrength"/>, or the load fails naming <paramref name="path"/>.</summary>
    internal static float ParseEmissiveStrength(double value, string path)
    {
        if (!double.IsFinite(value) || value <= 0 || value > BlockEmissive.MaxStrength)
            throw new InvalidOperationException(
                $"'{path}' has emissive strength {value}; expected above 0 and at most {BlockEmissive.MaxStrength}.");
        return (float)value;
    }

    internal static TileMaterial? ParseMaterial(BlockDefinition.MaterialDefinition? definition, string path)
    {
        if (definition == null) return null;

        var metallic = definition.Metallic ?? 0f;
        if (!float.IsFinite(metallic) || metallic < 0f || metallic > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has material.metallic {definition.Metallic}; expected 0..1.");

        var roughness = definition.Roughness ?? 1f;
        if (!float.IsFinite(roughness) || roughness <= 0f || roughness > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has material.roughness {definition.Roughness}; expected a positive value up to 1.");

        var normalStrength = definition.NormalStrength ?? 1f;
        if (!float.IsFinite(normalStrength) || normalStrength < 0f || normalStrength > 4f)
            throw new InvalidOperationException(
                $"Block '{path}' has material.normalStrength {definition.NormalStrength}; expected 0..4.");

        return new TileMaterial(metallic, roughness, normalStrength);
    }

    /// <summary>
    /// Reads a block's <c>flame</c>: three numbers in 0..16 model units, legal only on the
    /// <c>model</c> renderer (a procedural emitter has no authored head to burn on). A
    /// <c>facing: "horizontal"</c> block's point is authored facing north and pre-turned to all four
    /// facings exactly like its model (<see cref="HorizontalFacing.RotatePoint"/>); any other block
    /// keeps the one point. Returned in cell-local 0..1, or null when the block declares none.
    /// </summary>
    internal static Vector3[]? ParseFlame(BlockDefinition definition, BlockRenderer renderer, string path) =>
        ParseModelPoint(definition.Flame, "flame", definition, renderer, path);

    /// <summary>Reads a sign's <c>signFace</c>, a point like <see cref="ParseFlame"/>'s, always one per facing: a sign
    /// needs <c>facing: "horizontal"</c>, since its writing is on its front. Null when the block is no sign.</summary>
    internal static Vector3[]? ParseSignFace(BlockDefinition definition, BlockRenderer renderer, string path)
    {
        if (definition.SignFace != null && definition.Facing != "horizontal")
            throw new InvalidOperationException($"Block '{path}' sets signFace without facing: \"horizontal\".");
        return ParseModelPoint(definition.SignFace, "signFace", definition, renderer, path);
    }

    // A point authored on the block's model, turned to each facing of a facing block
    private static Vector3[]? ParseModelPoint(float[]? values, string field, BlockDefinition definition,
        BlockRenderer renderer, string path)
    {
        if (values == null) return null;
        if (renderer != BlockRenderer.Model)
            throw new InvalidOperationException(
                $"Block '{path}' sets {field} on renderer '{definition.Renderer}'; only a model block has an authored shape to put it on.");
        if (values.Length != 3 || !Array.TrueForAll(values, v => float.IsFinite(v) && v >= 0f && v <= 16f))
            throw new InvalidOperationException(
                $"Block '{path}' has {field} [{string.Join(", ", values)}]; expected three numbers in 0..16 model units.");

        var point = new Vector3(values[0], values[1], values[2]) / 16f;
        if (definition.Facing != "horizontal")
            return [point];
        return
        [
            point,
            HorizontalFacing.RotatePoint(point, 1, 1f),
            HorizontalFacing.RotatePoint(point, 2, 1f),
            HorizontalFacing.RotatePoint(point, 3, 1f),
        ];
    }

    /// <summary>
    /// Reads a block's <c>facing</c> and <c>support</c>. A facing lives in the state byte, so it is
    /// refused wherever something else owns that byte (a fluid's level, a stack's count, a falling
    /// cube that would lose it) and on any renderer but <c>model</c> (a multiblock carries its own
    /// facing); <c>support</c> means nothing without <c>needsSupport</c>, and <c>"attached"</c>
    /// hangs off the cell behind the front, so it needs a facing to name that front.
    /// </summary>
    internal static (bool HorizontalFacing, bool SupportAttached) ParseFacingAndSupport(BlockDefinition definition,
        BlockRenderer renderer, bool fluid, bool falls, int stackMax, bool needsSupport, string path) =>
        ParseFacingAndSupport(definition, renderer, fluid, falls, stackMax, needsSupport, path, out _);

    /// <summary>
    /// <see cref="ParseFacingAndSupport(BlockDefinition, BlockRenderer, bool, bool, int, bool, string)"/>,
    /// also reporting <c>support: "above"</c> (<paramref name="supportAbove"/>): a block hanging from
    /// the cell over it (a lantern), which needs no facing.
    /// </summary>
    internal static (bool HorizontalFacing, bool SupportAttached) ParseFacingAndSupport(BlockDefinition definition,
        BlockRenderer renderer, bool fluid, bool falls, int stackMax, bool needsSupport, string path,
        out bool supportAbove)
    {
        var facing = definition.Facing switch
        {
            null => false,
            "horizontal" => true,
            "any" => ParseFacesAny(definition, renderer, needsSupport, path),
            _ => throw new InvalidOperationException(
                $"Block '{path}' has unknown facing '{definition.Facing}'; expected horizontal or any."),
        };
        switch (facing)
        {
            case true when renderer is not (BlockRenderer.Model or BlockRenderer.Beam):
                throw new InvalidOperationException(
                    $"Block '{path}' sets facing on renderer '{definition.Renderer}'; only a model or beam block turns by the state byte.");
            case true when fluid || falls || stackMax >= 2:
                throw new InvalidOperationException(
                    $"Block '{path}' sets facing with fluid, falls or stackMax; each of those owns the state byte the facing lives in.");
        }

        var attached = definition.Support switch
        {
            null or "below" or "above" => false,
            "attached" => true,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has unknown support '{definition.Support}'; expected below, above or attached."),
        };
        supportAbove = definition.Support == "above";
        if (definition.Support != null && !needsSupport)
            throw new InvalidOperationException(
                $"Block '{path}' sets support without needsSupport; only a support-fragile block is held up by anything.");
        if (attached && !facing)
            throw new InvalidOperationException(
                $"Block '{path}' sets support: \"attached\" without facing: \"horizontal\"; the attached face is the one behind its front.");
        return (facing, attached);
    }

    // A block mounted on any face (facing: "any") keeps that face in its state byte and is held by the cell behind it, so
    // nothing else may own the byte or name its holder. It is no horizontal facing block, hence the false.
    private static bool ParseFacesAny(BlockDefinition definition, BlockRenderer renderer, bool needsSupport, string path)
    {
        if (renderer != BlockRenderer.Model || !needsSupport || definition.Support != null || definition.SupportBlock != null
            || definition.Stages != null || definition.Open != null || definition.StackMax != null || definition.Fluid == true
            || definition.Falls == true || definition.WallBlock != null || definition.Lantern)
            throw new InvalidOperationException(
                $"Block '{path}' sets facing: \"any\"; it takes a plain model block with needsSupport whose state byte and holder nothing else names.");
        return false;
    }

    /// <summary>
    /// Validates a <c>pane</c> block: its shape comes from its neighbors (<see cref="PaneShape"/>),
    /// so it declares no hitbox, and its state byte stays free, so it is no fluid, falling block,
    /// stack or support-fragile block either (a pane stands on its own like glass).
    /// </summary>
    internal static void ValidatePane(BlockDefinition definition, string path)
    {
        if (definition.Hitbox.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            throw new InvalidOperationException(
                $"Block '{path}' declares a hitbox on renderer \"pane\"; its boxes follow its arms.");
        if ((definition.Fluid ?? false) || (definition.Falls ?? false) || definition.StackMax.HasValue
            || (definition.NeedsSupport ?? false))
            throw new InvalidOperationException(
                $"Block '{path}' uses renderer \"pane\" with fluid, falls, stackMax or needsSupport; a pane is a plain standing block.");
    }

    /// <summary>
    /// Reads a block's <c>facingFromLook</c>: a placement that faces the block along the player's
    /// look needs a facing to write, and an attached block's facing already names its wall.
    /// </summary>
    internal static bool ParseFacingFromLook(BlockDefinition definition, bool horizontalFacing, bool supportAttached,
        string path)
    {
        if (!(definition.FacingFromLook ?? false)) return false;
        if (!horizontalFacing)
            throw new InvalidOperationException(
                $"Block '{path}' sets facingFromLook without facing: \"horizontal\"; the look has no facing to turn.");
        if (supportAttached)
            throw new InvalidOperationException(
                $"Block '{path}' sets facingFromLook with support: \"attached\"; an attached block faces away from its wall.");
        return true;
    }

    /// <summary>
    /// Reads a block's <c>facesViewer</c>: it turns the look-derived facing a half turn, so it needs
    /// <c>facingFromLook</c> to have a look facing to turn.
    /// </summary>
    internal static bool ParseFacesViewer(BlockDefinition definition, bool facingFromLook, string path)
    {
        if (!(definition.FacesViewer ?? false)) return false;
        if (!facingFromLook)
            throw new InvalidOperationException($"Block '{path}' sets facesViewer without facingFromLook.");
        return true;
    }

    // A squared timber's stages: upright, along Z, along X (Placement.LogState)
    private const int AxisStages = 3;

    /// <summary>
    /// Reads a block's <c>axisFromFace</c>: it picks a log's axis, so it needs tree wood, a horizontal facing or one
    /// stage for each axis to carry one.
    /// </summary>
    internal static bool ParseAxisFromFace(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing,
        int stageCount, string path)
    {
        if (!(definition.AxisFromFace ?? false)) return false;
        if (renderer != BlockRenderer.TreeWood && !horizontalFacing && stageCount != AxisStages)
            throw new InvalidOperationException(
                $"Block '{path}' sets axisFromFace without renderer \"tree_wood\", facing: \"horizontal\" or {AxisStages} stages (upright, along Z, along X); it has no axis to turn.");
        return true;
    }

    /// <summary>
    /// Reads a block's <c>open</c> object: its open boxes, or null for a block that does not open.
    /// The open bit shares the state byte with the facing, so an openable block needs one, and
    /// both the open model and the open boxes must be written.
    /// </summary>
    internal static BlockHitbox[]? ParseOpen(BlockDefinition definition, bool horizontalFacing, string path)
    {
        if (definition.Open is not { } open) return null;
        if (!horizontalFacing)
            throw new InvalidOperationException(
                $"Block '{path}' declares an open object without facing: \"horizontal\"; the open bit sits beside the facing.");
        if (open.Model.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            throw new InvalidOperationException($"Block '{path}' declares an open object without a model.");
        return ParseHitboxes(open.Hitbox, path)
               ?? throw new InvalidOperationException($"Block '{path}' declares an open object without a hitbox.");
    }

    /// <summary>Reads <c>open.hinge</c>: whether the block is side-hinged (<c>"side"</c>, a door). Anything else
    /// but an omitted field throws naming the file.</summary>
    internal static bool ParseSideHinged(BlockDefinition definition, string path) => definition.Open?.Hinge switch
    {
        null => false,
        "side" => true,
        var other => throw new InvalidOperationException(
            $"Block '{path}' has open.hinge \"{other}\"; the only hinge is \"side\"."),
    };

    /// <summary>
    /// Reads what a multiblock anchor's structure is made of: the shape its <c>multiblock.layers</c> draw
    /// (<see cref="MultiblockPlan.Parse"/>), else the cube of <c>multiblock.source</c> with <c>multiblock.size</c> cells an
    /// edge (<see cref="MultiblockShape.DefaultSize"/> when omitted). Both at once, or a shape either refuses (one longer
    /// than the state byte's two bits per offset hold), throws naming the file. Null for a block that is not an anchor.
    /// </summary>
    internal static MultiblockPlan? ParseMultiblockPlan(BlockDefinition.MultiblockDefinition? definition, string path)
    {
        if (definition == null) return null;
        if (definition.Layers != null ? definition.Source != null || definition.Size != null : definition.Key != null)
            throw new InvalidOperationException(
                $"Block '{path}' has a multiblock object that mixes its two forms; it is a cube (source, size) or drawn (layers, key).");
        try
        {
            return definition.Layers is { } layers
                ? MultiblockPlan.Parse(layers, definition.Key)
                : MultiblockPlan.Cube(definition.Size ?? MultiblockShape.DefaultSize, definition.Source);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a multiblock object with {e.Message}", e);
        }
    }

    /// <summary>The cube edge a kiln's or a bloomery's layout is looked up by; 0 for a block that is no multiblock. Their
    /// models are cubes, so one on any other shape throws naming the file.</summary>
    internal static int HearthEdge(BlockDefinition definition, MultiblockPlan? plan, string path)
    {
        if (plan == null || (definition.Kiln == null && definition.Bloomery == null)) return 0;
        // The electric furnace is a hearth with a cabinet beside it, and has a layout of its own
        if (definition.Electric != null && plan.Size == KilnLayout.Electric.Volume) return KilnLayout.Electric.VolumeSize;
        if (plan.Size != VolumeSize.Cube(plan.Size.X))
            throw new InvalidOperationException(
                $"Block '{path}' is a kiln or a bloomery of {plan.Size} cells, but their layouts are cubes.");
        return plan.Size.X;
    }

    /// <summary>
    /// Reads a multiblock anchor's <c>multiblock.boxes</c> into the per-cell shape table
    /// (<see cref="MultiblockBoxes.Build"/>); null when the anchor declares none. A box outside the
    /// volume or a cell left without a box throws naming the file.
    /// </summary>
    internal static BlockHitbox[][][]? ParseMultiblockBoxes(BlockDefinition.MultiblockDefinition? definition,
        MultiblockPlan? plan, string path)
    {
        if (definition == null || plan == null) return null;
        var boxes = ParseHitboxes(definition.Boxes, path, plan.Size.Largest, "multiblock.boxes");
        if (boxes == null) return null;
        try
        {
            return MultiblockBoxes.Build(boxes, plan);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has multiblock.boxes with {e.Message}");
        }
    }

    /// <summary>
    /// Reads a kiln anchor's <c>kiln</c> object into its <see cref="KilnProfile"/>: omitted
    /// fields take the plain kiln's (fuel cap 4, speed 1, no alloying), and a fuel cap or melt
    /// speed <see cref="KilnProfile.Create"/> refuses throws naming the file. The layout is the
    /// one of the anchor's <paramref name="multiblockSize"/> (<see cref="KilnLayout.ForSize"/>),
    /// and a size no kiln model exists for throws too; a block with no multiblock (0) keeps the
    /// default, since the renderer check refuses it anyway. Null for a block that is not a kiln.
    /// </summary>
    /// <summary>Reads a block's <c>power</c> object (plans/TODO.md P-19, P-21): its kind and, for a source, its output and
    /// capacity, for a machine what it does, its seconds a unit and its draw; a power block must turn about an axis
    /// (<c>axisFromFace</c>). Null for none; anything it refuses throws naming the file.</summary>
    internal static PowerProfile? ParsePower(BlockDefinition.PowerDefinition? definition, bool axisFromFace, string path)
    {
        if (definition == null) return null;
        if (!axisFromFace)
            throw new InvalidOperationException(
                $"Block '{path}' has a power object without facing: \"horizontal\" and axisFromFace (or the multiblock renderer); it has no axis to turn about.");
        var kind = definition.Kind switch
        {
            "shaft" => PowerKind.Shaft,
            "crank" => PowerKind.Crank,
            "water_wheel" => PowerKind.WaterWheel,
            "windmill" => PowerKind.Windmill,
            "steam_engine" => PowerKind.SteamEngine,
            "machine" => PowerKind.Machine,
            "gearbox" => PowerKind.Gearbox,
            "clutch" => PowerKind.Clutch,
            "hub" => PowerKind.Hub,
            "motor" => PowerKind.Motor,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has power.kind '{definition.Kind}'; expected shaft, crank, water_wheel, windmill, steam_engine, machine, gearbox, clutch, hub or motor."),
        };
        var profile = new PowerProfile(kind, definition.Output ?? 0f, ParseMachine(definition, kind, path),
            definition.Seconds ?? 0f, definition.Capacity ?? 0f, definition.Draw ?? 0f);
        ValidateLoad(profile, definition, path);
        if (profile.IsSource && !(profile.Output > 0f && profile.Output <= PowerProfile.MaxOutput))
            throw new InvalidOperationException(
                $"Block '{path}' has power.output {definition.Output}; a source gives above 0 and at most {PowerProfile.MaxOutput}.");
        if (!profile.IsSource && definition.Output != null)
            throw new InvalidOperationException($"Block '{path}' gives power.output, but only a crank, a water wheel or a windmill gives power.");
        var works = MachineKinds.HasRecipes(profile.Machine) || profile.Machine == MachineKind.Hammer;
        if (works && !(profile.Seconds > 0f))
            throw new InvalidOperationException($"Block '{path}' has power.seconds {definition.Seconds}; a machine that works units takes above 0.");
        if (!works && definition.Seconds != null)
            throw new InvalidOperationException($"Block '{path}' gives power.seconds, but the machine works no units.");
        return profile;
    }

    // A source carries a capacity and a machine puts a draw on its network, each above 0; nothing else gives either
    private static void ValidateLoad(PowerProfile profile, BlockDefinition.PowerDefinition definition, string path)
    {
        if (profile.IsSource != (definition.Capacity != null))
            throw new InvalidOperationException(
                $"Block '{path}': a crank, a water wheel or a windmill, and only one, gives power.capacity.");
        var machine = profile.Kind == PowerKind.Machine;
        if (machine != (definition.Draw != null))
            throw new InvalidOperationException($"Block '{path}': a machine, and only one, gives power.draw.");
        var load = profile.IsSource ? profile.Capacity : profile.Draw;
        if ((profile.IsSource || machine) && !(load > 0f && load <= PowerProfile.MaxLoad))
            throw new InvalidOperationException(
                $"Block '{path}' has a power capacity or draw of {load}; expected above 0 and at most {PowerProfile.MaxLoad}.");
    }

    // A machine names what it does; nothing else may
    private static MachineKind ParseMachine(BlockDefinition.PowerDefinition definition, PowerKind kind, string path)
    {
        if (kind != PowerKind.Machine)
            return definition.Machine == null ? MachineKind.None
                : throw new InvalidOperationException($"Block '{path}' gives power.machine, but its kind is no machine.");
        return definition.Machine switch
        {
            "crush" => MachineKind.Crush,
            "saw" => MachineKind.Saw,
            "bellows" => MachineKind.Bellows,
            "wash" => MachineKind.Wash,
            "hammer" => MachineKind.Hammer,
            "assemble" => MachineKind.Assemble,
            "drive" => MachineKind.Drive,
            "coil" => MachineKind.Coil,
            "cut" => MachineKind.Cut,
            "dynamo" => MachineKind.Dynamo,
            _ => throw new InvalidOperationException(
                $"Block '{path}' has power.machine '{definition.Machine}'; expected crush, saw, bellows, wash, hammer, assemble, drive, coil, cut or dynamo."),
        };
    }

    internal static KilnProfile? ParseKiln(BlockDefinition.KilnDefinition? definition, string path,
        int multiblockSize = MultiblockShape.DefaultSize)
    {
        if (definition == null) return null;
        KilnProfile profile;
        try
        {
            profile = KilnProfile.Create(
                definition.FuelCap ?? KilnProfile.Default.FuelCap,
                definition.MeltSpeed ?? KilnProfile.Default.MeltSpeed,
                definition.CanAlloy ?? KilnProfile.Default.CanAlloy);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a kiln object with {e.Message}", e);
        }
        var bakeSpeed = definition.BakeSpeed ?? 1f;
        if (!(bakeSpeed > 0f && bakeSpeed <= KilnProfile.MaxMeltSpeed))
            throw new InvalidOperationException($"Block '{path}' has kiln.bakeSpeed {bakeSpeed}; expected above 0 and at most {KilnProfile.MaxMeltSpeed}.");
        var bakeCap = definition.BakeCap ?? 0;
        if (bakeCap is < 0 or > KilnProfile.MaxFuelCap)
            throw new InvalidOperationException($"Block '{path}' has kiln.bakeCap {bakeCap}; expected 0..{KilnProfile.MaxFuelCap}.");
        var vesselMl = definition.VesselMl ?? 0;
        if (vesselMl is < 0 or > 100000)
            throw new InvalidOperationException($"Block '{path}' has kiln.vesselMl {vesselMl}; expected 0..100000.");
        if (profile.CanAlloy != vesselMl > 0)
            throw new InvalidOperationException(
                $"Block '{path}' has a kiln whose canAlloy and vesselMl disagree: an alloying kiln is a smeltery, its own vessel, and only it is.");
        profile = profile with
        {
            FuelTag = definition.Fuels, BakeSpeed = bakeSpeed, BakeCap = bakeCap, ReheatCap = ParseReheatCap(definition.ReheatCap, path), VesselMl = vesselMl, Boiler = definition.Boiler ?? false,
            Carburize = ParseCarburize(definition.Carburize, profile.CanAlloy, multiblockSize, path),
            LiquidName = definition.Liquid, LiquidCapMl = definition.LiquidMl ?? 0,
        };
        if ((profile.LiquidName == null) != (profile.LiquidCapMl == 0) || profile.LiquidCapMl is < 0 or > CokeOvenProfile.MaxTankMl)
            throw new InvalidOperationException(
                $"Block '{path}' has kiln.liquid '{definition.Liquid}' and kiln.liquidMl {definition.LiquidMl}; a tank needs both, 1..{CokeOvenProfile.MaxTankMl} ml.");

        // A kiln that is no multiblock is a one-cell stove
        if (multiblockSize == 0) return profile with { Layout = KilnLayout.Stove };
        var layout = KilnLayout.ForSize(multiblockSize)
            ?? throw new InvalidOperationException(
                $"Block '{path}' is a kiln of multiblock.size {multiblockSize}, but kiln models exist only for sizes {string.Join(", ", KilnLayout.All.Select(l => l.VolumeSize))}.");
        return profile with { Layout = layout };
    }

    // How many cold metal pieces a kiln's or a bloomery's fire heats at once
    private static int ParseReheatCap(int? cap, string path) => cap switch
    {
        null => 0,
        >= 0 and <= KilnProfile.MaxFuelCap => cap.Value,
        _ => throw new InvalidOperationException($"Block '{path}' has reheatCap {cap}; expected 0..{KilnProfile.MaxFuelCap}."),
    };

    /// <summary>Reads a smeltery's <c>kiln.carburize</c> object into its <see cref="CarburizeProfile"/>; only a smeltery
    /// (<paramref name="smeltery"/>) may carburize. Null for none; anything it refuses throws naming the file.</summary>
    private static CarburizeProfile? ParseCarburize(BlockDefinition.CarburizeDefinition? definition, bool smeltery,
        int multiblockSize, string path)
    {
        if (definition == null) return null;
        if (!smeltery)
            throw new InvalidOperationException($"Block '{path}' carburizes but is no smeltery (canAlloy with a vesselMl).");
        try
        {
            return CarburizeProfile.Create(ResolveItemName(definition.Input, "kiln.carburize.input", path),
                ResolveItemName(definition.Carburizer, "kiln.carburize.carburizer", path),
                ResolveItemName(definition.Result, "kiln.carburize.result", path),
                definition.Seconds ?? 0f, definition.Cap ?? 0, ParseTuyeres(definition.Tuyeres, path), multiblockSize)
                with { Fitting = ParseFitting(definition.Fitting, "kiln.carburize.fitting", path) };
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a kiln.carburize object with {e.Message}", e);
        }
    }

    /// <summary>Reads a <c>fitting</c> object (<paramref name="field"/> names it in errors): a registered item and a
    /// hint that is not blank. Null for none.</summary>
    internal static StationFitting? ParseFitting(BlockDefinition.FittingDefinition? definition, string field, string path)
    {
        if (definition == null) return null;
        var item = ResolveItemName(definition.Item, field + ".item", path);
        if (string.IsNullOrWhiteSpace(definition.Hint))
            throw new InvalidOperationException($"Block '{path}' has a {field} with no hint; say where the part is found.");
        return new StationFitting(item, definition.Hint);
    }

    // A tuyeres list: every entry an [x, y, z] cell
    private static (int X, int Y, int Z)[] ParseTuyeres(int[][]? tuyeres, string path) =>
        (tuyeres ?? []).Select(t => t is { Length: 3 }
            ? (t[0], t[1], t[2])
            : throw new InvalidOperationException($"Block '{path}' has a tuyeres entry that is not [x, y, z].")).ToArray();

    /// <summary>Reads a bloomery anchor's <c>bloomery</c> object into its <see cref="BloomeryProfile"/>: omitted fields
    /// take the defaults and a cap <see cref="BloomeryProfile.Create"/> refuses throws naming the file. Null for a
    /// block that is not a bloomery.</summary>
    internal static BloomeryProfile? ParseBloomery(BlockDefinition.BloomeryDefinition? definition, int multiblockSize,
        string path)
    {
        if (definition == null) return null;
        var tuyeres = ParseTuyeres(definition.Tuyeres, path);
        try
        {
            return BloomeryProfile.Create(definition.OreCap ?? BloomeryProfile.DefaultOreCap,
                definition.FuelCap ?? BloomeryProfile.DefaultFuelCap,
                ResolveItemName(definition.Ore, "bloomery.ore", path),
                ResolveItemName(definition.Bloom, "bloomery.bloom", path),
                tuyeres, multiblockSize) with { FuelTag = definition.Fuels, ReheatCap = ParseReheatCap(definition.ReheatCap, path) };
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a bloomery object with {e.Message}", e);
        }
    }

    /// <summary>Reads a coke oven anchor's <c>cokeOven</c> object into its <see cref="CokeOvenProfile"/>; anything it
    /// refuses, or a structure its model does not fit, throws naming the file. Null for a block that is no coke
    /// oven.</summary>
    internal static CokeOvenProfile? ParseCokeOven(BlockDefinition.CokeOvenDefinition? definition, MultiblockPlan? plan, string path)
    {
        if (definition == null) return null;
        if (plan?.Size != CokeOvenLayout.Volume)
            throw new InvalidOperationException($"Block '{path}' is a coke oven of {plan?.Size} cells, but its layout is {CokeOvenLayout.Volume}.");
        try
        {
            return CokeOvenProfile.Create(definition.LoadCap, definition.FuelCap, definition.KindleSeconds, definition.Liquid, definition.TankMl);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a cokeOven object with {e.Message}", e);
        }
    }

    /// <summary>A required block or item name of a block's object, resolved to its shared id; a missing or unknown
    /// name throws naming the file and the field.</summary>
    private static ushort ResolveItemName(string? name, string field, string path)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException($"Block '{path}' needs {field}, which names the item it works.");
        if (ContentFiles.TryResolve(name, out var id)) return id;
        throw new InvalidOperationException($"Block '{path}' names '{name}' in {field}, which is not a registered block or item.");
    }

    /// <summary>Validates a block's or a molten material's <c>spritesheet</c> object into its <see cref="TextureSheet"/>.</summary>
    internal static TextureSheet ParseSpritesheet(BlockDefinition.SpritesheetDefinition definition, string path)
    {
        var texture = definition.Texture;
        if (string.IsNullOrWhiteSpace(texture))
            throw new InvalidOperationException($"'{path}' has a spritesheet without a texture name.");
        var cols = definition.Cols ?? 0;
        var rows = definition.Rows ?? 0;
        if (cols < 1 || rows < 1)
            throw new InvalidOperationException($"'{path}' has a spritesheet without a positive cols and rows.");
        var frames = definition.Frames ?? cols * rows;
        if (frames < 1 || frames > cols * rows)
            throw new InvalidOperationException(
                $"'{path}' has spritesheet.frames {frames}; expected 1..{cols * rows}.");
        var fps = definition.Fps ?? 8f;
        if (!(fps > 0f) || float.IsInfinity(fps))
            throw new InvalidOperationException($"'{path}' has spritesheet.fps {fps}; expected a positive number.");
        var span = definition.Span ?? 1;
        if (span < 1 || span > TextureSheet.MaxSpan)
            throw new InvalidOperationException(
                $"'{path}' has spritesheet.span {span}; expected 1..{TextureSheet.MaxSpan}.");
        return new TextureSheet(texture, cols, rows, frames, fps, span);
    }

    /// <summary>Reads a block's <c>handStation</c>, or null without one. The quern's renderer and the grind kind go
    /// together; the others are plain model blocks.</summary>
    internal static HandStationKind? ParseHandStation(string? kind, BlockRenderer renderer, string path)
    {
        HandStationKind? parsed = kind switch
        {
            null => null,
            "grind" => HandStationKind.Grind,
            "spin" => HandStationKind.Spin,
            "weave" => HandStationKind.Weave,
            _ => throw new InvalidOperationException($"Block '{path}' has handStation '{kind}'; expected grind, spin or weave."),
        };
        if ((parsed == HandStationKind.Grind) != (renderer == BlockRenderer.Quern)
            || (parsed != null && renderer is not (BlockRenderer.Quern or BlockRenderer.Model)))
            throw new InvalidOperationException(
                $"Block '{path}' has handStation '{kind}' with renderer \"{renderer}\"; a quern grinds, a plain model block spins or weaves.");
        return parsed;
    }

    /// <summary>Reads a block's <c>tanning</c> object, or null without one. A tanning vat is a plain model block; its
    /// items must resolve, its capacity is 1..16 (so a batch's result fits the wire's byte) and its seconds positive.</summary>
    internal static TanningProfile? ParseTanning(BlockDefinition.TanningDefinition? definition, BlockRenderer renderer,
        string path)
    {
        if (definition == null) return null;
        if (renderer is not BlockRenderer.Model)
            throw new InvalidOperationException(
                $"Block '{path}' declares tanning with renderer \"{renderer}\"; a tanning vat is a plain model block.");
        var tannin = RequireItem(definition.Tannin, "tannin", path);
        var water = RequireItem(definition.Water, "water", path);
        var capacity = definition.Capacity ?? 4;
        if (capacity is < 1 or > 16)
            throw new InvalidOperationException($"Block '{path}' has tanning capacity {capacity}; expected 1..16.");
        var liquid = definition.Liquid ?? 0.75f;
        if (liquid is < 0f or > 1f || !float.IsFinite(liquid))
            throw new InvalidOperationException($"Block '{path}' has tanning liquid {liquid}; expected 0..1.");
        var baths = new List<TanningBath>
        {
            ParseBath(definition.Input, definition.Result, definition.Count, 1, definition.Seconds, "tanning", path),
        };
        foreach (var bath in definition.Baths ?? [])
        {
            var parsed = ParseBath(bath.Input, bath.Result, bath.Count, bath.Tannin, bath.Seconds, "tanning bath", path);
            if (baths.Any(b => b.InputId == parsed.InputId))
                throw new InvalidOperationException($"Block '{path}' tans input '{bath.Input}' in two baths.");
            baths.Add(parsed);
        }
        // A finished batch's results ride the wire and the save in a byte
        if (capacity * baths.Max(b => b.ResultPerInput) > byte.MaxValue || capacity * baths.Max(b => b.TanninPerInput) > byte.MaxValue)
            throw new InvalidOperationException($"Block '{path}' tans more in one batch than a vat can hold.");
        return new TanningProfile(baths, tannin, water, capacity, liquid);
    }

    // One bath of a vat: an input, its result 1..8 at a time, 1..4 tannin units an input and its seconds
    private static TanningBath ParseBath(string? inputName, string? resultName, int? countValue, int? tanninValue,
        float? secondsValue, string what, string path)
    {
        var input = RequireItem(inputName, "input", path);
        var result = RequireItem(resultName, "result", path);
        var count = countValue ?? 1;
        if (count is < 1 or > 8)
            throw new InvalidOperationException($"Block '{path}' has {what} count {count}; expected 1..8.");
        var tanninPerInput = tanninValue ?? 1;
        if (tanninPerInput is < 1 or > 4)
            throw new InvalidOperationException($"Block '{path}' has {what} tannin {tanninPerInput}; expected 1..4.");
        var seconds = secondsValue ?? 0f;
        if (!(seconds > 0f) || !float.IsFinite(seconds))
            throw new InvalidOperationException($"Block '{path}' has {what} seconds {secondsValue}; expected above 0.");
        return new TanningBath(input, result, count, tanninPerInput, seconds);
    }

    // An item name of a tanning field resolved to its id; a missing or unknown name throws naming the file
    private static ushort RequireItem(string? name, string field, string path) =>
        name != null && ContentFiles.TryResolve(name, out var id)
            ? id
            : throw new InvalidOperationException(
                $"Block '{path}' names tanning {field} '{name}', which is not a registered block or item.");

    /// <summary>Reads a block's <c>workstation</c> object, or null without one. A work station is a plain model block
    /// naming a tool tag and a recipe folder (a plain name, no path); the tag is checked once tags load.</summary>
    internal static WorkStationProfile? ParseWorkStation(BlockDefinition.WorkStationDefinition? definition,
        BlockRenderer renderer, string path, string placeSfx)
    {
        if (definition == null) return null;
        if (renderer is not BlockRenderer.Model)
            throw new InvalidOperationException(
                $"Block '{path}' declares a workstation with renderer \"{renderer}\"; a work station is a plain model block.");
        if (definition.Tool != null && string.IsNullOrWhiteSpace(definition.Tool))
            throw new InvalidOperationException(
                $"Block '{path}' declares a workstation with a blank tool tag; leave it out for an empty hand.");
        if (string.IsNullOrWhiteSpace(definition.Recipes)
            || definition.Recipes.IndexOfAny(['/', '\\', '.']) >= 0)
            throw new InvalidOperationException(
                $"Block '{path}' has workstation recipes '{definition.Recipes}'; expected a folder name under recipes/.");
        var surface = definition.Surface ?? 1f;
        if (surface is < 0f or > 1f || !float.IsFinite(surface))
            throw new InvalidOperationException($"Block '{path}' has workstation surface {surface}; expected 0..1.");
        var stack = definition.Stack ?? 0;
        if (definition.Stack != null && stack is < 1 or > 64)
            throw new InvalidOperationException($"Block '{path}' has workstation stack {stack}; expected 1..64.");
        return new WorkStationProfile(definition.Tool, definition.Recipes, surface, stack, definition.Pool ?? false,
            BlockLoader.ResolveEditSfx(path, "workstation.doneSfx", definition.DoneSfx, placeSfx));
    }

    /// <summary>
    /// Reads a block's <c>chest</c> object: its slot count (1..<see cref="ChestConfig.MaxSlots"/>) and the optional loot
    /// table a never-opened one rolls, which must be a loaded loot table (loot tables load before blocks), or instead a
    /// non-empty <c>tiers</c> list of loaded loot tables (at most <see cref="ChestProfile.MaxTiers"/>), one per tier of
    /// a tiered chest; <c>loot</c> and <c>tiers</c> are exclusive. Its <c>skin</c> must name a PNG under
    /// <c>textures/chests</c> (<see cref="ChestModel.SkinPath"/>), its optional <c>model</c> a Blockbench file under
    /// <c>models/block</c>. An optional <c>lock</c> names the loaded item that
    /// unlocks it (items load before blocks). A chest is a plain model block; any other renderer is refused. Null for a
    /// block that is not a chest.
    /// </summary>
    internal static ChestProfile? ParseChest(BlockDefinition.ChestDefinition? definition, BlockRenderer renderer,
        string path)
    {
        if (definition == null) return null;
        if (renderer != BlockRenderer.Model)
            throw new InvalidOperationException($"Block '{path}' has a chest object but is not a model block.");
        if (definition.Slots is not { } slots || slots < 1 || slots > ChestConfig.MaxSlots)
            throw new InvalidOperationException(
                $"Block '{path}' has chest.slots {definition.Slots}; expected 1..{ChestConfig.MaxSlots}.");
        if (string.IsNullOrWhiteSpace(definition.Skin))
            throw new InvalidOperationException($"Block '{path}' has a chest object without a chest.skin.");
        var skin = definition.Skin.Trim();
        var skinPath = ChestModel.SkinPath(ContentRegistry.AssetsRoot, skin);
        if (!File.Exists(skinPath))
            throw new InvalidOperationException(
                $"Block '{path}' has chest.skin '{skin}', but '{skinPath}' does not exist.");
        var model = string.IsNullOrWhiteSpace(definition.Model) ? null : definition.Model.Trim();
        if (model != null && !File.Exists(ChestModel.PathIn(ContentRegistry.AssetsRoot, model)))
            throw new InvalidOperationException(
                $"Block '{path}' has chest.model '{model}', but '{ChestModel.PathIn(ContentRegistry.AssetsRoot, model)}' does not exist.");
        var loot = string.IsNullOrWhiteSpace(definition.Loot) ? null : definition.Loot.Trim();
        if (loot != null && !ContentRegistry.LootTables.ContainsKey(loot))
            throw new InvalidOperationException($"Block '{path}' has chest.loot '{loot}', which is not a loot table.");
        var key = ParseChestLock(definition.Lock, path);
        if (definition.Tiers == null) return new ChestProfile(slots, loot, Skin: skin, LockKey: key, Model: model);

        if (loot != null)
            throw new InvalidOperationException($"Block '{path}' has both chest.loot and chest.tiers; give one.");
        if (definition.Tiers.Length == 0)
            throw new InvalidOperationException($"Block '{path}' has an empty chest.tiers list.");
        if (definition.Tiers.Length > ChestProfile.MaxTiers)
            throw new InvalidOperationException(
                $"Block '{path}' has {definition.Tiers.Length} chest.tiers; at most {ChestProfile.MaxTiers}.");
        var tiers = new List<string>(definition.Tiers.Length);
        foreach (var entry in definition.Tiers)
        {
            if (string.IsNullOrWhiteSpace(entry))
                throw new InvalidOperationException($"Block '{path}' has a blank chest.tiers entry.");
            var name = entry.Trim();
            if (!ContentRegistry.LootTables.ContainsKey(name))
                throw new InvalidOperationException(
                    $"Block '{path}' has chest.tiers entry '{name}', which is not a loot table.");
            tiers.Add(name);
        }
        return new ChestProfile(slots, null, tiers, skin, key, model);
    }

    /// <summary>A chest's <c>lock</c>: 0 when omitted, else the id of the loaded item (<c>item/name</c>) it names.</summary>
    private static ushort ParseChestLock(string? name, string path)
    {
        if (name == null) return 0;
        var trimmed = name.Trim();
        if (!trimmed.StartsWith("item/", StringComparison.Ordinal)
            || !ContentRegistry.ItemIds.TryGetValue(trimmed["item/".Length..], out var id))
            throw new InvalidOperationException(
                $"Block '{path}' has chest.lock '{name}'; expected item/<name> of a loaded item.");
        return id;
    }

    /// <summary>
    /// Reads a pane block's <c>pane</c> object into its <see cref="PaneProfile"/>: omitted fields
    /// take the glass pane's dimensions (post 2 px, arm as wide as the post, one full-height
    /// rail), and anything <see cref="PaneProfile.Create"/> refuses throws naming the file.
    /// </summary>
    internal static PaneProfile ParsePaneProfile(BlockDefinition.PaneDefinition? definition, string path)
    {
        if (definition == null) return PaneProfile.Default;
        var post = definition.Post ?? PaneProfile.Default.PostPx;
        var arm = definition.Arm ?? post;
        var rails = new List<(int Bottom, int Top)>();
        if (definition.Rails == null)
            rails.Add((0, PaneProfile.PixelsPerBlock));
        else
            foreach (var rail in definition.Rails)
            {
                if (rail is not { Length: 2 })
                    throw new InvalidOperationException(
                        $"Block '{path}' has a pane.rails entry that is not a [bottom, top] pair.");
                rails.Add((rail[0], rail[1]));
            }

        try
        {
            return PaneProfile.Create(post, arm, rails, definition.PlainRuns ?? false);
        }
        catch (ArgumentException e)
        {
            throw new InvalidOperationException($"Block '{path}' has a pane object with {e.Message}", e);
        }
    }

    /// <summary>
    /// Validates a <c>tree_wood</c> block: it needs a <c>wood</c> object, cannot be cutout, translucent, a fluid, falling, support-fragile, a stack or
    /// declare a hitbox (its shape comes from the state byte, see <see cref="TreeWoodShape"/>),
    /// and returns its tip hardness, its ascending thickness loot bands and the highest thickness code a bare hand may mine (-1 for none).
    /// </summary>
    internal static (float TipHardness, WoodLootBand[] Bands, int HandMaxThickness, LootTable? ShellLoot) ParseTreeWood(BlockDefinition definition, string path)
    {
        var wood = definition.Wood ?? throw new InvalidOperationException(
            $"Block '{path}' uses renderer \"tree_wood\" without a wood object.");
        if ((definition.Cutout ?? false) || (definition.Translucent ?? false) || (definition.Fluid ?? false))
            throw new InvalidOperationException(
                $"Block '{path}' uses renderer \"tree_wood\" with cutout, translucent or fluid; tree wood is an opaque solid.");
        if ((definition.Falls ?? false) || (definition.NeedsSupport ?? false) || definition.StackMax.HasValue)
            throw new InvalidOperationException(
                $"Block '{path}' uses renderer \"tree_wood\" with falls, needsSupport or stackMax; its state byte holds the tree graph.");
        if (definition.Hitbox.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            throw new InvalidOperationException(
                $"Block '{path}' declares a hitbox on renderer \"tree_wood\"; its boxes follow its thickness and connections.");

        var tip = wood.TipHardness ?? 0.25f;
        if (!float.IsFinite(tip) || tip < 0f || tip > 1f)
            throw new InvalidOperationException(
                $"Block '{path}' has wood.tipHardness {wood.TipHardness}; expected 0..1.");

        var hand = wood.HandMaxThickness ?? -1;
        if (hand is < -1 or > WoodState.MaxThickness)
            throw new InvalidOperationException(
                $"Block '{path}' has wood.handMaxThickness {hand}; expected 0..{WoodState.MaxThickness}.");

        LootTable? shellLoot = null;
        if (wood.ShellLoot != null && !ContentRegistry.LootTables.TryGetValue(wood.ShellLoot, out shellLoot))
            throw new InvalidOperationException(
                $"Block '{path}' has wood.shellLoot '{wood.ShellLoot}', which is not an existing loot table.");

        if (wood.Loot is not { Length: > 0 } authored)
            return (tip, [new WoodLootBand(0, null, true)], hand, shellLoot);

        var bands = new WoodLootBand[authored.Length];
        for (var i = 0; i < authored.Length; i++)
        {
            var band = authored[i] ?? throw new InvalidOperationException(
                $"Block '{path}' has a null wood.loot[{i}] entry.");
            var min = band.MinThickness ?? 0;
            if (min is < 0 or > WoodState.MaxThickness)
                throw new InvalidOperationException(
                    $"Block '{path}' has wood.loot[{i}].minThickness {min}; expected 0..{WoodState.MaxThickness}.");
            switch (i)
            {
                case 0 when min != 0:
                    throw new InvalidOperationException(
                        $"Block '{path}' has wood.loot[0].minThickness {min}; the first band must start at 0 so every thickness has loot.");
                case > 0 when min <= bands[i - 1].MinThickness:
                    throw new InvalidOperationException(
                        $"Block '{path}' has wood.loot[{i}].minThickness {min}; bands must be strictly ascending.");
                default:
                {
                    var loot = band.Loot ?? "self";
                    bands[i] = loot switch
                    {
                        "self" => new WoodLootBand(min, null, true),
                        "none" => new WoodLootBand(min, LootTable.None, false),
                        _ => ContentRegistry.LootTables.TryGetValue(loot, out var table)
                            ? new WoodLootBand(min, table, false)
                            : throw new InvalidOperationException(
                                $"Block '{path}' has wood.loot[{i}].loot '{loot}', which is neither self, none nor an existing loot table."),
                    };
                    break;
                }
            }
        }

        return (tip, bands, hand, shellLoot);
    }

    /// <summary>The loot table named by a log's <c>wood.split</c>, or null when it names none; a name that is no loot table
    /// throws naming the file.</summary>
    internal static LootTable? ParseSplitLoot(BlockDefinition definition, string path)
    {
        if ((definition.Wood?.Split ?? definition.StumpLog?.Split) is not { } name)
            return definition.StumpLog != null
                ? throw new InvalidOperationException($"Block '{path}' sets stumpLog without a split loot table.")
                : null;
        return ContentRegistry.LootTables.TryGetValue(name, out var table)
            ? table
            : throw new InvalidOperationException($"Block '{path}' splits into '{name}', which is not an existing loot table.");
    }

    /// <summary>The axe blows a log's split takes (<c>wood.splitHits</c> or <c>stumpLog.hits</c>), at least one.</summary>
    internal static int ParseSplitHits(BlockDefinition definition, string path)
    {
        var hits = definition.Wood?.SplitHits ?? definition.StumpLog?.Hits ?? StumpConfig.DefaultSplitHits;
        return hits >= 1
            ? hits
            : throw new InvalidOperationException($"Block '{path}' has {hits} split hits; a log takes at least one blow.");
    }

    /// <summary>Settles <c>collidesByHitbox</c>: only a solid, non-fluid, non-stack block that declares
    /// a hitbox may collide by shape, because <see cref="Camera"/>'s collision reads exactly those
    /// boxes; anything else throws naming the file.</summary>
    internal static bool ResolveCollidesByHitbox(BlockDefinition definition, BlockHitbox[]? declaredHitboxes,
        bool solid, bool fluid, int stackMax, string path)
    {
        if (!(definition.CollidesByHitbox ?? false)) return false;
        if (declaredHitboxes == null)
            throw new InvalidOperationException(
                $"Block '{path}' sets collidesByHitbox without a hitbox; declare the boxes the body should collide with.");
        if (fluid)
            throw new InvalidOperationException(
                $"Block '{path}' sets collidesByHitbox on a fluid; nothing collides with a fluid.");
        if (stackMax > 0)
            throw new InvalidOperationException(
                $"Block '{path}' sets collidesByHitbox on a stack block; a stack's solidity is state-driven (see stackSolidAt).");
        if (!solid)
            throw new InvalidOperationException(
                $"Block '{path}' sets collidesByHitbox with solid: false; a non-solid block never collides.");
        return true;
    }

    internal static BlockHitbox[]? ParseHitboxes(JsonElement hitbox, string path, float limit = 1f,
        string field = "hitbox")
    {
        switch (hitbox.ValueKind)
        {
            case JsonValueKind.Undefined or JsonValueKind.Null:
                return null;
            case JsonValueKind.Array when hitbox.GetArrayLength() == 0:
                throw new InvalidOperationException($"Block '{path}' has an empty {field} array; omit {field} for a full cube.");
            case JsonValueKind.Array:
            {
                var boxes = new BlockHitbox[hitbox.GetArrayLength()];
                var i = 0;
                foreach (var element in hitbox.EnumerateArray())
                    boxes[i++] = ParseOneBox(element, path, limit, field);
                return boxes;
            }
            case JsonValueKind.Object:
                return [ParseOneBox(hitbox, path, limit, field)];
            default:
                throw new InvalidOperationException($"Block '{path}' has a {field} that is neither an object nor an array.");
        }
    }

    private static BlockHitbox ParseOneBox(JsonElement element, string path, float limit, string field)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"Block '{path}' has a {field} entry that is not an object.");
        if (!element.TryGetProperty("min", out var minElement) || !element.TryGetProperty("max", out var maxElement))
            throw new InvalidOperationException($"Block '{path}' has a {field} entry without min and max.");
        var min = ReadBoxCorner(minElement, field + ".min", path, limit);
        var max = ReadBoxCorner(maxElement, field + ".max", path, limit);
        if (min.X >= max.X || min.Y >= max.Y || min.Z >= max.Z)
            throw new InvalidOperationException($"Block '{path}' has a {field} whose min {min} is not below its max {max}.");
        return new BlockHitbox(min, max);
    }

    private static Vector3 ReadBoxCorner(JsonElement element, string field, string path, float limit)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 3)
            throw new InvalidOperationException($"Block '{path}' has a {field} that is not a 3-number array.");
        var values = new float[3];
        var i = 0;
        foreach (var number in element.EnumerateArray())
        {
            if (number.ValueKind != JsonValueKind.Number)
                throw new InvalidOperationException($"Block '{path}' has a {field} that is not a 3-number array.");
            var value = number.GetSingle();
            if (!float.IsFinite(value) || value < 0f || value > limit)
                throw new InvalidOperationException($"Block '{path}' has a {field} value {value}; expected 0..{limit}.");
            values[i++] = value;
        }
        return new Vector3(values[0], values[1], values[2]);
    }
}
