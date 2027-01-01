namespace VoxelEngine.Player.Look;

/// <summary>One of the wearer's eyes: the one a one-eyed piece of eyewear (<see cref="LookStyle.OneEye"/>) is worn on, whose model
/// is drawn for the right eye and mirrored for the left, or the one kept closed (<see cref="PlayerLook.ClosedEye"/>).</summary>
public enum LookSide : byte
{
    Right,
    Left,
}
