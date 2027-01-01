namespace VoxelEngine.Config;

/// <summary>
/// Swimming tuning (<see cref="VoxelEngine.Player.Swimming.SwimStroke"/>, run by
/// <see cref="VoxelEngine.Player.PlayerPhysics"/>). A swimmer holding a movement key paddles slowly and steadily
/// toward its heading; holding sprint as well turns each stroke into a boost that kicks the body along the heading
/// and costs stamina. The kick adds to the speed the body already has (momentum carries between strokes, capped at
/// <see cref="MaxSpeed"/>) and the water drags it back toward the paddle at <see cref="GlideDrag"/>. With the eye
/// under water the heading follows the look in 3D; at the surface it stays level unless the look points down steeply.
/// </summary>
public static class SwimConfig
{
    /// <summary>Seconds from one stroke to the next (the arms thrust out, then recover to the front; the player model
    /// runs the same clock). The first stroke after entering the water is ready at once.</summary>
    public const float StrokeSeconds = 1.15f;

    /// <summary>The steady paddle without sprint, in blocks/s: slow, but never stuck.</summary>
    public const float PaddleSpeed = 2.5f;

    /// <summary>How much speed a boost stroke adds along the heading, in blocks/s.</summary>
    public const float BoostSpeed = 7.5f;

    /// <summary>The fastest a boost may leave the body (its own speed, if already faster, is kept), in blocks/s.
    /// Stays well under the server's rise cap (<see cref="NetworkConfig.NetMaxRiseBlocksPerSecond"/>) and the sprint
    /// pace its slowed-move budget allows.</summary>
    public const float MaxSpeed = 9.5f;

    /// <summary>Per-second rate at which the water eases the speed back toward the paddle (or rest) after a boost:
    /// momentum glides off over a stroke or two instead of stopping dead.</summary>
    public const float GlideDrag = 1.6f;

    /// <summary>Per-second rate at which a swimmer slower than its paddle picks up to it (from rest, or turning):
    /// quicker than the glide, so the paddle answers the keys at once.</summary>
    public const float PaddleAccelRate = 5f;

    /// <summary>Backing up (back held without forward) paddles and boosts at this share.</summary>
    public const float BackFactor = 0.6f;

    /// <summary>At the surface the heading stays level unless the look points down at least this many degrees, so a
    /// floater looking down at the water and pressing forward dives instead of skimming along the top.</summary>
    public const float SurfaceDivePitchDegrees = 35f;

    /// <summary>A heading whose downward share is past this starts a dive (the body keeps a slow sink when it stops
    /// instead of floating back up).</summary>
    public const float DiveHeadingShare = 0.3f;
}
