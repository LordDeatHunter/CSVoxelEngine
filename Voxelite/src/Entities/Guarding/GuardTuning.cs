namespace VoxelEngine.Entities.Guarding;

/// <summary>
/// One guarding kind's timing (<see cref="MobGuard"/>): how close a target must be, how often and how quickly it raises
/// its guard, how long it holds it and how long it stays open after, the front it covers, how long a broken guard
/// staggers it and how often a block is followed by a counter-swing. Each kind's numbers live in its config.
/// </summary>
/// <param name="Reach">Blocks: a target this close (and facing the mob) threatens it.</param>
/// <param name="RaiseChance">The chance a threatened mob raises its guard when it reconsiders.</param>
/// <param name="ChampionRaiseBonus">Added to <paramref name="RaiseChance"/> for a champion.</param>
/// <param name="ReactionMinSeconds">The shortest delay between deciding to guard and the guard being up.</param>
/// <param name="ReactionMaxSeconds">The longest such delay.</param>
/// <param name="HoldSeconds">The longest the guard stays up.</param>
/// <param name="CooldownSeconds">How long a lowered guard stays down: the opening.</param>
/// <param name="RecheckSeconds">How long a mob that chose not to guard waits before reconsidering.</param>
/// <param name="HalfAngleDegrees">Half the angle of the front the guard covers.</param>
/// <param name="StaggerSeconds">How long a heavy blow through the guard staggers the mob.</param>
/// <param name="CounterChance">The chance a block is followed at once by a counter-swing.</param>
public sealed record GuardTuning(
    float Reach, float RaiseChance, float ChampionRaiseBonus, float ReactionMinSeconds, float ReactionMaxSeconds,
    float HoldSeconds, float CooldownSeconds, float RecheckSeconds, float HalfAngleDegrees, float StaggerSeconds,
    float CounterChance);
