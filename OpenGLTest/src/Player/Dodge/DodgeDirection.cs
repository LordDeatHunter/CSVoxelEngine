namespace VoxelEngine.Player.Dodge;

/// <summary>Which way a dodge (<see cref="PlayerDodge"/>) throws the body, relative to where it faces.</summary>
public enum DodgeDirection : byte
{
    Left = 0,
    Right = 1,
    Back = 2,
}
