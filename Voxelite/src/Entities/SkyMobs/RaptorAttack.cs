namespace VoxelEngine.Entities.SkyMobs;

/// <summary>The attacks a <see cref="Galeraptor"/> can start (<see cref="Galeraptor.Begin"/>).</summary>
public enum RaptorAttack
{
    /// <summary>The raking swoop along a fixed line: its main attack, and the one a miss turns into an opening.</summary>
    Swoop,

    /// <summary>A fan of feathers thrown from mid range.</summary>
    Volley,

    /// <summary>A beat of the wings that pushes whoever stands close in front of it.</summary>
    Gust,

    /// <summary>A rock fetched from the ground and dropped where its target stood as it aimed.</summary>
    Boulder,
}
