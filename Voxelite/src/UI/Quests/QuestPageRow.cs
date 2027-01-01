namespace VoxelEngine.UI.Quests;

/// <summary>What one row of the page list says besides the page's name: its tally line, whether that is all done, and
/// whether it carries the amber mark.</summary>
internal readonly record struct QuestPageRow(string Tally, bool Done, bool Marked);
