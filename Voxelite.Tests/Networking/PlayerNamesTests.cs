using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The player-name rule (<see cref="PlayerNames"/>): what the menu refuses, what a server makes of any name a
/// client sends, and a fresh install's random default.</summary>
public sealed class PlayerNamesTests
{
    [Fact]
    public void AServerMakesAnyRequestedNameLegal()
    {
        foreach (var requested in new[] { null, "", " ", "A", "Al Bo", "  Bob  ", new string('z', 40), "\u00EBx", "Carol" })
            Assert.True(PlayerNames.IsValid(PlayerNames.Sanitize(requested)), $"'{requested}' stayed illegal");
        // A legal name passes untouched; a spaced one loses its spaces, not its letters
        Assert.Equal("Carol", PlayerNames.Sanitize("Carol"));
        Assert.Equal("AlBo", PlayerNames.Sanitize("Al Bo"));
    }
}
