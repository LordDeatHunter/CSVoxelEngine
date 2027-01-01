using System.Text.Json.Serialization;

namespace VoxelEngine.Content.Definitions;

/// <summary>
/// JSON shape of <c>assets/data/quests/pages/&lt;id&gt;.json</c>: one page of the quest book, whose id is its file name.
/// Compiled by <see cref="VoxelEngine.Content.Quests.QuestPageCompiler"/>.
/// </summary>
public sealed class QuestPageDefinition : IFileNamedDefinition
{
    /// <summary>The page's id: its file name, which quests and labels name it by.</summary>
    [JsonIgnore]
    public string? Id { get; set; }

    /// <summary>The name in the book's page list. Required, not blank.</summary>
    public string? Name { get; set; }

    /// <summary>Where the page stands in the list, lowest first (ties by id); default 0.</summary>
    public int? Order { get; set; }

    /// <summary>The block, item or <c>entity/&lt;name&gt;</c> drawn beside the name, named like a quest's icon.
    /// Required.</summary>
    public string? Icon { get; set; }
}
