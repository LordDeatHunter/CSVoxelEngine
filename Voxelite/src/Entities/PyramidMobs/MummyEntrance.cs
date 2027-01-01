namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>How a <see cref="Mummy"/> comes into the world, which picks the clip it opens with: none (a restored or
/// scripted mummy stands at once), up out of the sand (the <c>spawn</c> clip, a surface mummy at night) or up out of
/// its sarcophagus (the <c>rise</c> clip). Sent to a client's mirror while the clip still plays.</summary>
public enum MummyEntrance : byte
{
    None,
    Sand,
    Rise,
}
