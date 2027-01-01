using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Devour: every mob the spell hits and every wild plant it touches is a meal (<see cref="FormCast.Meals"/>), and each
/// meal makes its later hits stronger (<see cref="FormWorld.DamageFactor(FormCast, Entities.Mob)"/>, through <see cref="FormTuning.Hunger"/>).
/// A spell that lands having eaten nothing turns back on its caster: a hungry remnant flies home and bites
/// (<see cref="HungryRemnantBody"/>). A held stream only grows; it has no landing to turn back from.
/// </summary>
internal sealed class DevourTrait : ISpellTrait
{
    public string Id => "devour";

    /// <summary>On yourself: eats from the plants at your feet to feed you a little (with none it bites you).</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Graze(cast, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Hunger += strength;

    public void OnMob(in TraitHit hit) => hit.Cast.Meals++;

    public void OnCell(in TraitTouch touch)
    {
        var cell = touch.Cell;
        if (touch.Cast.World.Chunks.TryGetCell((int)cell.X, (int)cell.Y, (int)cell.Z, out var id, out _)
            && Forms.MawBody.IsPlant(id))
            touch.Cast.Meals++;
    }

    public void OnLand(in TraitLand land)
    {
        if (land.Struck || land.Cast.Meals > 0) return;
        land.Cast.World.Launch(new HungryRemnantBody(land.Cast, land.At));
    }
}
