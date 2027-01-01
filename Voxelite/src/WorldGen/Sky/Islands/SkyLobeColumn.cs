using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// One column of a <see cref="SkyLobe"/>: all of its density that does not change with height, worked out once for the whole
/// column. <see cref="Ground"/> is the height its land rises and its hull hangs from.
/// </summary>
internal readonly record struct SkyLobeColumn(float Ground, float Land, float Hull, float Top, float Bottom, bool Cone)
{
    /// <summary>1 in the middle of the lobe, 0 on its surface, under 0 outside.</summary>
    internal float DensityAt(float y)
    {
        var dy = y - Ground;
        if (dy >= 0f)
        {
            // Land: a gentle rise from the rim, not half a ball
            var rise = dy / Top;
            return 1f - MathF.Sqrt(Land + rise * MathF.Sqrt(rise));
        }

        var drop = -dy / Bottom;
        return 1f - MathF.Sqrt(Hull + (Cone ? drop * MathF.Sqrt(drop) : drop * drop));
    }
}
