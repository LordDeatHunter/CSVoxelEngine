namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/killmobs all | &lt;radius&gt; | &lt;entity&gt; [radius]</c>: kills every living mob, those within the
/// radius of the source, or every one of a kind (within the radius when one is given), as a lethal blow would, so
/// each drops its loot. Also answers to <c>/butcher</c>.</summary>
public static class KillMobsCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("killmobs").Alias("butcher").Requires(CommandPermission.Operator)
            .Describe("Kill every creature, those near you, or every one of a kind")
            .Then(Cmd.Literal("all").Executes(c => Kill(c, MobSelector.All)))
            .Then(Radius().Executes(c => Kill(c, new MobSelector(null, c.Source.Feet, c.Get<int>("radius")))))
            .Then(Arg.Entity("entity")
                .Executes(c => Kill(c, MobSelector.All with { Kind = c.Get<string>("entity") }))
                .Then(Radius().Executes(c =>
                    Kill(c, new MobSelector(c.Get<string>("entity"), c.Source.Feet, c.Get<int>("radius")))))));

    private static ArgumentNode Radius() => Arg.Int("radius", 1, CommandConfig.KillMobsMaxRadius);

    private static void Kill(CommandContext context, MobSelector selector)
    {
        var killed = context.Source.Host.KillMobs(selector);
        if (killed == 0)
            throw new CommandException("No creatures to kill");
        context.Reply(killed == 1 ? "Killed 1 creature" : $"Killed {killed} creatures");
    }
}
