using System;
using System.Numerics;
using VoxelEngine.Networking;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>An arc of lightning between two points, only seen: it stands for
/// <see cref="FormFlightConfig.ArcSeconds"/> (or the seconds given) and is gone. Its view carries the middle, the
/// heading and half the length, cut to what a frame may carry.</summary>
internal sealed class ArcBody(FormCast cast, Vector3 from, Vector3 to, float seconds = FormFlightConfig.ArcSeconds)
    : SpellBody(cast, (from + to) * 0.5f, HeadingOf(from, to), MathF.Min(Vector3.Distance(from, to) * 0.5f, SpellBodiesCodec.MaxRadius))
{
    public override SpellBodyShape Shape => SpellBodyShape.Arc;

    public override bool Update(float deltaTime) => Age < seconds;

    private static Vector3 HeadingOf(Vector3 from, Vector3 to)
    {
        var way = to - from;
        return (way.LengthSquared() > 1e-6f ? Vector3.Normalize(way) : Vector3.UnitY) * FormFlightConfig.HeadingScale;
    }
}
