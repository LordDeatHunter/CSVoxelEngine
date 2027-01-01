namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// What the terrain one <see cref="OutpostGallery"/> crosses asks of it, read from the finished terrain once per site
/// (<see cref="OutpostPlans"/>), so every chunk the gallery crosses stamps the same bridge. Each array is indexed by
/// the step along the gallery.
/// </summary>
/// <param name="Open">Bits 0..2: whether the floor cell under the left, middle and right lane is open cave, so the
/// gallery is a bridge there.</param>
/// <param name="DropLeft">At a frame step over open cave, how many cells the left prop runs down under the deck to
/// the ground; -1 for none (solid floor, or a gap too deep).</param>
/// <param name="DropRight">The right prop's, like <paramref name="DropLeft"/>.</param>
/// <param name="SideRopeStep">The frame step a rope hangs off the bridge's side at, or -1.</param>
/// <param name="SideRopeLength">That rope's cells, from under its beam down to the cave floor.</param>
/// <param name="EndRopeLength">The cells of the rope hung past the gallery's open end, or 0.</param>
/// <param name="EndChest">Whether the gallery ends in rock with a chest at its face.</param>
public sealed record OutpostBridge(byte[] Open, sbyte[] DropLeft, sbyte[] DropRight, int SideRopeStep,
    int SideRopeLength, int EndRopeLength, bool EndChest);
