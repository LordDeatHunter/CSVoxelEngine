using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Seek: the spell has a will of its own. Each form reads <see cref="FormTuning.Seek"/>: a bolt curves to the
/// nearest mob, a boulder rolls after one once it lands, a pane walks forward, a bubble drifts after a mob, a slam and a
/// singularity settle on one, a ring bends toward one, a maw and a spirit sense further, and a held stream or beam
/// leans onto the nearest mob near its aim.</summary>
internal sealed class SeekTrait : ISpellTrait
{
    public string Id => "seek";

    /// <summary>On yourself: a small helper spirit follows you and strikes what hits you.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.CallSpirit(cast, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Seek += strength;
}
