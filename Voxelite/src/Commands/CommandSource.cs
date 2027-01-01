using System;
using System.Numerics;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Commands;

/// <summary>
/// Who runs a command line: its name and rights, where it stands (<see cref="Feet"/>, the base of <c>~</c>
/// coordinates; null for a server's terminal, which stands nowhere), the player it acts on by default
/// (<see cref="Self"/>; null on a client that only completes lines and for a server's terminal), the host the effects go
/// to, and where its answers go (<see cref="Reply"/>, a system line to that source only).
/// </summary>
public sealed record CommandSource(
    string Name,
    CommandPermission Permission,
    Vector3? Feet,
    ICommandPlayer? Self,
    ICommandHost Host,
    Action<string, ChatLink?> Reply)
{
    /// <summary>Where a line that could not run is answered, apart from the other answers (the terminal prints it as a
    /// warning); null, the default, answers it like any other.</summary>
    public Action<string>? Warn { get; init; }

    /// <summary>Tells the source why its line did not run.</summary>
    public void Refuse(string reason)
    {
        if (Warn != null) Warn(reason);
        else Reply(reason, null);
    }

    /// <summary>Whether this source may use a node that needs <paramref name="required"/>.</summary>
    public bool Allows(CommandPermission required) => Permission >= required;

    /// <summary>Whether <paramref name="root"/> exists for this source's host: a multiplayer-only command needs an
    /// operator list (<see cref="ICommandHost.Operators"/>).</summary>
    public bool Has(LiteralNode root) => !root.MultiplayerOnly || Host.Operators != null;

    /// <summary>Whether this source may run <paramref name="root"/>: it exists here and its rights allow it.</summary>
    public bool MayRun(LiteralNode root) => Has(root) && Allows(root.Permission);
}
