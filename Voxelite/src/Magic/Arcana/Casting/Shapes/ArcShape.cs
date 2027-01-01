using System;
using System.Collections.Generic;
using VoxelEngine.Magic.Sprites;

namespace VoxelEngine.Magic.Arcana.Casting.Shapes;

/// <summary>An arc of lightning: a chain of short jagged stretches between its two ends, each showing another frame
/// of the strip every few hundredths of a second, so the whole arc flickers.</summary>
internal sealed class ArcShape : ISpellShape
{
    private const float StretchBlocks = 1.6f;
    private const float FlickerSeconds = 0.04f;
    private const int Frames = 4;
    private const float FrameSeconds = 0.05f;

    public SpellBodyShape Shape => SpellBodyShape.Arc;

    public void Draw(in ShapeBody body, List<SpellSprite> into)
    {
        var half = body.View.Radius;
        if (half <= 0.02f) return;
        var heading = body.Heading;
        var stretches = Math.Clamp((int)MathF.Ceiling(half * 2f / StretchBlocks), 1, 16);
        var stretchHalf = half / stretches;
        var width = Math.Clamp(half * 0.16f, 0.4f, 1.6f);
        var flicker = (int)(body.Now / FlickerSeconds);
        var start = body.View.Position - heading * half;
        for (var i = 0; i < stretches; i++)
        {
            // A frame of its own for every stretch, changed with every flicker
            var frame = (int)(body.Unit(i * 31 + flicker) * Frames) % Frames;
            into.Add(new SpellSprite(start + heading * (stretchHalf * (2 * i + 1)), width, ShapeStrips.Arc, false,
                frame * FrameSeconds + 0.001f, body.Tint, 1f) { Axis = heading * stretchHalf });
        }
    }
}
