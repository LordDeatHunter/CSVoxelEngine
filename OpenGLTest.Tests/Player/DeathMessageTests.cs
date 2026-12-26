using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// The death message (<see cref="DeathMessages"/>): the line names the killer for a mob, and the
/// source for a fall, lava or a cactus; an unnamed mob death drops the "by X" clause.
/// </summary>
public sealed class DeathMessageTests
{
    public DeathMessageTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheLineNamesTheKillerForAMob()
    {
        Assert.Equal("Player was slain by Goblin",
            DeathMessages.For("Player", DamageSource.Mob, "Goblin"));
        Assert.Equal("Player was slain by Slime",
            DeathMessages.For("Player", DamageSource.Mob, "Slime"));
        // An unnamed mob death still reads
        Assert.Equal("Player was slain", DeathMessages.For("Player", DamageSource.Mob, null));
        Assert.Equal("Player was slain", DeathMessages.For("Player", DamageSource.Mob, ""));
    }

    [Fact]
    public void TheLineNamesTheOtherSources()
    {
        Assert.Equal("Player fell", DeathMessages.For("Player", DamageSource.Fall, null));
        Assert.Equal("Player burned in lava", DeathMessages.For("Player", DamageSource.Lava, null));
        Assert.Equal("Player was pricked to death", DeathMessages.For("Player", DamageSource.Cactus, null));
        Assert.Equal("Player died", DeathMessages.For("Player", DamageSource.None, null));
        // A named killer never leaks into a non-mob line
        Assert.Equal("Player fell", DeathMessages.For("Player", DamageSource.Fall, "Goblin"));
    }

    [Fact]
    public void MagicDeathSaysTheEffectPhrase()
    {
        const string phrase = "burned to death";
        var line = DeathMessages.For("Player", DamageSource.Magic, phrase);
        Assert.StartsWith("Player", line);
        Assert.Contains(phrase, line);

        // Without a phrase the line still names the player
        foreach (var none in new[] { null, "" })
        {
            var plain = DeathMessages.For("Player", DamageSource.Magic, none);
            Assert.StartsWith("Player", plain);
            Assert.NotEqual("Player", plain.Trim());
        }
    }

    [Fact]
    public void TheHealthPoolRemembersTheLastNamedBlow()
    {
        var health = new PlayerHealth();
        health.TakeDamage(5);
        Assert.Equal(DamageSource.None, health.LastSource);

        health.TakeDamage(5, DamageSource.Mob, "Goblin");
        Assert.Equal(DamageSource.Mob, health.LastSource);
        Assert.Equal("Goblin", health.LastKiller);

        // A later source-less hit replaces the record: its death is nobody's
        health.TakeDamage(5);
        Assert.Equal(DamageSource.None, health.LastSource);
        Assert.Null(health.LastKiller);
        health.TakeDamage(5, DamageSource.Mob, "Goblin");

        // Lava names itself
        health.UpdateLava(PlayerHealth.LavaTickSeconds, inLava: true, immune: false);
        Assert.Equal(DamageSource.Lava, health.LastSource);
        Assert.Null(health.LastKiller);
    }

    [Fact]
    public void AKillCommandHasItsOwnLineThroughArmorAndNeverNamesTheLastAttacker()
    {
        var health = new PlayerHealth();
        health.TakeDamage(5, DamageSource.Mob, "Goblin");

        health.Kill();

        Assert.True(health.IsDead);
        Assert.Equal(DamageSource.Command, health.LastSource);
        var line = DeathMessages.For("Player", health.LastSource, health.LastKiller);
        Assert.Contains(DeathMessages.CommandPhrases, phrase => line == $"Player {phrase}");

        // The corpse records nothing more, so the death keeps its line
        health.TakeDamage(5, DamageSource.Mob, "Slime");
        Assert.Equal(line, DeathMessages.For("Player", health.LastSource, health.LastKiller));
    }

    [Theory]
    [InlineData(DamageSource.Fall)]
    [InlineData(DamageSource.Lava)]
    [InlineData(DamageSource.Drowning)]
    [InlineData(DamageSource.Heat)]
    [InlineData(DamageSource.Cold)]
    [InlineData(DamageSource.Suffocation)]
    [InlineData(DamageSource.Cactus)]
    [InlineData(DamageSource.FallingBlock)]
    public void ADeathLongAfterAFightNeverNamesTheAttacker(DamageSource source)
    {
        var health = new PlayerHealth();
        health.TakeDamage(5, DamageSource.Mob, "Goblin");

        health.TakeDamage(health.Max, source);

        Assert.True(health.IsDead);
        Assert.DoesNotContain("Goblin", DeathMessages.For("Player", health.LastSource, health.LastKiller));
    }

    [Fact]
    public void AFreshLifeForgetsWhatHurtTheOneBefore()
    {
        var health = new PlayerHealth();
        health.TakeDamage(health.Max, DamageSource.Mob, "Goblin");

        health.Respawn();

        Assert.Equal(DamageSource.None, health.LastSource);
        Assert.Null(health.LastKiller);
    }
}
