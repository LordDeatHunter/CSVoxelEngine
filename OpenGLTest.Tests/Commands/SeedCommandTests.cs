using VoxelEngine.Commands;
using VoxelEngine.Commands.Definitions;
using Xunit;

namespace VoxelEngine.Tests.Commands;

/// <summary>/seed tells any player, operator or not, the seed the world generates from.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SeedCommandTests
{
    [Fact]
    public void SeedRepliesWithTheActiveWorldSeedToAPlayerWithNoRights()
    {
        TestContent.EnsureLoaded();
        var host = new RecordingCommandHost();
        var player = host.Add("Guest");

        GameCommands.Create().Execute("/seed", host.SourceFor(player, CommandPermission.Everyone));

        Assert.Equal(SeedCommand.Line(WorldGenerationConfig.Seed), host.LastReply);
        Assert.Contains(WorldGenerationConfig.Seed.ToString(), host.LastReply);
    }
}
