using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Swarms;

namespace VoxelEngine.Content;

/// <summary>Turns a <c>hitSwarm</c> or <c>bow.swarm</c> object into a <see cref="SwarmCall"/>, refusing the item (naming its
/// file) when a field is missing or out of range. Called by <see cref="ItemLoader"/> and <see cref="BowParser"/>.</summary>
internal static class SwarmCallParser
{
    /// <summary>A blade's <c>hitSwarm</c>: only a slice or sword attack calls one.</summary>
    internal static SwarmCall? ParseHit(ItemDefinition.SwarmDefinition? swarm, AttackPattern attack, string path)
    {
        if (swarm != null && attack is not (AttackPattern.Slice or AttackPattern.Sword))
            throw new InvalidOperationException($"Item '{path}' has a hitSwarm, but only slice and sword items call one.");
        return Parse(swarm, "hitSwarm", path);
    }

    internal static SwarmCall? Parse(ItemDefinition.SwarmDefinition? swarm, string field, string path)
    {
        if (swarm == null) return null;
        var kind = swarm.Kind switch
        {
            "locust" => SwarmKind.Locust,
            "scarab" => SwarmKind.Scarab,
            _ => throw new InvalidOperationException($"Item '{path}' has {field}.kind '{swarm.Kind}'; expected locust or scarab."),
        };
        if (swarm.Min is not { } min || swarm.Max is not { } max || min < 1 || max < min || max > SwarmConfig.MaxPerPlayer)
            throw new InvalidOperationException(
                $"Item '{path}' has {field} {swarm.Min}..{swarm.Max}; expected 1..{SwarmConfig.MaxPerPlayer} with min at most max.");
        return new SwarmCall(kind, min, max);
    }
}
