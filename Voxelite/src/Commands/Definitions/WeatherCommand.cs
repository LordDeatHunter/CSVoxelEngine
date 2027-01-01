using System;
using System.Globalization;
using VoxelEngine.Weather;

namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/weather clear|overcast|rain|snow|storm [seconds]</c>: holds that weather for everyone, at full strength, for
/// the given seconds of the lighting clock (a spell, <see cref="WeatherConfig.DefaultForcedSeconds"/>, when none is
/// given; at most <see cref="WeatherConfig.MaxForcedSeconds"/>), then the seeded cycle takes over again. Whether it
/// falls as rain, snow or blown dust is each place's own climate, so <c>snow</c> is a word for <c>rain</c> that reads as
/// what a cold place sees.</summary>
public static class WeatherCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("weather").Requires(CommandPermission.Operator).Describe("Set the weather")
            .Then(Arg.Word("kind", "clear", "overcast", "rain", "snow", "storm")
                .Executes(c => Set(c, c.Get<string>("kind"), WeatherConfig.DefaultForcedSeconds))
                .Then(Arg.Number("seconds").Executes(c => Set(c, c.Get<string>("kind"), c.Get<double>("seconds"))))));

    /// <summary>The kind a command word names; clear for anything else.</summary>
    public static WeatherKind Named(string kind) => kind switch
    {
        "overcast" => WeatherKind.Overcast,
        "rain" or "snow" => WeatherKind.Rain,
        "storm" => WeatherKind.Storm,
        _ => WeatherKind.Clear,
    };

    private static void Set(CommandContext context, string kind, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0.0)
            throw new CommandException("The duration must be a positive number of seconds");

        seconds = Math.Min(seconds, WeatherConfig.MaxForcedSeconds);
        context.Source.Host.ForceWeather(Named(kind), seconds);
        context.Source.Host.Announce(string.Create(CultureInfo.InvariantCulture,
            $"{context.Source.Name} set the weather to {kind} for {Math.Round(seconds)} s"));
    }
}
