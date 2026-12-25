namespace VoxelEngine.Items;

/// <summary>
/// How a glider carries its wearer (an accessory's <c>equip.glide</c>), in blocks a second: held level it settles at
/// <paramref name="Speed"/> forward and <paramref name="Sink"/> down, in its steepest dive at <paramref name="DiveSpeed"/>
/// and <paramref name="DiveSink"/>. <paramref name="Model"/> is the Blockbench project held overhead: its origin between the
/// two fists, its front toward -Z. See <c>Player.Glide.GlideRules</c>.
/// </summary>
public sealed record GlideProfile(float Speed, float Sink, float DiveSpeed, float DiveSink, string Model);
