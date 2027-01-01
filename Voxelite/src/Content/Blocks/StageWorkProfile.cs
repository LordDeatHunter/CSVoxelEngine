using VoxelEngine.Items;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What either click with a tool does to a cell of a staged block (its JSON <c>stageWork</c>, <see cref="BlockType.StageWork"/>):
/// a knife cutting a cheese moves the cell one stage on, and past the last stage the block is gone. The tool is not spent.
/// <see cref="Interaction.StageWorkInteraction"/> runs it.
/// </summary>
/// <param name="ToolTag">The item tag whose members work it.</param>
/// <param name="GivesId">The item each working gives, 0 for none.</param>
/// <param name="Sfx">The sound group a working plays, null for the block's hit sound.</param>
public sealed record StageWorkProfile(string ToolTag, ushort GivesId, string? Sfx)
{
    /// <summary>Whether <paramref name="held"/> works it.</summary>
    public bool Takes(Item? held) => held != null && ContentRegistry.IsInTag(ToolTag, held.Id);
}
