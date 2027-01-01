using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Quests;

/// <summary>
/// The vertical list of the quest book's pages, one row per page from <paramref name="TopLeft"/> down, shared by the game's
/// book, the DevStudio quest editor and the clicks of both. GL-free.
/// </summary>
internal readonly record struct QuestPageList(Vector2 TopLeft, float Width, int Count)
{
    public const float RowHeight = 58f;
    private const float Gap = 6f;

    /// <summary>The row of page <paramref name="index"/>.</summary>
    public UiRect Row(int index) =>
        UiRect.FromTopLeft(TopLeft + new Vector2(0f, index * (RowHeight + Gap)), new Vector2(Width, RowHeight));

    /// <summary>The whole list.</summary>
    public UiRect Bounds => UiRect.FromTopLeft(TopLeft, new Vector2(Width, MathF.Max(0f, Count * (RowHeight + Gap) - Gap)));

    /// <summary>The page whose row is under <paramref name="point"/>, or null.</summary>
    public int? RowAt(Vector2 point)
    {
        for (var i = 0; i < Count; i++)
            if (Row(i).Contains(point))
                return i;
        return null;
    }

    /// <summary>The page <paramref name="step"/> rows from <paramref name="page"/>, around the ends.</summary>
    public static int Stepped(int page, int step, int count) => ((page + step) % count + count) % count;
}
