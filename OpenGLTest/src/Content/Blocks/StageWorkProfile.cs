using VoxelEngine.Items;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What a click with the right thing in hand does to a cell of a staged block (its JSON <c>stageWork</c>,
/// <see cref="BlockType.StageWork"/>): it moves the cell one stage on, and past the last stage the block is gone. The
/// thing is an <c>item</c>, of which one is spent (salt rubbed into a fresh cheese), or a tool of a <c>tool</c> tag, which
/// is not and works it with either button (a knife cutting a wheel). <see cref="Interaction.StageWorkInteraction"/> runs it.
/// </summary>
/// <param name="ItemId">The item that works it and is spent, 0 when a tool does.</param>
/// <param name="ToolTag">The item tag whose members work it, null when an item does.</param>
/// <param name="OnlyStage">The one stage it can be worked in, null for every stage.</param>
/// <param name="GivesId">The item each working gives, 0 for none.</param>
/// <param name="Sfx">The sound group a working plays, null for the item's own insert sound or the block's hit sound.</param>
public sealed record StageWorkProfile(ushort ItemId, string? ToolTag, byte? OnlyStage, ushort GivesId, string? Sfx)
{
    /// <summary>Whether <paramref name="held"/> works a cell in <paramref name="state"/>.</summary>
    public bool Takes(Item? held, byte state) =>
        held != null && (OnlyStage is not { } only || only == state)
        && (ToolTag != null ? ContentRegistry.IsInTag(ToolTag, held.Id) : held.Id == ItemId);
}
