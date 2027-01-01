namespace VoxelEngine.Particles.Crumble;

/// <summary>What one sees of a piece's inside, as the block it was cut from has it.</summary>
internal enum PieceBody
{
    /// <summary>Nothing: solid matter, closed all round.</summary>
    Opaque,

    /// <summary>Glass: a shard of the block's outer sheets, open where it was cut, seen through from both sides.</summary>
    Shell,

    /// <summary>Ice (<see cref="BlockType.OneSided"/>): a tinted solid lump, closed all round, only its near side seen.</summary>
    Volume,
}
