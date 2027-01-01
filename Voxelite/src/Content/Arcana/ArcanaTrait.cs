namespace VoxelEngine.Content.Arcana;

/// <summary>
/// One word of the ring-effect vocabulary (<c>assets/data/arcana/traits.json</c>): what a ring orb adds to any form, the
/// form sessions' spec. The numbers are per point of strength: a trait at strength 2 costs and scales twice as much.
/// </summary>
public sealed class ArcanaTrait
{
    internal ArcanaTrait(string id, string name, string verb, string description, string self, float cost,
        float power, float reach, float size, float duration)
    {
        Id = id;
        Name = name;
        Verb = verb;
        Mood = name.ToLowerInvariant();
        Description = description;
        Self = self;
        Cost = cost;
        Power = power;
        Reach = reach;
        Size = size;
        Duration = duration;
    }

    /// <summary>The key in <c>traits.json</c> (<c>burn</c>, <c>seek</c>, ...).</summary>
    public string Id { get; }

    /// <summary>The name a screen shows.</summary>
    public string Name { get; }

    /// <summary>The verb a spell's generated description uses (<c>burns</c>, <c>seeks its target</c>).</summary>
    public string Verb { get; }

    /// <summary>How a spell with the trait feels in the circle screen's hint, before it was ever cast (<c>hot</c>).</summary>
    public string Mood { get; internal set; }

    /// <summary>What the trait does to whatever a spell reaches, in any form.</summary>
    public string Description { get; }

    /// <summary>What the trait does on a self cast (sneak + right-click).</summary>
    public string Self { get; }

    /// <summary>Mana added per point of strength; above 0, so a stronger spell always costs more.</summary>
    public float Cost { get; }

    /// <summary>The share of the form's power added per point of strength (0.1 = +10%); may be negative.</summary>
    public float Power { get; }

    /// <summary>The share of the form's reach added per point of strength.</summary>
    public float Reach { get; }

    /// <summary>The share of the form's size added per point of strength.</summary>
    public float Size { get; }

    /// <summary>The share of the form's duration added per point of strength.</summary>
    public float Duration { get; }
}
