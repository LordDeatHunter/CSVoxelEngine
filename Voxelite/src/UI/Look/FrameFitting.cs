using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Look;

/// <summary>A piece on a big frame's edge.</summary>
/// <param name="Piece">The piece, drawn at the sheet's size.</param>
/// <param name="Side">Which edge it sits on: a unit step out of the panel.</param>
/// <param name="Share">How far along that edge, 0..1.</param>
/// <param name="Inward">How far its middle lies in from the frame's outer edge, in canvas units.</param>
public readonly record struct FrameFitting(SkinPiece Piece, Vector2 Side, float Share, float Inward)
{
    /// <summary>Where it goes on the frame around <paramref name="panel"/>.</summary>
    public UiRect On(UiRect panel)
    {
        var reach = SkinSheet.FrameOutset - Inward;
        var center = Side.X == 0f
            ? new Vector2(System.MathF.Round(panel.Left + panel.Size.X * Share), panel.Center.Y + Side.Y * (panel.Size.Y * 0.5f + reach))
            : new Vector2(panel.Center.X + Side.X * (panel.Size.X * 0.5f + reach), System.MathF.Round(panel.Top + panel.Size.Y * Share));
        return new UiRect(center, new Vector2(Piece.Width, Piece.Height) * Bevel.PixelSize);
    }

    /// <summary>How long the edge it sits on is.</summary>
    public float EdgeOf(UiRect panel) => Side.X == 0f ? panel.Size.X : panel.Size.Y;
}
