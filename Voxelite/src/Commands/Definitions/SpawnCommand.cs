using System.Numerics;

namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/spawn &lt;entity&gt; [x y z]</c>: spawns one mob of a registered kind with its feet at the coordinates
/// (<c>~</c> relative to the source, as for <c>/tp</c>), or where the source is looking (<see cref="LookSpawnPoint"/>).
/// Also answers to <c>/summon</c>.</summary>
public static class SpawnCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("spawn").Alias("summon").Requires(CommandPermission.Operator)
            .Describe("Spawn a creature where you look or at a place")
            .Then(Arg.Entity("entity").Executes(c => Spawn(c, LookSpawnPoint(c.Source.Host, c.Self)))
                .Then(Arg.Coordinates("pos").Executes(c => Spawn(c, c.Get<Vector3>("pos"))))));

    /// <summary>Where a creature spawned at <paramref name="player"/>'s look stands: on the face of the first block the
    /// look hits within <see cref="CommandConfig.SpawnReachBlocks"/> (feet centered in the cell in front of it), or,
    /// when it hits nothing, <see cref="CommandConfig.SpawnMissBlocks"/> along the look from the eye.</summary>
    public static Vector3 LookSpawnPoint(ICommandHost host, ICommandPlayer player)
    {
        if (host.RaycastBlock(player.Eye, player.Look, CommandConfig.SpawnReachBlocks, out var cell, out var normal))
            return cell + normal + new Vector3(0.5f, 0f, 0.5f);
        return player.Eye + player.Look * CommandConfig.SpawnMissBlocks;
    }

    private static void Spawn(CommandContext context, Vector3 feet)
    {
        var entity = context.Get<string>("entity");
        if (!context.Source.Host.SpawnEntity(entity, feet))
            throw new CommandException($"Could not spawn {entity} here");
        context.Reply($"Spawned {entity}");
    }
}
