namespace VoxelEngine.Content.Stations;

/// <summary>Which arcana work a block is (its <c>arcanaWork.kind</c>): what smelts things into aspect gas, or what fills
/// orbs with it.</summary>
public enum ArcanaWorkKind : byte
{
    /// <summary>The lower half of an alembic: smelts what it holds into aspect gas that lies in its glass upper half.</summary>
    Alembic,

    /// <summary>An orb table: fills empty orbs with the one aspect's gas it is set to.</summary>
    OrbTable,
}
