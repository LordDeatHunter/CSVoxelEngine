using System;
using System.Numerics;
using VoxelEngine.Lod;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Settings;
using VoxelEngine.UI;

namespace VoxelEngine.Chunks.Streaming;

/// <summary>
/// What streams the world in round its players: the focus, the generation workers, the far LOD and, while a saved world opens,
/// the loading budgets and the gate that says when the chunks round the player are there. Owned by <see cref="World"/>; main
/// thread only.
/// </summary>
internal sealed class WorldStreaming
{
    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly ChunkGenerationWorker _generation;

    // Readiness of the chunks around the player while Loading; null for a world that starts
    // Playing (no save store)
    private WorldLoadGate? _loadGate;

    // Scratch for the server's player eyes handed to Focus, so a frame allocates nothing
    private Vector3[] _focusEyes = new Vector3[4];

    /// <summary>The far land drawn beyond the chunks.</summary>
    internal LodManager Lod { get; }

    /// <summary>
    /// Where chunks stream: around every connected player on a server (<see cref="World.ServerPlayers"/>),
    /// and around the camera otherwise - in singleplayer, on a client, and on a server while nobody
    /// is online. Refreshed every frame right before the chunk update (<see cref="UpdateFocus"/>);
    /// the chunk manager and the generation workers both read it, so chunks load around each player
    /// and unload only outside every player's radius.
    /// </summary>
    public StreamingFocus Focus { get; } = new();

    /// <summary>How far loading got, 0..1 and never decreasing; 1 for a world that never loaded.</summary>
    public float LoadProgress => _loadGate?.Progress ?? 1f;

    /// <summary>
    /// True when the world started playing because <see cref="StreamingConfig.LoadTimeoutSeconds"/>
    /// ran out rather than because its ready sphere was meshed. A loading screen can report it; the
    /// lifecycle tests assert it stays false.
    /// </summary>
    public bool LoadTimedOut => _loadGate?.TimedOut ?? false;

    internal WorldStreaming(World world, ChunkManager chunks, ChunkGeometryPool lodGeometry)
    {
        _world = world;
        _chunks = chunks;
        // Seeded before the workers start, so they generate around the spawn from the first
        // scan rather than idling until the first frame publishes a focus
        UpdateFocus();
        _generation = new ChunkGenerationWorker(_chunks, Focus);
        Lod = new LodManager(lodGeometry);
        Lod.WorldSource = _chunks.WorldSource;
    }

    /// <summary>Starts the workers; <paramref name="worldDirectory"/> is the save folder the far LOD keeps its scan in.</summary>
    internal void Start(string? worldDirectory)
    {
        // A client never generates: its chunks stream from the server (ClientChunkStreamer).
        if (!_world.IsClientMode)
            _generation.Start();
        // A server never renders the far LOD, so it does not start the LodGen threads. A client
        // gets its far LOD from the server (S2), so it starts none either.
        // A source without a far LOD (a void test world) starts none either.
        if (!_world.IsClientMode && _chunks.WorldSource.DrawsFarLod)
            Lod.StartScanning(_chunks, Focus, () => _generation.NearRingComplete,
                worldDirectory);
        if (!_world.IsServerMode && !_world.IsClientMode && _chunks.WorldSource.DrawsFarLod)
            Lod.Start(_world.Camera);
        else if (_world.IsClientMode)
            Lod.BindCamera(_world.Camera);
    }

    /// <summary>Opens the loading gate and raises the streaming budgets until <see cref="EndLoading"/>.</summary>
    internal void BeginLoading()
    {
        _loadGate = new WorldLoadGate(StreamingConfig.LoadReadyRadiusChunks,
            StreamingConfig.LoadTimeoutSeconds);
        _chunks.MeshUploadBudget = StreamingConfig.LoadingMeshUploadsPerFrame;
        _chunks.DirtyStartBudget = StreamingConfig.LoadingDirtyChunksPerFrame;
        Lod.UploadBudget = StreamingConfig.LoadingLodUploadsPerFrame;
    }

