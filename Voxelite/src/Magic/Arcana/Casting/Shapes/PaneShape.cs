using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>A mirror pane: an upright grid of its strip's tiles across its facing (the view's velocity, scaled by one
/// plus its cracks; anchored, so a mirror never moves it), its radius the half width. Each crack takes one piece out,
/// in a fixed scattered order, so every side shows the same holes. From the side it reads as a thin wall. Close to
/// the viewer's eye (the caster's own, cast right in front of it) the pieces fade toward
/// <see cref="FieldFormsConfig.PaneNearAlpha"/>, so it never walls off the view.</summary>
internal sealed class PaneShape : ISpellShape
{
    private static readonly int[] BreakOrder = [4, 0, 8, 2, 6, 1, 7, 3, 5];

    public SpellBodyShape Shape => SpellBodyShape.Pane;

    public bool Trails => false;

    public bool Anchored => true;

    public void Draw(in ShapeBody shaped, List<SpellSprite> into)
    {
        var (body, now) = (shaped.View, shaped.Now);
        var length = body.Velocity.Length();
        var facing = length > 1e-4f ? body.Velocity / length : Vector3.UnitX;
        var cracks = Math.Max(0, (int)MathF.Round(length - 1f));
        var flat = facing with { Y = 0f };
        var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : Vector3.UnitX));
        var tint = shaped.StripTint;
        var across = FieldFormsConfig.PanePiecesAcross;
        var up = FieldFormsConfig.PanePiecesUp;
        var halfHeight = body.Radius * FieldFormsConfig.PaneHeightShare;
        var piece = 2f * body.Radius / across;
        var near = MathUtils.Clamp01((Vector3.Distance(shaped.Eye, body.Position) - FieldFormsConfig.PaneNearBlocks)
                                     / (FieldFormsConfig.PaneFarBlocks - FieldFormsConfig.PaneNearBlocks));
        var alpha = MathUtils.Lerp(FieldFormsConfig.PaneNearAlpha, FieldFormsConfig.PaneFarAlpha, near);
        for (var row = 0; row < up; row++)
        for (var column = 0; column < across; column++)
        {
            var index = row * across + column;
            if (Broken(index, cracks)) continue;
            var at = body.Position + side * (-body.Radius + piece * (column + 0.5f))
                     + Vector3.UnitY * (-halfHeight + 2f * halfHeight / up * (row + 0.5f));
            into.Add(new SpellSprite(at, piece * 1.15f, body.Sprite, false, now + index * 0.05f, tint, alpha));
        }
    }

    // Whether the piece at index is out after this many cracks
    private static bool Broken(int index, int cracks)
    {
        for (var i = 0; i < Math.Min(cracks, BreakOrder.Length); i++)
            if (BreakOrder[i] == index) return true;
        return false;
    }
}
