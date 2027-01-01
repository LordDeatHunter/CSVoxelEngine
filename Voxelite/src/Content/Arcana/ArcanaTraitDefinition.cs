namespace VoxelEngine.Content.Arcana;

/// <summary>The JSON shape of one entry of <c>assets/data/arcana/traits.json</c> (keyed by trait id).</summary>
public sealed class ArcanaTraitDefinition
{
    public string? Name { get; set; }
    public string? Verb { get; set; }

    /// <summary>How a spell with the trait feels before it is known (<c>hot</c>); optional, the name in lower case when absent.</summary>
    public string? Mood { get; set; }
    public string? Description { get; set; }
    public string? Self { get; set; }
    public float? Cost { get; set; }
    public float? Power { get; set; }
    public float? Reach { get; set; }
    public float? Size { get; set; }
    public float? Duration { get; set; }
}
