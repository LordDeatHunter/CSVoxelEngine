namespace VoxelEngine.Magic.Arcana.Casting.Self.Hearts;

/// <summary>Mirror on yourself: a pane that turns with you and returns arrows and enemy spells (<see cref="WardPaneBody"/>).</summary>
internal sealed class PaneHeart : ISelfHeart
{
    public string Id => "pane";

    public void Cast(SelfCast cast)
    {
        SelfEffects.RaisePane(cast, cast.HeartStrength);
    }
}
