using System.Globalization;
using VoxelEngine.Weather;

namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/mist &lt;0..1&gt;</c>, <c>/mist clear</c> and <c>/mist auto</c>: holds the mist weather at a strength
/// for everyone (0 none, 1 visibility down to a few dozen blocks; <c>clear</c> is 0) until changed again, or returns
/// it to its seeded drift (<see cref="MistCycle"/>).</summary>
public static class MistCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("mist").Requires(CommandPermission.Operator).Describe("Set the mist strength")
            .Then(Cmd.Literal("clear").Executes(c => Set(c, 0f)))
            .Then(Cmd.Literal("auto").Executes(c => Set(c, null)))
            .Then(Arg.Number("strength").Executes(c => Set(c, Strength(c.Get<double>("strength"))))));

    /// <summary>The strength a typed number holds the mist at; anything outside 0..1 is refused.</summary>
    public static float Strength(double value)
    {
        if (value is < 0.0 or > 1.0)
            throw new CommandException("The mist strength must be between 0 and 1");
        return (float)value;
    }

    private static void Set(CommandContext context, float? strength)
    {
        context.Source.Host.ForceMist(strength);
        context.Source.Host.Announce(strength is { } s
            ? string.Create(CultureInfo.InvariantCulture, $"{context.Source.Name} set the mist to {s:0.##}")
            : $"{context.Source.Name} let the mist drift on its own");
    }
}
