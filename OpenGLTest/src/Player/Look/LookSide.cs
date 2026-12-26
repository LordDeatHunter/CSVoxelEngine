namespace VoxelEngine.Player.Look;

/// <summary>Which of the wearer's eyes a one-eyed piece of eyewear (<see cref="LookStyle.OneEye"/>) is worn on. Its model is
/// drawn for the right eye and mirrored for the left.</summary>
public enum LookSide : byte
{
    Right,
    Left,
}
