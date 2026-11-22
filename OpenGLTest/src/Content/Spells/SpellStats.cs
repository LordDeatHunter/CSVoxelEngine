namespace VoxelEngine.Content.Spells;

/// <summary>
/// What a <see cref="SpellRecipe"/> compiles to. <paramref name="Cost"/> is in mana
/// (<see cref="VoxelEngine.Config.ManaConfig.StartMax"/> times the summed part shares), the same unit
/// <see cref="VoxelEngine.Player.PlayerMana.TrySpend"/> takes. Every number is computed even for an invalid
/// recipe, so a builder can show it; a cast must check <see cref="IsValid"/> first.
/// </summary>
/// <param name="Verdict">Whether the recipe may be cast, or the first rule it breaks.</param>
/// <param name="Cost">The mana one cast spends.</param>
/// <param name="Complexity">The parts' summed complexity.</param>
/// <param name="FizzleChance">The chance, 0..1, that a cast fizzles (<see cref="SpellRecipe.FizzleChanceFor"/>).</param>
/// <param name="DamageFactor">The product of the parts' damage factors.</param>
/// <param name="RangeFactor">The product of the parts' range factors.</param>
/// <param name="RadiusFactor">The product of the parts' radius factors (an aura's, a burst's and a chain's reach).</param>
/// <param name="SpeedFactor">The product of the parts' speed factors (a bolt's flight speed).</param>
/// <param name="EffectFactor">The product of the parts' effect factors (how long the element's status effect lasts).</param>
/// <param name="ExtraTargets">The parts' summed extra chain targets.</param>
/// <param name="Channeled">Whether the recipe's shape is channeled: <paramref name="Cost"/> is then mana per second of holding
/// the cast (<see cref="TickCost"/> is what one delivery spends) and each delivery deals a share of a cast's damage.</param>
public readonly record struct SpellStats(SpellVerdict Verdict, float Cost, float Complexity, float FizzleChance,
    float DamageFactor, float RangeFactor, float RadiusFactor = 1f, float SpeedFactor = 1f, float EffectFactor = 1f, int ExtraTargets = 0, bool Channeled = false)
{
    /// <summary>Whether the recipe may be cast.</summary>
    public bool IsValid => Verdict == SpellVerdict.Valid;

    /// <summary>
    /// The mana one delivery spends: <see cref="Cost"/> for a cast, and for a channeled spell
    /// <see cref="Cost"/> times <see cref="VoxelEngine.Config.SpellConfig.ChannelTickSeconds"/>, so holding it
    /// drains <see cref="Cost"/> a second.
    /// </summary>
    public float TickCost => Channeled ? Cost * SpellConfig.ChannelTickSeconds : Cost;

    /// <summary>
    /// The least time between two deliveries: the cast cooldown, or for a channeled spell
    /// <see cref="VoxelEngine.Config.SpellConfig.ChannelPaceShare"/> of the channel tick, so a held button
    /// that repeats exactly on the tick is never refused over frame timing.
    /// </summary>
    public float IntervalSeconds => Channeled
        ? SpellConfig.ChannelTickSeconds * SpellConfig.ChannelPaceShare
        : SpellConfig.CastCooldownSeconds;
}
