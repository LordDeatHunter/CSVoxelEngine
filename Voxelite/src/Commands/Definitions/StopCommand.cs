namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/stop</c>, also <c>/quit</c>: saves the world and shuts the dedicated server down. Only its terminal may
/// run it: a player who types <c>/quit</c> to leave must not close the server on everyone.</summary>
public static class StopCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("stop").Alias("quit").Requires(CommandPermission.Console).MultiplayerOnly()
            .Describe("Save the world and shut the server down")
            .Executes(c => c.Source.Host.StopServer()));
}
