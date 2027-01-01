using VoxelEngine.Chunks;
using VoxelEngine.Content.Models;
using VoxelEngine.Simulation.Bells;
using VoxelEngine.Simulation.Chests;


namespace VoxelEngine.Simulation.Doors;

/// <summary>
/// What swings open and shut: the chest lids with the search that marks chests, the doors, which move whoever stands in their
/// way, and the bells. Every side runs its own. Owned by <see cref="World"/>; main thread only.
/// </summary>
internal sealed class WorldOpenables
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly DropManager _drops;

    /// <summary>The local player's magnifying glass: its search term and the chests that hold a match.</summary>
    internal ChestFilter ChestFilter { get; } = new();

    /// <summary>Which chests stand open and what their lids are playing: open while a chest has a viewer (this
    /// player's panel, or a server's players), shut when the last one leaves.</summary>
    public ChestLids ChestLids { get; } = new(ChestModel.Open, ChestModel.Close, ChestModel.Wobble);

    /// <summary>The doors that are swinging open or shut right now: drawn turning and moving the bodies in their
    /// way until the panel arrives. Every side runs its own from the state flips it sees.</summary>
    public DoorSwings DoorSwings { get; }

    /// <summary>The bells that are swinging after a stroke. Every side runs its own from the strokes it sees.</summary>
    public BellSwings BellSwings { get; }

    internal WorldOpenables(World world, ChunkManager chunks, DropManager drops)
    {
        _world = world;
        _chunks = chunks;
        _drops = drops;
        DoorSwings = new DoorSwings(chunks);
        BellSwings = new BellSwings(chunks);
    }

    /// <summary>One frame of the lids, the chest search, the doors and the bells.</summary>
    internal void Update(float deltaTime)
    {
        ChestLids.Update(deltaTime, _world.ChestPanel.OpenCell);
        // A client holds no chest contents: its server sends the matches
        ChestFilter.Update(deltaTime, _world.Inventory, _world.IsClientMode ? null : _world.Stations.Chests, _chunks,
            _world.Camera.Position);
        // A door moves whoever stands where it comes to rest: the mobs and drops where the world is authoritative, and the
        // local body on its own side (a server's players move their own, each on its client)
        DoorSwings.Update(deltaTime);
        if (!_world.IsClientMode)
            DoorPush.PushBodies(DoorSwings.Active, _world.Mobs, _drops.Drops, _chunks);
        if (!_world.IsServerMode)
            DoorPush.PushPlayer(DoorSwings.Active, _world.Camera, _chunks);
        DoorSwings.Release(_world.Director.RefreshTargets(), _world.Mobs);
        BellSwings.Update(deltaTime);
    }
}
