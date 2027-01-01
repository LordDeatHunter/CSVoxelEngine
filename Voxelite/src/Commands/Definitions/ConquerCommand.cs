namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/conquer lost_garden</c>: conquers the Lost Garden the player stands by as its boss's death would, so its
/// blocks can be mined and its rooms built in. A tool for testing and for a world whose garden got stuck.</summary>
public static class ConquerCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("conquer").Requires(CommandPermission.Operator).Describe("Conquer the Lost Garden you stand by")
            .Then(Cmd.Literal("lost_garden").Executes(c =>
            {
                if (!c.Source.Host.ConquerGarden(c.Self.Feet))
                    throw new CommandException("No unconquered Lost Garden near you");
                c.Reply("The Lost Garden is conquered");
            })));
}
