namespace VoxelEngine.Networking.Client;

/// <summary>
/// Keeps a joining client behind its loading screen until the terrain around it has streamed in from the server and
/// meshed: the same rule a singleplayer world loads by (<see cref="WorldLoadGate"/>, the same sphere and timeout), so
/// the screen's tiles vanish over a world that is there. The look is held meanwhile, as a loading world holds it, and
/// handed back the moment the gate opens. GL-free; main thread only.
/// </summary>
internal sealed class ClientJoinGate
{
    private readonly WorldLoadGate _gate =
        new(StreamingConfig.LoadReadyRadiusChunks, StreamingConfig.LoadTimeoutSeconds);

    internal ClientJoinGate(World world) => world.Camera.SuppressLook = true;

    /// <summary>Share of the ready sphere that has arrived and meshed, 0..1; never decreases.</summary>
    internal float Progress => _gate.Progress;

    /// <summary>True once the client's world may be shown and played.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Re-counts the sphere around <paramref name="world"/>'s camera and returns <see cref="IsOpen"/>.</summary>
    internal bool Update(World world, double deltaTime)
    {
        if (IsOpen) return true;
        if (!_gate.Update(world.GetChunkManager(), world.Camera.Position, deltaTime)) return false;
        IsOpen = true;
        world.Camera.SuppressLook = false;
        return true;
    }
}
