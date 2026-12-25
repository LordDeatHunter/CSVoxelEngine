using VoxelEngine.Commands.Definitions;

namespace VoxelEngine.Commands;

/// <summary>The game's commands, one dispatcher for every side: singleplayer runs lines on it, a server runs its
/// players' lines on it, and a connected client completes lines from it (and sends them to the server).</summary>
public static class GameCommands
{
    public static CommandDispatcher Create()
    {
        var dispatcher = new CommandDispatcher();
        HelpCommand.Register(dispatcher);
        TeleportCommand.Register(dispatcher);
        GiveCommand.Register(dispatcher);
        SpawnCommand.Register(dispatcher);
        TimeCommand.Register(dispatcher);
        WeatherCommand.Register(dispatcher);
        MistCommand.Register(dispatcher);
        FireSpreadCommand.Register(dispatcher);
        GameModeCommand.Register(dispatcher);
        FlyCommand.Register(dispatcher);
        KillCommand.Register(dispatcher);
        KillMobsCommand.Register(dispatcher);
        TamedCommand.Register(dispatcher);
        LocateCommand.Register(dispatcher);
        ConquerCommand.Register(dispatcher);
        SeedCommand.Register(dispatcher);
        OperatorCommands.Register(dispatcher);
        SayCommand.Register(dispatcher);
        StopCommand.Register(dispatcher);
        return dispatcher;
    }
}
