namespace VoxelEngine.Player;

/// <summary>What dealt the last blow to a player's pool, for the death message.</summary>
public enum DamageSource : byte
{
    /// <summary>Nothing has hurt the pool (or the source was not recorded).</summary>
    None,

    /// <summary>A mob's hit: a slime's contact, a goblin's stone or swing.</summary>
    Mob,

    /// <summary>A landing past <see cref="PlayerHealth.FallMinBlocks"/>.</summary>
    Fall,

    /// <summary>Lava contact.</summary>
    Lava,

    /// <summary>Standing against a cactus.</summary>
    Cactus,

    /// <summary>Out of air with the head under water.</summary>
    Drowning,

    /// <summary>A status effect's damage over time (burning, frostburn); the killer argument of
    /// <see cref="DeathMessages.For"/> carries the effect's death phrase.</summary>
    Magic,

    /// <summary>The heat gauge's drain past its threshold (<see cref="Climate.ClimateExposure"/>): the scorchlands, hell,
    /// the volcano.</summary>
    Heat,

    /// <summary>The cold gauge's hits past its threshold (<see cref="Climate.ClimateExposure"/>): the taiga, the frozen
    /// wasteland, a snowy peak.</summary>
    Cold,

    /// <summary>The head stuck in a block.</summary>
    Suffocation,

    /// <summary>A falling block (sand, gravel) coming down on the body.</summary>
    FallingBlock,

    /// <summary>A <c>/kill</c>; the killer argument of <see cref="DeathMessages.For"/> carries the one of
    /// <see cref="DeathMessages.CommandPhrases"/> it drew.</summary>
    Command,

    /// <summary>Hot metal or a full crucible carried in bare hands (<see cref="HotCarry"/>).</summary>
    HotCarry,

    /// <summary>Standing on a block that burns the feet (<see cref="Player.HotGround"/>).</summary>
    HotGround,

    /// <summary>An explosion, the player's own included (<see cref="Simulation.Explosives.BlastHarm"/>).</summary>
    Explosion,
}

/// <summary>
/// The death message, GL-free: the one system chat line a player's death posts, named for what
/// dealt the lethal blow — "Player was slain by Goblin", "Player fell", "Player burned in lava".
/// The wording lives here so singleplayer and a server say the same thing.
/// </summary>
public static class DeathMessages
{
    /// <summary>What may follow the player's name after a <c>/kill</c>. One is drawn as the blow lands, so the death
    /// screen and the chat say the same one.</summary>
    public static readonly string[] CommandPhrases =
    [
        "was struck down by a higher power",
        "was erased by command",
        "was unmade on the spot",
        "was removed from the world",
    ];

    /// <summary>The line for a death by <paramref name="source"/>; <paramref name="killer"/> is the
    /// mob's display name when one dealt it, and for <see cref="DamageSource.Magic"/> (the status
    /// effect's death phrase, "burned to death") and <see cref="DamageSource.Command"/> (one of
    /// <see cref="CommandPhrases"/>) the words that follow the player's name.</summary>
    public static string For(string player, DamageSource source, string? killer) => source switch
    {
        DamageSource.Magic when !string.IsNullOrEmpty(killer) => $"{player} {killer}",
        DamageSource.Magic => $"{player} was killed by magic",
        DamageSource.Command => $"{player} {(string.IsNullOrEmpty(killer) ? CommandPhrases[0] : killer)}",
        DamageSource.Mob when !string.IsNullOrEmpty(killer) => $"{player} was slain by {killer}",
        DamageSource.Mob => $"{player} was slain",
        DamageSource.Fall => $"{player} fell",
        DamageSource.Lava => $"{player} burned in lava",
        DamageSource.HotCarry => $"{player} held on to something too hot",
        DamageSource.HotGround => $"{player} stood on ground too hot",
        DamageSource.Cactus => $"{player} was pricked to death",
        DamageSource.Drowning => $"{player} drowned",
        DamageSource.Heat => $"{player} succumbed to the heat",
        DamageSource.Cold => $"{player} froze to death",
        DamageSource.Suffocation => $"{player} suffocated in a wall",
        DamageSource.FallingBlock => $"{player} was crushed by a falling block",
        DamageSource.Explosion => $"{player} was blown up",
        _ => $"{player} died",
    };
}
