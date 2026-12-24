using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>A glowing mote a glowing spell left: it hangs where it was left for its seconds, drawn small and flickering
/// (<see cref="SpellBodyShape.Mote"/>), and every side lights the cells around it with a point light of its color
/// while it lasts (<see cref="Particles.AmbientEffects"/>), so nothing of it stays in the world.</summary>
internal sealed class MoteBody(FormCast cast, Vector3 at, float seconds)
    : SpellBody(cast, at, Vector3.Zero, FieldTraitsConfig.GlowMoteRadius)
{
    public override SpellBodyShape Shape => SpellBodyShape.Mote;

    protected override float LifeSeconds => seconds;

    public override bool Update(float deltaTime) => true;
}
