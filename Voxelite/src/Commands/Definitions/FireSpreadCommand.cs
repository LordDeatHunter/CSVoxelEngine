namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/firespread [on|off]</c>: whether a burning block hands its fire on to the blocks around it, for the
/// whole world; on by default and saved with it. Off, a lit block still burns away, alone. Without a word it says which
/// it is.</summary>
public static class FireSpreadCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("firespread").Requires(CommandPermission.Operator).Describe("Turn the spreading of fire on or off")
            .Executes(c => c.Source.Reply($"Fire spread is {Word(c.Source.Host.FireSpread)}", null))
            .Then(Arg.Word("state", "on", "off").Executes(c => Set(c, c.Get<string>("state") == "on"))));

    private static string Word(bool on) => on ? "on" : "off";

    private static void Set(CommandContext context, bool on)
    {
        context.Source.Host.FireSpread = on;
        context.Source.Host.Announce($"{context.Source.Name} turned fire spread {Word(on)}");
    }
}
