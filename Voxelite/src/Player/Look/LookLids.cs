namespace VoxelEngine.Player.Look;

/// <summary>The paints of a pair of eyes with its lids down, beside the open one (<see cref="LookStyle.Paint"/>). Each holds both
/// eyes, so any mix of them can be laid on a face.</summary>
/// <param name="Wink">The eye a style that winks keeps closed, null for any other, whose closed eye is the shut one.</param>
public sealed record LookLids(LookImage Half, LookImage Shut, LookImage? Wink)
{
    /// <summary>An eye closed for good.</summary>
    public LookImage Closed => Wink ?? Shut;
}
