namespace VoxelEngine.UI.Circle;

/// <summary>What a press on BIND comes to (<see cref="CircleScreenView.PressBind"/>).</summary>
public enum CircleBindStep : byte
{
    /// <summary>The circle cannot be bound; the notice says why.</summary>
    Refused,

    /// <summary>The slot already holds a spell: the screen asks, and the next press binds.</summary>
    Asked,

    /// <summary>Bind it now.</summary>
    Bind,
}
