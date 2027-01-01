namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/tamed summon</c>: brings every animal the player tamed to it, wherever it was left.</summary>
public static class TamedCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("tamed").Requires(CommandPermission.Operator).Describe("Bring all your tamed animals to you")
            .Then(Cmd.Literal("summon").Executes(c =>
            {
                var came = c.Source.Host.SummonTamed(c.Self, out var left);
                if (came == 0)
                    throw new CommandException(left == 0
                        ? "You have no tamed animals to summon"
                        : "There is no room for your tamed animals here");
                var brought = came == 1 ? "Summoned 1 tamed animal" : $"Summoned {came} tamed animals";
                c.Reply(left == 0 ? brought : $"{brought}, no room for {left} more");
            })));
}
