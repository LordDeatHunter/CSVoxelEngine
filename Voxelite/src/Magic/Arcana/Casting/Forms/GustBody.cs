using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>One crescent of a gust, only seen (the blast itself lands at once): it flies out along its direction,
/// widening from the staff to <paramref name="endRadius"/>, and is over at the gust's reach or on a solid cell.</summary>
internal sealed class GustBody(FormCast cast, Vector3 direction, float reach, float endRadius)
    : SpellBody(cast, cast.Origin + direction * 0.4f, direction * FormFlightConfig.GustFlySpeed, 0.3f)
{
    private float _flown;

    public override SpellBodyShape Shape => SpellBodyShape.Gust;

    public override bool Update(float deltaTime)
    {
        var step = FormFlightConfig.GustFlySpeed * MathF.Max(0f, deltaTime);
        _flown += step;
        Position += direction * step;
        Radius = MathUtils.Lerp(0.3f, MathF.Max(0.5f, endRadius), MathUtils.Clamp01(_flown / MathF.Max(reach, 1f)));
        var (x, y, z) = Position.BlockCell();
        var solid = Cast.World.Chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id);
        return _flown < reach && !solid;
    }
}
