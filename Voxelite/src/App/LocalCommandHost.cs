using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Commands;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.Hud;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.App;

/// <summary>Singleplayer's world as commands see it: the one local player, the world's clock, mobs and towers, and
/// the chat log for announcements. Main thread only.</summary>
internal sealed class LocalCommandHost(World world, ChatView chat) : ICommandHost
{
    private readonly LocalCommandPlayer _self = new(world, () => chat.LocalName);

    /// <summary>The local player.</summary>
    public ICommandPlayer Self => _self;

    public IReadOnlyList<string> PlayerNames => [chat.LocalName];

    public ICommandPlayer? FindPlayer(string name) =>
        string.Equals(name, chat.LocalName, StringComparison.OrdinalIgnoreCase) ? _self : null;

    public double LightingTime => world.Clock.LightingTime;

    public void SetLightingTime(double seconds) => world.Clock.SetLightingTime(seconds);

    public void ForceWeather(WeatherKind kind, double seconds) => world.Weather.Force(kind, 1f, world.Clock.LightingTime, seconds);

    public bool FireSpread
    {
        get => world.Fires.SpreadEnabled;
        set => world.Fires.SpreadEnabled = value;
    }

    public void ForceMist(float? strength) => world.Weather.ForceMist(strength);

    public bool ConquerGarden(Vector3 at) => world.Landmarks.Gardens.TryConquerNear(at);

    public bool SpawnEntity(string name, Vector3 feet) => world.Director.SpawnEntity(name, feet);

    public int KillMobs(MobSelector selector) => world.Director.KillMobs(selector);

    // The local player's key is empty (TameBond.IsOwnedBy)
    public int SummonTamed(ICommandPlayer player, out int left) => world.Director.SummonTamed("", player.Feet, out left);

    public bool RaycastBlock(Vector3 origin, Vector3 direction, float range, out Vector3 cell, out Vector3 normal) =>
        BlockRaycaster.Raycast(origin, direction, range, 0f, stopAtRange: false, world.GetChunkManager(), out cell, out normal,
            out _, out _, includeFluids: false);

    public TowerManager? Towers => world.Landmarks.Towers;

    public EntGrove? Ents => world.Landmarks.EntGrove;

    public IWorldSource? WorldSource => world.GetChunkManager().WorldSource;

    public StructureSearches Searches => world.Searches;

    public void Announce(string text) => chat.AddSystem(text);

    public IOperatorAdmin? Operators => null;
}
