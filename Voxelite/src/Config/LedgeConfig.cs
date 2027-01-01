namespace VoxelEngine.Config;

/// <summary>
/// Ledge climbing tuning (worn gear with the <c>ledge_climb</c> ability, <see cref="VoxelEngine.Player.Ledge.LedgeClimb"/>):
/// where a ledge can be caught, how the body hangs from it, how fast it pulls up and slides back, and what the grip costs
/// from stamina.
/// </summary>
public static class LedgeConfig
{
    /// <summary>How far above the ledge's top edge the eye hangs: the head just over the edge, the hands on it.</summary>
    public const float HangEyeAboveTop = 0.1f;

    /// <summary>
    /// How far under the hang eye the eye may still be when the ledge is caught. A standing jump's eye peaks 3.4 blocks
    /// over the ground it left: 0.3 over a 3-block wall's hang eye and 0.7 under a 4-block wall's, so this reach
    /// catches the first on the way up and never the second.
    /// </summary>
    public const float GrabReachBelow = 0.25f;

    /// <summary>How far over the hang eye the eye may be when the ledge is caught (a body falling past the edge).</summary>
    public const float GrabReachAbove = 0.5f;

    /// <summary>How far in front of the body's face a wall may be and still be caught, in blocks.</summary>
    public const float GrabReachForward = 0.8f;

    /// <summary>How deep past a wall's face its top must be solid and clear for the hands, in blocks; also the step the
    /// reach forward is searched in, so a stair's riser behind its tread is no obstacle.</summary>
    public const float GripDepth = 0.3f;

    /// <summary>The widest angle between the body's heading and the wall's inward normal a grab still takes, in degrees.</summary>
    public const float GrabFacingDegrees = 50f;

    /// <summary>The free height the hands need over the ledge's top edge, in blocks.</summary>
    public const float HandClearance = 0.3f;

    /// <summary>
    /// How far over the top the body moves at the end of a climb, past the edge: the body's depth and a hair, so the
    /// whole footprint stands on the top.
    /// </summary>
    public const float OverDistance = 0.65f;

    /// <summary>
    /// How far over the top a climb must get, at least, when something on the top stops it short of
    /// <see cref="OverDistance"/> (a stair's riser): the body stands where it was stopped if it rests on the top there.
    /// </summary>
    public const float MinOverDistance = 0.1f;

    /// <summary>How fast the body moves along the climb path while forward is held, in blocks a second.</summary>
    public const float ClimbSpeed = 1.1f;

    /// <summary>How fast the body slides back along the path to the hang once forward is let go, in blocks a second.</summary>
    public const float SlideBackSpeed = 0.8f;

    /// <summary>How fast the body settles from where it caught the ledge onto the hang, per second (an exponential ease).</summary>
    public const float SettleRate = 18f;

    /// <summary>Stamina a second the hang costs: a full pool hangs for about a minute.</summary>
    public const float HangDrainPerSecond = 1.5f;

    /// <summary>Stamina a second pulling up costs: a few times the hang, well under a sprint.</summary>
    public const float ClimbDrainPerSecond = 5f;

    /// <summary>
    /// The server's tolerance on how far from the wall a body reported on a ledge may be (the client presses against it
    /// in sweep steps of <c>BoxSweep.StepSize</c>), in blocks.
    /// </summary>
    public const float NetContactSlack = 0.12f;

    /// <summary>The server's slack on how far under the eye a held ledge's top may be, beyond the climb's own path.</summary>
    public const float NetTopSlack = 0.1f;

    /// <summary>How loud the grip of a caught ledge is (the equip creak), 0..1.</summary>
    public const float GrabVolume = 0.6f;

    /// <summary>How fast the hang-and-climb pose eases in and out, per second.</summary>
    public const float PoseBlendRate = 14f;
}
