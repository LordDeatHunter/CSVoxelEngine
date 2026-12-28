using System.Numerics;

namespace VoxelEngine.Mires;

/// <summary>
/// How a block swallows what stands on it (its <c>mire</c> JSON; quicksand, deep mud): a solid full cube a body passes into
/// and sinks through (<see cref="MireRules"/>). The block's <c>movementSpeed</c> is how much of its walk a body keeps in it.
/// Every rule asks <see cref="BlockType.MireOf"/> for it, never which block it is.
/// </summary>
/// <param name="Depth">How deep it drags a body that does not struggle, in blocks (feet under the surface).</param>
/// <param name="Rest">Sink speed of a body standing still or crouching, in blocks a second.</param>
/// <param name="Walk">Sink speed of a body walking.</param>
/// <param name="Struggle">Sink speed of a body jumping or sprinting, which nothing stops but the bottom.</param>
/// <param name="Jump">Share of a jump's speed left to a body still near the surface.</param>
/// <param name="Murk">The sRGB 0..1 fog an eye under it sees.</param>
/// <param name="Sound">Sound group of a body going in or working through it.</param>
/// <param name="Bubble">The sprite particle that bubbles up on its open surface (<see cref="MireBubbles"/>), or null.</param>
public sealed record MireProfile(float Depth, float Rest, float Walk, float Struggle, float Jump, Vector3 Murk, string Sound,
    string? Bubble);
