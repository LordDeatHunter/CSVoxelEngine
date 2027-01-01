using System.Collections.Generic;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Echo's form: a ring of sound that leaves the staff's tip and flies along the aim through walls, growing as it goes,
/// shoving and hurting the mobs it passes and shattering the glass and ice the world generated (<see cref="PulseBody"/>).
/// It already does all that phase would, so phase adds nothing to it.
/// </summary>
internal sealed class PulseForm : ISpellForm
{
    public string Id => "pulse";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    public IReadOnlyList<string> AddsNothing { get; } = ["phase"];

    public void Cast(FormCast cast) => cast.World.Launch(new PulseBody(cast));
}
