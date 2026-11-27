using System;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The player-name rule (<see cref="PlayerNames"/>): what the menu refuses, what a server makes of any name a
/// client sends, and a fresh install's random default.</summary>
public sealed class PlayerNamesTests
{
    [Fact]
    public void ANameIsTwoToSixteenPrintableCharactersWithoutSpaces()
    {
        Assert.True(PlayerNames.IsValid("Al"));
        Assert.True(PlayerNames.IsValid(new string('a', PlayerNames.MaxLength)));
        Assert.True(PlayerNames.IsValid("x-_.!42"));
        Assert.False(PlayerNames.IsValid("A"));
        Assert.False(PlayerNames.IsValid(new string('a', PlayerNames.MaxLength + 1)));
        Assert.False(PlayerNames.IsValid("Al Bo"));
        Assert.False(PlayerNames.IsValid("Al\tBo"));
        Assert.False(PlayerNames.IsValid("Zo\u00EB"));
        Assert.False(PlayerNames.IsValid(null));

        // Validate trims the edges before judging and agrees with IsValid on the rest
        Assert.Null(PlayerNames.Validate("  Bob  ", out var name));
        Assert.Equal("Bob", name);
        foreach (var bad in new[] { "A", "Al Bo", new string('a', PlayerNames.MaxLength + 1), "" })
            Assert.NotNull(PlayerNames.Validate(bad, out _));
    }

    [Fact]
    public void AServerMakesAnyRequestedNameLegal()
    {
        foreach (var requested in new[] { null, "", " ", "A", "Al Bo", "  Bob  ", new string('z', 40), "\u00EBx", "Carol" })
            Assert.True(PlayerNames.IsValid(PlayerNames.Sanitize(requested)), $"'{requested}' stayed illegal");
        // A legal name passes untouched; a spaced one loses its spaces, not its letters
        Assert.Equal("Carol", PlayerNames.Sanitize("Carol"));
        Assert.Equal("AlBo", PlayerNames.Sanitize("Al Bo"));
    }

    [Fact]
    public void FreshDefaultsAreLegalAndRarelyClash()
    {
        var random = new Random(7);
        var seen = new System.Collections.Generic.HashSet<string>();
        for (var i = 0; i < 20; i++)
        {
            var name = PlayerNames.NewDefault(random);
            Assert.True(PlayerNames.IsValid(name));
            seen.Add(name);
        }
        Assert.True(seen.Count > 15, "fresh installs would often share a name");
    }
}
