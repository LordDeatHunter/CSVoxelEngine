using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Metal's form: a volley of shards thrown from the staff's tip in a tight flat fan (<see cref="ShardsOf"/> of them,
/// more for a larger spell). Each <see cref="ShardBody"/> deals a share of the cast's damage to the first mob it
/// meets, or sticks in the wall it hits for a moment. The shards that stay in a mob are the <c>stick</c> trait's,
/// which metal's heart always carries.
/// </summary>
internal sealed class VolleyForm : ISpellForm
{
    public string Id => "volley";

    /// <summary>How many shards a volley of <paramref name="reading"/> throws.</summary>
    public static int ShardsOf(SpellReading reading) => Math.Clamp(FormFlightConfig.VolleyShards
        + (int)MathF.Round((reading.Size - FormFlightConfig.VolleyPlainSize) * FormFlightConfig.VolleyShardsPerSize),
        1, FormFlightConfig.VolleyMaxShards);

    public void Cast(FormCast cast)
    {
        cast = cast.Turned(FormSight.DirectionOf(cast));
        var count = ShardsOf(cast.Reading);
        cast.Direction.BillboardBasis(out var right, out var up);
        var landing = new SharedLanding(cast, count);
        for (var i = 0; i < count; i++)
        {
            var turn = (i - (count - 1) * 0.5f) * FormFlightConfig.VolleyFanStep;
            var lift = i % 2 == 0 ? FormFlightConfig.VolleyLift : -FormFlightConfig.VolleyLift;
            var direction = Vector3.Normalize(cast.Direction + right * MathF.Tan(turn) + up * lift);
            cast.World.Launch(new ShardBody(cast, direction, landing));
        }
    }
}
