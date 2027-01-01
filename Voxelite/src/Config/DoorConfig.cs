namespace VoxelEngine.Config;

/// <summary>Tuning of the side-hinged doors' swing (<c>DoorSwings</c>).</summary>
public static class DoorConfig
{
    /// <summary>How long a door takes to swing fully open or shut, in seconds.</summary>
    public const float SwingSeconds = 0.32f;

    /// <summary>The farthest a body standing where the door will rest is moved in one tick of the swing, in blocks: a quick
    /// step aside rather than a jump. What is left when the door arrives is moved at once.</summary>
    public const float MaxPushBlocks = 0.05f;
}
