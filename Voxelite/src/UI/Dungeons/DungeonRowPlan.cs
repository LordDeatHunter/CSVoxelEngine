using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Dungeons;

/// <summary>Where one row of the dungeon strip goes: an icon a piece, or, when there are too many, a single icon with a
/// count beside it (<see cref="IsCounted"/>). <see cref="Icons"/> 0 is a row that is not there.</summary>
public readonly record struct DungeonRowPlan(float Left, float CenterY, int Icons, bool IsCounted)
{
    /// <summary>The room of icon <paramref name="index"/>.</summary>
    public UiRect IconAt(int index) => new(
        new Vector2(Left + index * DungeonStripLayout.PieceStride + DungeonStripLayout.PieceSize * 0.5f, CenterY),
        new Vector2(DungeonStripLayout.PieceSize));

    /// <summary>Where a counted row's count starts.</summary>
    public float CountLeft => Left + DungeonStripLayout.PieceSize + UiTheme.Space.Xs;
}
