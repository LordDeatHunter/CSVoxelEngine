namespace VoxelEngine.Items;

/// <summary>
/// What a grappling hook does (an item's <c>equip.grapple</c>, worn in the <see cref="GearSlot.Grapple"/> slot): how far
/// it flies before it comes back (<see cref="Reach"/>, the longest its rope ever lets out) and the top speed holding the
/// key reels its wearer in at (<see cref="ReelSpeed"/>), both in blocks and blocks a second. See
/// <c>Player.Grapple.GrappleHook</c>.
/// </summary>
public sealed record GrappleProfile(float Reach, float ReelSpeed);
