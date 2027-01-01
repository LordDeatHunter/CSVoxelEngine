namespace VoxelEngine.Player.Look;

/// <summary>
/// A healed scar (<c>assets/data/look/scars/&lt;id&gt;.json</c>): a <paramref name="Paint"/> in the layout of the body's skin, in
/// grays that take the skin's color (<see cref="LookTint"/>). A character wears any number that do not exclude each other
/// (<see cref="Scars.Exclude"/>).
/// </summary>
/// <param name="Side">Which of the wearer's sides it is on, null for a place in the middle of the body.</param>
public sealed record Scar(string Id, string Name, int Order, ScarPlace Place, LookSide? Side, LookImage Paint)
{
    public ScarRegion Region => Place switch
    {
        <= ScarPlace.Chin => ScarRegion.Face,
        <= ScarPlace.Back => ScarRegion.Torso,
        <= ScarPlace.Hand => ScarRegion.Arms,
        _ => ScarRegion.Legs,
    };

    /// <summary>Whether <paramref name="other"/> is on the same place of the same side, so that one takes the other's.</summary>
    public bool SharesPlaceWith(Scar other) => Place == other.Place && Side == other.Side;
}
