using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Simulation.Ents;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Commands;

/// <summary>
/// The world a command runs in: singleplayer's <c>World</c>, a server's state, or a connected client that only
/// completes lines (its <see cref="FindPlayer"/> finds nobody and its effects are never asked for, since a connected
/// client sends every command line to the server).
/// </summary>
public interface ICommandHost
{
    /// <summary>The names of the players online, for player arguments.</summary>
    IReadOnlyList<string> PlayerNames { get; }

    /// <summary>The online player named exactly <paramref name="name"/> (case-insensitive), or null.</summary>
    ICommandPlayer? FindPlayer(string name);

    /// <summary>The lighting clock, in seconds.</summary>
    double LightingTime { get; }

    /// <summary>Sets the lighting clock for everyone.</summary>
    void SetLightingTime(double seconds);

    /// <summary>Whether fire spreads from a burning block to the blocks around it (<c>/firespread</c>), for everyone
    /// and saved with the world. A host without a world of its own refuses.</summary>
    bool FireSpread
    {
        get => throw new CommandException("This world has no fire");
        set => throw new CommandException("This world has no fire");
    }

    /// <summary>Holds the weather at <paramref name="kind"/> (at full strength) for <paramref name="seconds"/> of the
    /// lighting clock, for everyone. A host without weather of its own refuses.</summary>
    void ForceWeather(WeatherKind kind, double seconds) => throw new CommandException("This world has no weather");

    /// <summary>Holds the mist weather at <paramref name="strength"/> (0..1) for everyone until changed again; null
    /// returns it to its seeded drift. A host without weather of its own refuses.</summary>
    void ForceMist(float? strength) => throw new CommandException("This world has no weather");

    /// <summary>Conquers the Lost Garden near <paramref name="at"/>, as its boss's death does; false when none is near or it
    /// is conquered already. A host without a world of its own refuses.</summary>
    bool ConquerGarden(Vector3 at) => throw new CommandException("This world has no gardens");

    /// <summary>Spawns one mob of the named entity kind with its feet at <paramref name="feet"/>; false when it
    /// cannot (an unspawnable kind, a full mob cap).</summary>
    bool SpawnEntity(string name, Vector3 feet);

    /// <summary>Kills every living mob <paramref name="selector"/> picks, as a lethal blow would (each drops its
    /// loot), and returns how many.</summary>
    int KillMobs(MobSelector selector);

    /// <summary>Brings every tamed animal of <paramref name="player"/>'s to it, wherever it was left, and returns how many
    /// came; <paramref name="left"/> found no room there. A host without a world of its own refuses.</summary>
    int SummonTamed(ICommandPlayer player, out int left) => throw new CommandException("This world has no animals");

    /// <summary>The first solid block along the ray from <paramref name="origin"/> in <paramref name="direction"/>
    /// within <paramref name="range"/> blocks: its <paramref name="cell"/> and the <paramref name="normal"/> of the face
    /// the ray entered; false when it hits none.</summary>
    bool RaycastBlock(Vector3 origin, Vector3 direction, float range, out Vector3 cell, out Vector3 normal);

    /// <summary>The battle towers, so <c>/locate</c> skips a conquered one.</summary>
    TowerManager? Towers { get; }

    /// <summary>The sleeping forest ents, so <c>/locate</c> skips a slain one; null, the default, knows of none.</summary>
    EntGrove? Ents => null;

    /// <summary>Where the world's terrain comes from, so <c>/locate</c> skips a structure an imported map covers (the
    /// map holds its own terrain there); null, the default, reads every column as generated.</summary>
    IWorldSource? WorldSource => null;

    /// <summary>Where a slow <c>/locate</c> search runs off the main thread and answers once done
    /// (<c>/locate volcano</c>, whose cold site verdicts take tens of milliseconds); null, the default, searches at once.</summary>
    StructureSearches? Searches => null;

    /// <summary>A system line every player sees.</summary>
    void Announce(string text);

    /// <summary>A line every player sees as the server's own (<c>/say</c>). A host that is no server refuses.</summary>
    void Say(string text) => throw new CommandException(CommandDispatcher.MultiplayerOnlyReply);

    /// <summary>Asks the dedicated server to save and shut down (<c>/stop</c>). Any other host refuses.</summary>
    void StopServer() => throw new CommandException("There is no server to stop here");

    /// <summary>The server's operator list for <c>/op</c> and <c>/deop</c>; null in singleplayer, which has none (so
    /// those commands do not exist there).</summary>
    IOperatorAdmin? Operators { get; }
}
