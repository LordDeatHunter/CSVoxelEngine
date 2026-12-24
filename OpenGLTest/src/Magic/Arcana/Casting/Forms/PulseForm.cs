namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Echo's form: a ring of sound that leaves the staff's tip and flies along the aim through walls, growing as it goes,
/// shoving and hurting the mobs it passes and shattering the glass and ice the world generated (<see cref="PulseBody"/>).
/// </summary>
internal sealed class PulseForm : ISpellForm
{
    public string Id => "pulse";

    public void Cast(FormCast cast) => cast.World.Launch(new PulseBody(cast));
}
