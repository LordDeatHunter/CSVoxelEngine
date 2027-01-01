using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>A stretch of vine lying where the front crept: it stays for its seconds and withers over the last
/// <see cref="FormFlightConfig.VineWitherSeconds"/>, its length (the view's radius) shrinking to nothing.</summary>
internal sealed class VineBody(FormCast cast, Vector3 middle, Vector3 heading, float halfLength, float seconds)
    : SpellBody(cast, middle, heading * FormFlightConfig.HeadingScale, halfLength)
{
    private readonly float _fullLength = halfLength;

    public override SpellBodyShape Shape => SpellBodyShape.Vine;

    public override float MaxLifeSeconds => seconds + 1f;

    public override bool Update(float deltaTime)
    {
        var left = seconds - Age;
        Radius = _fullLength * MathUtils.Clamp01(left / FormFlightConfig.VineWitherSeconds);
        return left > 0f;
    }
}
