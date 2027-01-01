namespace VoxelEngine.WorldGen.Mires;

/// <summary>The two natural mires (<see cref="MirePits"/>).</summary>
public enum MireKind : byte
{
    /// <summary>The desert's.</summary>
    Quicksand,

    /// <summary>The swamp's, the jungle's and, rarely, the forest's.</summary>
    DeepMud,

    /// <summary>Black tar in the open floor of the underground jungle (<c>UnderJungleMires</c>).</summary>
    Tar,
}
