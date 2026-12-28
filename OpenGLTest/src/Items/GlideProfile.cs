namespace VoxelEngine.Items;

/// <summary>
/// How a glider carries its wearer (<c>equip.glide</c>, worn in the <see cref="GearSlot.Glider"/> slot), in blocks a
/// second: held level it settles at <paramref name="Speed"/> forward and <paramref name="Sink"/> down, in its steepest dive
/// at <paramref name="DiveSpeed"/> and <paramref name="DiveSink"/>. <paramref name="Model"/> is the Blockbench project held
/// overhead: its origin between the two fists, its front toward -Z. A <paramref name="Parachute"/> does not fly after the
/// look: it sinks straight down at <paramref name="Sink"/>, the movement keys steer it at up to <paramref name="Speed"/>,
/// its dive pair is its level one, and its model is held by a stem at the origin. See <c>Player.Glide.GlideRules</c>.
/// </summary>
public sealed record GlideProfile(float Speed, float Sink, float DiveSpeed, float DiveSink, string Model,
    bool Parachute = false);
