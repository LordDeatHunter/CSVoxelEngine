using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Repeat (Echo): a moment after a delivery the spell is delivered again from the same spot, along the same aim, once
/// per strength (<see cref="EchoBody"/>, <see cref="FieldTraitsConfig.RepeatDelaySeconds"/> apart). An echo is never
/// echoed again (<see cref="FormCast.Echo"/>), costs nothing and discovers nothing, since it runs the form directly and
/// never comes back through the cast's judge. A held form echoes once every
/// <see cref="FieldTraitsConfig.RepeatHeldGapSeconds"/> of holding, each echo standing for that much of the stream.
/// </summary>
internal sealed class RepeatTrait : ISpellTrait
{
    private const string HeldClock = "repeat";

    public string Id => "repeat";

    /// <summary>On yourself: the self effect fires again a moment later, once per strength (a repeat does not repeat).</summary>
    public void OnSelf(SelfCast cast, int strength)
    {
        if (cast.Echo) return;
        for (var i = 1; i <= strength; i++)
            cast.World.Launch(new SelfEchoBody(cast.AsEcho(), SelfCastConfig.RepeatDelaySeconds * i));
    }

    public void OnCast(FormCast cast, int strength)
    {
        if (cast.Echo) return;
        var gap = FieldTraitsConfig.RepeatHeldGapSeconds;
        if (cast.Reading.Held && !cast.World.Gate.Open(cast.Caster, HeldClock, cast.World.Now, gap)) return;
        for (var i = 1; i <= strength; i++)
            cast.World.Launch(new EchoBody(cast.AsEcho(gap), FieldTraitsConfig.RepeatDelaySeconds * i));
    }
}
