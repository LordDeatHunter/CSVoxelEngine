namespace VoxelEngine.Content.Definitions;

/// <summary>JSON shape of one entry of an aspect's <c>stages</c> list.</summary>
public sealed class AspectStageDefinition
{
    /// <summary>
    /// How many different items of the aspect must have been studied to reach the stage: 1 or more, above the
    /// stage before it and no more than the aspect has items. Required.
    /// </summary>
    public int? Studies { get; set; }

    /// <summary>The spell part keys (<c>&lt;kind&gt;/&lt;name&gt;</c>) the stage teaches, at least one, never a reagent. Required.</summary>
    public string[]? Teaches { get; set; }
}
