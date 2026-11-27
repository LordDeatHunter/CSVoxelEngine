namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/spell/&lt;kind&gt;/&lt;name&gt;.json</c>. The kind comes from the folder,
/// never from a field.
/// </summary>
public sealed class SpellPartDefinition
{
    /// <summary>Display name; default the file name.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// The share of the starting mana pool (<see cref="VoxelEngine.Config.ManaConfig.StartMax"/>) the part
    /// adds to a spell's cost, in 0..1, exclusive of 0. Required, except on a reagent (default 0, which it may be).
    /// </summary>
    public float? CostShare { get; set; }

    /// <summary>How complex the part is, 0 or more; the recipe's summed complexity feeds its fizzle chance. Required, except on a reagent (default 0).</summary>
    public float? Complexity { get; set; }

    /// <summary>The part's tags, at least one, lowercase: what a staff tier allows (a part passes when any tag is allowed). A reagent carries none: its staff's sockets gate it.</summary>
    public string[]? Tags { get; set; }

    /// <summary>Modifier, shape or reagent: the factor the part multiplies a spell's damage by; default 1.</summary>
    public float? DamageFactor { get; set; }

    /// <summary>Modifier, shape or reagent: the factor the part multiplies a spell's range (bolt flight, beam reach) by; default 1.</summary>
    public float? RangeFactor { get; set; }

    /// <summary>Modifier, shape or reagent: the factor the part multiplies a spell's radius (aura, burst, chain reach) by; default 1.</summary>
    public float? RadiusFactor { get; set; }

    /// <summary>Modifier, shape or reagent: the factor the part multiplies a bolt's flight speed by; default 1.</summary>
    public float? SpeedFactor { get; set; }

    /// <summary>Modifier, shape or reagent: the factor the part multiplies the element's status effect duration by; default 1.</summary>
    public float? EffectFactor { get; set; }

    /// <summary>Modifier or reagent: the factor the part multiplies the stage's mana cost by; default 1.</summary>
    public float? CostFactor { get; set; }

    /// <summary>Modifier or reagent: how many more mobs a chain trigger jumps to, 0 or more; default 0.</summary>
    public int? ExtraTargets { get; set; }

    /// <summary>Reagent only, required: the item (or block) the reagent is, spent when the spell is bound.</summary>
    public string? Item { get; set; }

    /// <summary>Reagent only: how many of <see cref="Item"/> one bind spends, 1 or more; default 1.</summary>
    public int? Count { get; set; }

    /// <summary>
    /// Shape only: true makes the shape channeled, held rather than cast. While the cast button is held it is
    /// delivered again every <see cref="VoxelEngine.Config.SpellConfig.ChannelTickSeconds"/>, the spell's cost
    /// is mana per second, and each delivery deals <see cref="VoxelEngine.Config.SpellConfig.ChannelDamageShare"/>
    /// of a cast's damage. Default false.
    /// </summary>
    public bool? Channel { get; set; }

    /// <summary>
    /// Element only: how much the element's beam glows, 0..1 (default 0): its share of the beam's light the bloom blurs.
    /// A fiery or icy element glows; one whose light is not its own (nature) draws a plain beam.
    /// </summary>
    public float? Glow { get; set; }

    /// <summary>
    /// The reach in blocks of an <c>aura</c> shape and of a <c>burst</c> or <c>chain</c> trigger, required on
    /// those and refused everywhere else.
    /// </summary>
    public float? Radius { get; set; }

    /// <summary>
    /// Trigger only, required: what happens where the spell lands, <c>burst</c> (the element around the hit),
    /// <c>chain</c> (it jumps to the nearest other mobs) or <c>payload</c> (the next stage is cast from the hit).
    /// </summary>
    public string? OnHit { get; set; }

    /// <summary>A <c>chain</c> trigger only, required: how many other mobs the hit jumps to, 1 or more.</summary>
    public int? Targets { get; set; }

    /// <summary>
    /// Element only: the name of the status effect (<c>assets/data/effects/&lt;name&gt;.json</c>) the element
    /// applies on hit; none when unset. Must name a loaded effect.
    /// </summary>
    public string? Effect { get; set; }

    /// <summary>
    /// Element only: what the element does to the cells it lands on, as flag names (<c>ignite</c>,
    /// <c>freeze</c>, <c>thaw</c>, <c>prime</c>, <c>light</c>, <c>grow</c>), each at most once; none when unset.
    /// </summary>
    public string[]? Impact { get; set; }

    /// <summary>
    /// Element only, and only with the <c>grow</c> impact: the tree species
    /// (<c>assets/data/trees/&lt;name&gt;.json</c>) the element plants on bare ground; none when unset.
    /// </summary>
    public string? Plant { get; set; }

    /// <summary>Shape only: how the shape delivers its element, <c>projectile</c> (the default), <c>self</c>, <c>beam</c> or <c>aura</c>.</summary>
    public string? Delivery { get; set; }
}
