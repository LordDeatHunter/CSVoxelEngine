namespace VoxelEngine.Simulation.Maps;

/// <summary>The kind of place a map item marks (<c>use.place</c> of a <c>mark_place</c> item): each kind has its own marks
/// per player (<see cref="PlaceMarks"/>), search (<see cref="PlaceMarking.TryFindNearest"/>), map icon and label.</summary>
public enum MapPlace : byte
{
    /// <summary>A battle tower (the tower map); conquering it takes its mark away.</summary>
    Tower,

    /// <summary>A volcano, marked on its axis, the way down into its dungeon (the volcano map); its mark stays.</summary>
    Volcano,

    /// <summary>A desert pyramid, marked at the mouth of its entrance tunnel (the pyramid map); its mark stays.</summary>
    Pyramid,

    /// <summary>A Lost Garden, marked before the mouth of its hill (the lost garden map); its mark stays.</summary>
    LostGarden,

    /// <summary>A spider den, marked over its heart chest (the den map); its mark stays.</summary>
    Den,
}
