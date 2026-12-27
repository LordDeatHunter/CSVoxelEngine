namespace VoxelEngine.Entities.Taming;

/// <summary>How a wild animal stands toward a player who holds out its food (<see cref="FoodTrust"/>).</summary>
public enum FoodMood : byte
{
    /// <summary>Plainly wild: nobody shows it food, or it is deaf to it.</summary>
    None,

    /// <summary>It stops, faces whoever holds the food and watches them; somebody coming at it too fast spooks it.</summary>
    Wary,

    /// <summary>It comes up to them, stops an arm's length short and waits, pleading.</summary>
    Hungry,

    /// <summary>Somebody came at it too fast: it runs, and is plainly wild again once they are far enough off.</summary>
    Spooked,
}
