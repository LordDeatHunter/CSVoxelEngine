using System.Globalization;

namespace VoxelEngine.Commands.Definitions;

/// <summary><c>/seed</c>: shows the world's seed. It runs where the world lives (singleplayer, or the server for a
/// connected player), so a client is told the server's seed, not its own.</summary>
public static class SeedCommand
{
    public static void Register(CommandDispatcher dispatcher) => dispatcher.Register(
        Cmd.Literal("seed").Describe("Show the world's seed")
            .Executes(c => c.Reply(Line(WorldGenerationConfig.Seed))));

    /// <summary>The reply for a world seeded <paramref name="seed"/>.</summary>
    public static string Line(int seed) => string.Create(CultureInfo.InvariantCulture, $"Seed: {seed}");
}
