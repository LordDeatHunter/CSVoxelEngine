using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Commands;
using Xunit;

namespace VoxelEngine.Tests.Commands;

/// <summary>Running a line on the command trees (<see cref="CommandDispatcher.Execute"/>) and the game's commands
/// (<see cref="GameCommands"/>).</summary>
public sealed class CommandDispatcherTests
{
    private readonly CommandDispatcher _commands;
    private readonly RecordingCommandHost _host = new();
    private readonly RecordingCommandPlayer _self;

    public CommandDispatcherTests()
    {
        TestContent.EnsureLoaded();
        _commands = GameCommands.Create();
        _self = _host.Add("Self", new Vector3(10f, 20f, 30f));
    }

    private void Run(string line, CommandPermission permission = CommandPermission.Operator) =>
        _commands.Execute(line, _host.SourceFor(_self, permission));

    [Fact]
    public void RightsHoldForAWholeSubtree()
    {
        var ran = new List<string>();
        var dispatcher = new CommandDispatcher();
        dispatcher.Register(Cmd.Literal("door")
            .Then(Cmd.Literal("knock").Executes(_ => ran.Add("knock")))
            .Then(Cmd.Literal("unlock").Requires(CommandPermission.Operator)
                .Then(Cmd.Literal("now").Executes(_ => ran.Add("now")))));
        var guest = _host.SourceFor(_self, CommandPermission.Everyone);

        dispatcher.Execute("/door unlock now", guest);
        dispatcher.Execute("/door knock", guest);
        Assert.Equal(["knock"], ran);
        Assert.DoesNotContain("unlock", dispatcher.Usage(dispatcher.FindRoot("door")!, guest));

        dispatcher.Execute("/door unlock now", _host.SourceFor(_self));
        Assert.Equal(["knock", "now"], ran);
        Assert.Contains("unlock", dispatcher.Usage(dispatcher.FindRoot("door")!, _host.SourceFor(_self)));
    }

    [Fact]
    public void AnOperatorCommandIsRefusedToEveryoneElse()
    {
        Run("/give stone 5", CommandPermission.Everyone);

        Assert.Equal(CommandDispatcher.OperatorsOnly, _host.LastReply);
        Assert.Empty(_self.Given);
    }
}
