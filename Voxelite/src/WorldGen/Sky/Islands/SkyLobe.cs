using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// One lobe of an island's body, in blocks from the island's center and ground level: an ellipse in plan whose land
/// rises up to <see cref="Top"/> over its middle and hangs up to <see cref="Bottom"/> under it, tilted as a whole.
/// <see cref="Belly"/> is how full the hull is: 2 a round bowl, more a flatter, steeper-sided one, under 2 a cone.
/// </summary>
internal readonly record struct SkyLobe(float X, float Y, float Z, float RadiusX, float RadiusZ, float Turn, float Top,
    float Bottom, float Belly = 2.4f, float TiltX = 0f, float TiltZ = 0f)
{
    /// <summary>The farthest the lobe reaches from its own middle in plan.</summary>
    internal float Radius => MathF.Max(RadiusX, RadiusZ);

    /// <summary>How far its tilt lifts or drops its rim.</summary>
    internal float TiltReach => Radius * MathF.Sqrt(TiltX * TiltX + TiltZ * TiltZ);

    /// <summary>The lobe in the column at (<paramref name="x"/>, <paramref name="z"/>), where <paramref name="relief"/> scales
    /// how high its land stands.</summary>
    internal SkyLobeColumn In(float x, float z, float relief)
    {
        var dx = x - X;
        var dz = z - Z;
        var cos = MathF.Cos(Turn);
        var sin = MathF.Sin(Turn);
        var u = (dx * cos + dz * sin) / RadiusX;
        var v = (dz * cos - dx * sin) / RadiusZ;
        var h2 = u * u + v * v;
        return new SkyLobeColumn(Y + dx * TiltX + dz * TiltZ, h2, MathF.Pow(h2, Belly * 0.5f), Top * relief, Bottom, Belly < 2f);
    }
}
