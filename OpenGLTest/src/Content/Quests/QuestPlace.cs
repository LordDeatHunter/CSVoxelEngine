using System.Numerics;

namespace VoxelEngine.Content.Quests;

/// <summary>Where a quest's node stands on one page: the page's index and the position there, in grid steps.</summary>
public readonly record struct QuestPlace(int Page, Vector2 Position);
