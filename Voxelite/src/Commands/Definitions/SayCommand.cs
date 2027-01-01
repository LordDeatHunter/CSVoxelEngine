namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/say &lt;text&gt;</c>: writes the rest of the line into everyone's chat as the server, whoever ran it
/// (an operator, or the server's terminal). Multiplayer only.</summary>
public static class SayCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("say").Requires(CommandPermission.Operator).MultiplayerOnly()
            .Describe("Write in everyone's chat as the server")
            .Then(Arg.Text("text").Executes(c => c.Source.Host.Say(c.Get<string>("text")))));
}
