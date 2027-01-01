namespace VoxelEngine.Simulation.Signs;

/// <summary>Which side of the board a sign's lines keep to. The values are the wire's byte.</summary>
public enum SignAlign : byte
{
    /// <summary>Centered, as a sign is until its writer picks otherwise.</summary>
    Center = 0,
    Left = 1,
    Right = 2,
}
