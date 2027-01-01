using System;
using VoxelEngine.Commands;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>Chat on the server: relays a player's line or shared waypoint to everyone, runs a command line for its sender on the shared command trees (<see cref="GameCommands"/>) and sends the server's system lines. Main thread only.</summary>
internal sealed class ServerChat
{
    private readonly ServerState _state;
    private readonly CommandDispatcher _commands = GameCommands.Create();
    private readonly ServerCommandHost _host;

    internal ServerChat(ServerState state, ServerBroadcasts broadcasts)
    {
        _state = state;
        _host = new ServerCommandHost(state, broadcasts, Announce, Say, Stop,
            new ServerOperators(state, (client, text) => SendSystem(client, text, null)));
    }

    /// <summary>What <c>/stop</c> does; null (a world hosted from the game) refuses it.</summary>
    internal Action? StopRequested { get; set; }

    internal void OnChatSend(ClientConnection client, PacketReader reader)
    {
        var text = reader.ReadString();
        if (text.Length > ChatView.MaxInputLength)
            text = text[..ChatView.MaxInputLength];
        if (string.IsNullOrWhiteSpace(text))
            return;
        // A command line runs here for the sending player (never echoed as chat);
        // anything else is chat
        if (text[0] == '/')
        {
            RunCommand(client, text);
            return;
        }
        BroadcastChat(ChatKind.Player, client.Name, text);
        Log.WriteLine($"chat: <{client.Name}> {text}");
    }

    /// <summary>A player shares a waypoint: everyone gets it as a chat line of theirs, cleaned (its name printable and cut to
    /// length); one that names none (an unknown color, a block out of bounds) is dropped.</summary>
    internal void OnWaypointShare(ClientConnection client, PacketReader reader)
    {
        if (!WaypointNetCodec.TryRead(reader, out var waypoint)) return;
        Broadcast(new ChatMessage(ChatKind.Player, client.Name, waypoint.ChatText, Waypoint: waypoint));
        Log.WriteLine($"chat: <{client.Name}> {waypoint.ChatText}");
    }

    /// <summary>
    /// Runs one command line for the player who sent it, on the same trees singleplayer uses: the player is an
    /// operator when it is in the operator list (<see cref="ServerState.IsOperator"/>), its <c>~</c> coordinates
    /// and <c>/locate</c> search start where it stands (a client holds no seed), and every answer is a system line
    /// to it, apart from what a command announces to everyone.
    /// </summary>
    private void RunCommand(ClientConnection client, string line)
    {
        if (!_state.Players.TryGetValue(client.Id, out var player)) return;
        var self = new ServerCommandPlayer(client, player, _state);
        var permission = _state.IsOperator(player.Name) ? CommandPermission.Operator : CommandPermission.Everyone;
        _commands.Execute(line, new CommandSource(player.Name, permission, self.Feet, self, _host,
            (text, link) => SendSystem(client, text, link)));
        Log.WriteLine($"command: <{client.Name}> {line}");
    }

    /// <summary>
    /// Runs one line typed in the dedicated server's terminal, with or without its leading <c>/</c>: it has every right,
    /// but is no player and stands nowhere, so what needs either is refused. Answers go to <paramref name="reply"/> and
    /// the reason a line did not run to <paramref name="warn"/>.
    /// </summary>
    internal void RunConsoleLine(string line, Action<string> reply, Action<string> warn)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        _commands.Execute(line, new CommandSource("Server", CommandPermission.Console, null, null, _host,
            (text, _) => reply(text)) { Warn = warn });
    }

    // What a command tells everyone is in the terminal too
    private void Announce(string text)
    {
        BroadcastSystem(text);
        Log.WriteLine($"chat: {text}");
    }

    private void Say(string text)
    {
        BroadcastChat(ChatKind.Server, "", text);
        Log.WriteLine($"chat: {ChatLogLayout.ServerPrefix}{text}");
    }

    private void Stop() => (StopRequested ?? throw new CommandException("This server is closed from the host's game"))();

    private static void SendSystem(ClientConnection client, string text, ChatLink? link)
    {
        using var writer = new PacketWriter(NetMessage.ChatMessage);
        ChatMessageCodec.Write(writer, new ChatMessage(ChatKind.System, "", text, link));
        client.Send(writer.ToArray());
    }

    private void BroadcastChat(ChatKind kind, string sender, string text) => Broadcast(new ChatMessage(kind, sender, text));

    private void Broadcast(in ChatMessage message)
    {
        using var writer = new PacketWriter(NetMessage.ChatMessage);
        ChatMessageCodec.Write(writer, message);
        _state.Broadcast(writer.ToArray());
    }

    internal void BroadcastSystem(string text) => BroadcastChat(ChatKind.System, "", text);
}
