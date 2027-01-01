namespace VoxelEngine.Content.Blocks;

/// <summary>
/// The pose the player holds while a timed use charges (<c>use.seconds</c>), from the <c>use.pose</c>
/// field of <c>assets/data/items/&lt;group&gt;/&lt;name&gt;.json</c>.
/// </summary>
public enum UsePose
{
    /// <summary>The hand raised in front of the chest presenting the item (a firestarter); the default for every use
    /// but a timed heal.</summary>
    Raise,

    /// <summary>
    /// A bow's two-handed draw: the item arm held out forward, the other arm pulling back to the cheek
    /// as the charge rises, the shoulders turning side-on. It holds at full draw until released (the
    /// use never runs by itself), and letting go snaps the arms back.
    /// </summary>
    Bow,

    /// <summary>Bring food to the mouth for a series of bites.</summary>
    Eat,

    /// <summary>Wind the item round the other forearm (a bandage): the free arm comes up across the body, the hand goes
    /// round it turn by turn and pulls the end tight. The default for a timed heal that is not eaten.</summary>
    Wrap,

    /// <summary>Bring a cup or a bucket to the mouth and tip it over a few swallows, the head leaning back. The default for
    /// a timed drink.</summary>
    Drink,
}
