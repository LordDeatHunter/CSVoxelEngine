using System.Collections.Generic;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/aspects/&lt;name&gt;.json</c>, one aspect of magic the codex studies. Its id is
/// the file name. Compiled by <see cref="VoxelEngine.Content.Aspects.AspectLoader"/>.
/// </summary>
public sealed class AspectDefinition
{
    /// <summary>Display name; default the file name.</summary>
    public string? Name { get; set; }

    /// <summary>One line the codex shows under the name; optional.</summary>
    public string? Description { get; set; }

    /// <summary>The aspect's sRGB color, three components in 0..1; optional.</summary>
    public float[]? Color { get; set; }

    /// <summary>
    /// The items (or blocks) that carry the aspect, each with how many of it one study spends (1 or more).
    /// Required, at least one, each a stackable item. Listed in the order the codex shows them.
    /// </summary>
    public Dictionary<string, int>? Items { get; set; }

    /// <summary>What studying teaches, by how many different items were studied. Required, at least one.</summary>
    public List<AspectStageDefinition>? Stages { get; set; }
}
