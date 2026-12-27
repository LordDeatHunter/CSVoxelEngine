using System;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// The load-time rules of a block's growth stages (<c>stages</c>: one model per state byte value), of their names
/// (<c>stageNames</c>), of the one a placement starts in (<c>placedStage</c>, <c>stageFromLook</c>) and of its
/// <c>harvest</c>, which names two of those stages. A stage lives in the state byte, so a staged block may not also
/// keep a facing, an open bit, a stack count or tree wood there.
/// </summary>
internal static class StageFieldRules
{
    /// <summary>The most stages a block may name.</summary>
    internal const int MaxStages = 16;

    /// <summary>How many <c>stages</c> the block names (0 without), checked against what else claims the state byte.</summary>
    internal static byte ParseStageCount(BlockDefinition definition, BlockRenderer renderer, bool horizontalFacing,
        int stackMax, bool fluid, string path)
    {
        if (definition.Stages is not { } stages) return 0;
        if (stages.Length < 2 || stages.Length > MaxStages)
            throw new InvalidOperationException(
                $"Block '{path}' has {stages.Length} stages; expected 2..{MaxStages} (one model is just \"model\").");
        if (renderer != BlockRenderer.Model || fluid || horizontalFacing || stackMax > 0 || definition.Open != null)
            throw new InvalidOperationException(
                $"Block '{path}' sets stages, but its state byte already holds a facing, an open bit, a stack or a fluid level, "
                + "or it is not drawn by the model renderer.");
        return (byte)stages.Length;
    }

    /// <summary>The block's <c>stageNames</c>, or null: a name for every one of its stages.</summary>
    internal static string[]? ParseStageNames(BlockDefinition definition, int stageCount, string path)
    {
        if (definition.StageNames is not { } names) return null;
        if (stageCount == 0 || names.Length != stageCount || Array.Exists(names, string.IsNullOrWhiteSpace))
            throw new InvalidOperationException(
                $"Block '{path}' has {names.Length} stageNames for {stageCount} stages; expected one name per stage.");
        return names;
    }

    /// <summary>The block's <c>placedStage</c>, 0 when it names none: one of its later stages, and never next to a
    /// <c>stageFromLook</c>, which picks the stage itself.</summary>
    internal static byte ParsePlacedStage(BlockDefinition definition, int stageCount, string path)
    {
        if (definition.PlacedStage is not { } stage) return 0;
        if (stage < 1 || stage >= stageCount)
            throw new InvalidOperationException(
                $"Block '{path}' has placedStage {stage} of {stageCount} stages; expected 1..{stageCount - 1} (0 is the default).");
        if (definition.StageFromLook ?? false)
            throw new InvalidOperationException($"Block '{path}' sets both placedStage and stageFromLook; one of them picks the stage.");
        return (byte)stage;
    }

    /// <summary>The block's <c>stageFromLook</c>: only with a stage for each of the four turns.</summary>
    internal static bool ParseStageFromLook(BlockDefinition definition, int stageCount, string path)
    {
        if (!(definition.StageFromLook ?? false)) return false;
        if (stageCount < 4)
            throw new InvalidOperationException(
                $"Block '{path}' sets stageFromLook with {stageCount} stages; its first four are the block's quarter turns.");
        return true;
    }

    /// <summary>The block's <c>stageHitboxes</c>, or null: the boxes of every one of its stages.</summary>
    internal static BlockHitbox[][]? ParseStageHitboxes(BlockDefinition definition, int stageCount, string path)
    {
        if (definition.StageHitboxes is not { } staged) return null;
        if (stageCount == 0 || staged.Length != stageCount)
            throw new InvalidOperationException(
                $"Block '{path}' has {staged.Length} stageHitboxes for {stageCount} stages; expected one hitbox per stage.");
        return Array.ConvertAll(staged, boxes => BlockSchemaParser.ParseHitboxes(boxes, path)
            ?? throw new InvalidOperationException($"Block '{path}' has an empty entry in stageHitboxes."));
    }

    /// <summary>The block's <c>stageWork</c>, or null: an item or a tool tag (loaded later, <c>ValidateStageWork</c>), and a
    /// stage of the block.</summary>
    internal static StageWorkProfile? ParseStageWork(BlockDefinition definition, int stageCount, string path)
    {
        if (definition.StageWork is not { } work) return null;
        if (stageCount == 0)
            throw new InvalidOperationException($"Block '{path}' sets stageWork without stages; a working moves the cell a stage on.");
        if (work.Item == null == (work.Tool == null))
            throw new InvalidOperationException($"Block '{path}' has a stageWork that names not exactly one of item and tool.");
        if (work.Stage is { } stage && (stage < 0 || stage >= stageCount))
            throw new InvalidOperationException($"Block '{path}' has stageWork.stage {stage}; expected 0..{stageCount - 1}.");
        return new StageWorkProfile(ItemOf(work.Item, "item", path), work.Tool, (byte?)work.Stage, ItemOf(work.Gives, "gives", path),
            work.Sfx);
    }

    /// <summary>Checks, once the tags are loaded, that every <c>stageWork.tool</c> names one.</summary>
    internal static void ValidateStageWork()
    {
        foreach (var type in BlockType.ById)
            if (type?.StageWork?.ToolTag is { } tag && !ContentRegistry.Tags.ContainsKey(tag))
                throw new InvalidOperationException($"Block '{type.Name}' has stageWork.tool '{tag}', which is not a loaded tag.");
    }

    private static ushort ItemOf(string? name, string field, string path) => name == null ? (ushort)0
        : ContentFiles.TryResolve(name, out var id) ? id
        : throw new InvalidOperationException($"Block '{path}' names stageWork.{field} '{name}', which is neither a block nor an item.");

    /// <summary>The block's <c>harvest</c>, or null: a loot table that exists and two different stages of the block.</summary>
    internal static HarvestProfile? ParseHarvest(BlockDefinition definition, int stageCount, string path)
    {
        if (definition.Harvest is not { } harvest) return null;
        if (stageCount == 0)
            throw new InvalidOperationException($"Block '{path}' sets harvest without stages; a harvest moves the cell between two stages.");
        if (harvest.Loot == null || !ContentRegistry.LootTables.TryGetValue(harvest.Loot, out var loot))
            throw new InvalidOperationException($"Block '{path}' names harvest.loot '{harvest.Loot}', which is not a loot table.");
        if (harvest.Ripe is not { } ripe || harvest.Reset is not { } reset
            || ripe < 0 || ripe >= stageCount || reset < 0 || reset >= stageCount || ripe == reset)
            throw new InvalidOperationException(
                $"Block '{path}' has harvest stages ripe {harvest.Ripe}, reset {harvest.Reset}; expected two different stages 0..{stageCount - 1}.");
        return new HarvestProfile(loot, (byte)ripe, (byte)reset);
    }
}
