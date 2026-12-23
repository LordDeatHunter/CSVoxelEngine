using VoxelEngine.Magic.Channels;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// One spell form: how a circle's heart sends the spell out (a spray, a boulder, a beam). A form is one class with a
/// parameterless constructor anywhere in the game assembly; <see cref="SpellForms"/> finds it by its <see cref="Id"/>,
/// the heart's <c>form</c> key in the aspect files, so adding a form edits no shared file. It is stateless: everything
/// about one cast arrives in the <see cref="FormCast"/>, and whatever outlives the call is a <see cref="SpellBody"/> it
/// launches. See "How to add a form" in <c>docs/agents/arcana.md</c>.
/// </summary>
internal interface ISpellForm
{
    /// <summary>The heart form key this class casts (<see cref="Content.Arcana.HeartForm.Form"/>).</summary>
    string Id { get; }

    /// <summary>
    /// What a held form shows while it is held, read on every side (the caster's own client predicts it, the others
    /// get it in the player list); the default, none, is right for a form that is not held.
    /// </summary>
    ChannelLook Channel(SpellReading reading) => default;

    /// <summary>
    /// Delivers one cast, or one tick of a held form (<see cref="FormCast.Seconds"/> long), on the authoritative side.
    /// </summary>
    void Cast(FormCast cast);
}