    /// <summary>One loading frame of the gate; true once the ready sphere round the player is meshed.</summary>
    internal bool UpdateLoadGate(double deltaTime) => _loadGate!.Update(_chunks, _world.Camera.Position, deltaTime);

    /// <summary>Brings the play budgets back.</summary>
    internal void EndLoading()
    {
        _chunks.MeshUploadBudget = StreamingConfig.MaxMeshUploadsPerFrame;
        _chunks.DirtyStartBudget = StreamingConfig.MaxDirtyChunksPerFrame;
        Lod.UploadBudget = StreamingConfig.MaxLodUploadsPerFrame;
    }

    /// <summary>One frame of streaming round the players as they stand now, then of the far LOD; the chunk update times
    /// itself, as ChunkUnload / ChunkApply / ChunkDirty.</summary>
    internal void Update(double deltaTime)
    {
        UpdateFocus();
        _chunks.Update(Focus.Chunks);
        UpdateLod(deltaTime);
    }

    /// <summary>
    /// Moves a server world's headless camera to <paramref name="position"/>. The camera is the
    /// chunk-streaming focus only while no player is connected (see <see cref="Focus"/>); once
    /// players are, chunks stream around each of them instead. No-op for a normal world, whose
    /// camera is driven by input.
    /// </summary>
    public void SetServerFocus(Vector3 position)
    {
        if (!_world.IsServerMode)
            return;
        _world.Camera.TestTeleport(position, _world.Camera.Yaw, _world.Camera.Pitch);
    }

    /// <summary>
    /// Publishes this frame's streaming foci: every connected player's position on a server with
    /// players online, the camera otherwise. <see cref="StreamingFocus"/> republishes only when a
    /// focus changed chunk or the set changed, so a still frame allocates nothing.
    /// </summary>
    private void UpdateFocus()
    {
        var players = _world.ServerPlayers;
        if (!_world.IsServerMode || players.Count == 0)
        {
            Focus.SetEye(_world.Camera.Position);
            return;
        }

        if (_focusEyes.Length < players.Count)
            _focusEyes = new Vector3[Math.Max(players.Count, _focusEyes.Length * 2)];
        for (var i = 0; i < players.Count; i++)
            _focusEyes[i] = players[i].Position;
        Focus.SetEyes(_focusEyes.AsSpan(0, players.Count));
    }

    // The far LOD, as far out as this player's option says; a server draws none
    private void UpdateLod(double deltaTime)
    {
        FrameProfiler.Begin(ProfileSection.Lod);
        if (!_world.IsServerMode) Lod.DistantRadius = FarDistances.DistantRadius(GameSettings.FarDistance);
        // Near chunks come first: the far land makes room for them
        if (_chunks.TakeOutOfMemory()) Lod.ShedFarthest();
        Lod.Update(_chunks, deltaTime);
        FrameProfiler.End(ProfileSection.Lod);
    }

    /// <summary>Stops and joins the generation and LOD threads alone (a failed construction); false when one outlived its
    /// wait.</summary>
    internal bool StopThreads() => _generation.Stop() & Lod.Stop();

    /// <summary>Stops and joins everything that reads this world's chunks or worldgen; false when something outlived its
    /// wait. All are told first: a chunk worker may be waiting for a column a LOD worker is building.</summary>
    internal bool Stop()
    {
        _generation.BeginStop();
        Lod.BeginStop();
        var genStopped = _generation.Stop();
        var lodStopped = Lod.Stop();
        var searched = _world.Searches.Stop(TimeSpan.FromMilliseconds(SaveConfig.MeshDrainTimeoutMs));
        var drained = _chunks.DrainMeshWork(TimeSpan.FromMilliseconds(SaveConfig.MeshDrainTimeoutMs));
        return genStopped && lodStopped && searched && drained;
    }

    /// <summary>Gives every chunk and LOD slice back to the shared pools; only once <see cref="Stop"/> returned true.</summary>
    internal void ReleaseAll()
    {
        _chunks.ReleaseAll();
        Lod.ReleaseAll();
    }
}
