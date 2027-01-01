using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Commands;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>The server's world as commands see it: the connected players, the world's clock (a change goes out to
/// every client at once), mobs and towers, announcements broadcast as system lines and <c>/say</c> as the server's own.
/// Main thread only.</summary>
internal sealed class ServerCommandHost(ServerState state, ServerBroadcasts broadcasts, Action<string> announce,
    Action<string> say, Action stop, IOperatorAdmin operators) : ICommandHost
{
    public IReadOnlyList<string> PlayerNames
    {
        get
        {
            var names = new List<string>(state.PlayerList.Count);
            foreach (var player in state.PlayerList)
                names.Add(player.Name);
            return names;
        }
    }

    public ICommandPlayer? FindPlayer(string name)
    {
        foreach (var player in state.PlayerList)
        {
            if (!string.Equals(player.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            return state.Clients.TryGetValue(player.Id, out var client) ? new ServerCommandPlayer(client, player, state) : null;
        }
        return null;
    }

    public double LightingTime => state.World.Clock.LightingTime;

    public void SetLightingTime(double seconds)
    {
        state.World.Clock.SetLightingTime(seconds);
        broadcasts.BroadcastTime();
    }

    public void ForceWeather(WeatherKind kind, double seconds)
    {
        state.World.Weather.Force(kind, 1f, state.World.Clock.LightingTime, seconds);
        broadcasts.BroadcastTime();
    }

    public bool FireSpread
    {
        get => state.World.Fires.SpreadEnabled;
        set => state.World.Fires.SpreadEnabled = value;
    }

    public void ForceMist(float? strength)
    {
        state.World.Weather.ForceMist(strength);
        broadcasts.BroadcastTime();
    }

    public bool ConquerGarden(Vector3 at) => state.World.Landmarks.Gardens.TryConquerNear(at);

    public bool SpawnEntity(string name, Vector3 feet) => state.World.Director.SpawnEntity(name, feet);

    public int KillMobs(MobSelector selector) => state.World.Director.KillMobs(selector);

    public int SummonTamed(ICommandPlayer player, out int left) => state.World.Director.SummonTamed(player.Name, player.Feet, out left);

    public bool RaycastBlock(Vector3 origin, Vector3 direction, float range, out Vector3 cell, out Vector3 normal) =>
        BlockRaycaster.Raycast(origin, direction, range, 0f, stopAtRange: false, state.World.GetChunkManager(), out cell, out normal,
            out _, out _, includeFluids: false);

    public TowerManager? Towers => state.World.Landmarks.Towers;

    public EntGrove? Ents => state.World.Landmarks.EntGrove;

    public IWorldSource? WorldSource => state.World.GetChunkManager().WorldSource;

    public StructureSearches Searches => state.World.Searches;

    public void Announce(string text) => announce(text);

    public void Say(string text) => say(text);

    public void StopServer() => stop();

    public IOperatorAdmin Operators => operators;
}
