using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Commands;
using VoxelEngine.Effects.Sky;
using VoxelEngine.UI.Hud;
using Xunit;

namespace VoxelEngine.Tests.Commands;

/// <summary>
/// Running a line on the command trees (<see cref="CommandDispatcher.Execute"/>) and the game's commands
/// (<see cref="GameCommands"/>): a token goes to the first branch that parses it, rights hold for a whole subtree,
/// every failure is answered (unknown, refused, a bad token, or the usage), and the commands do what they say to the
/// source or the player they name.
/// </summary>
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
    public void ATokenGoesToTheFirstBranchThatParsesIt()
    {
        var taken = new List<string>();
        var dispatcher = new CommandDispatcher();
        dispatcher.Register(Cmd.Literal("go")
            .Then(Arg.Coordinates("pos").Executes(_ => taken.Add("pos")))
            .Then(Arg.Player("who").Executes(_ => taken.Add("who"))));
        _host.Add("Bob");

        dispatcher.Execute("/go 1 2 3", _host.SourceFor(_self));
        dispatcher.Execute("/go Bob", _host.SourceFor(_self));

        Assert.Equal(["pos", "who"], taken);
    }

    [Fact]
    public void MultiplayerOnlyCommandsExistOnlyWhereTheHostHasAnOperatorList()
    {
        // Singleplayer has no operator list: /op is refused as multiplayer-only and is neither offered nor helped
        Run("/op Bob");
        Assert.Equal(CommandDispatcher.MultiplayerOnlyReply, _host.LastReply);
        var source = _host.SourceFor(_self);
        Assert.DoesNotContain(_commands.Visible(source), root => root.Name == "op");
        Assert.DoesNotContain(_commands.Suggest("/o", 2, source).Items, s => s.Insert == "op");

        // A server's host has one: the command runs through it, for operators only
        var admin = new RecordingOperators();
        _host.Operators = admin;
        Run("/op Bob");
        Run("/deop Bob");
        Assert.Equal(["op Bob", "deop Bob"], admin.Calls);
        Assert.Contains(_commands.Visible(_host.SourceFor(_self)), root => root.Name == "op");

        Run("/op Carol", CommandPermission.Everyone);
        Assert.Equal(CommandDispatcher.OperatorsOnly, _host.LastReply);
        Assert.Equal(2, admin.Calls.Count);
    }

    private sealed class RecordingOperators : IOperatorAdmin
    {
        public List<string> Calls { get; } = [];

        public bool TryOp(string name, out string refusal)
        {
            Calls.Add("op " + name);
            refusal = "";
            return true;
        }

        public bool TryDeop(string name, out string refusal)
        {
            Calls.Add("deop " + name);
            refusal = "";
            return true;
        }
    }

    [Fact]
    public void TildeCoordinatesAreRelativeToTheSourcesFeet()
    {
        Run("/TP ~1 ~ ~-2.5");

        Assert.Equal(new Vector3(11f, 20f, 27.5f), _self.Feet);
    }

    [Fact]
    public void ATeleportCanMoveTheSourceToAPlayerOrAPlayerElsewhere()
    {
        var bob = _host.Add("Bob", new Vector3(-5f, 70f, 8f));
        var eve = _host.Add("Eve", new Vector3(100f, 64f, 100f));

        Run("/tp Bob");
        Assert.Equal(bob.Feet, _self.Feet);

        Run("/tp Eve 1 2 3");
        Assert.Equal(new Vector3(1f, 2f, 3f), eve.Feet);

        Run("/tp Eve Bob");
        Assert.Equal(bob.Feet, eve.Feet);
    }

    [Fact]
    public void ARefusedTeleportMovesNobodyAndSaysWhy()
    {
        var home = _self.Feet;
        _self.TeleportRefusal = "sealed in";

        Run("/tp 1 2 3");

        Assert.Equal(home, _self.Feet);
        Assert.Contains(_self.TeleportRefusal, _host.LastReply);
    }

    [Fact]
    public void AnAliasRunsLikeItsCommand()
    {
        Run("/teleport 0 5 0");

        Assert.Equal(new Vector3(0f, 5f, 0f), _self.Feet);
    }

    [Fact]
    public void APlayerIsNamedByAnyCaseOrAUniquePrefix()
    {
        var bob = _host.Add("Bob", new Vector3(-5f, 70f, 8f));
        Run("/tp bo");
        Assert.Equal(bob.Feet, _self.Feet);

        // With a second match the prefix names nobody, but an exact name still wins
        var bobby = _host.Add("Bobby", new Vector3(3f, 90f, 3f));
        var home = new Vector3(1f, 1f, 1f);
        _self.Teleport(home);
        Run("/tp bo");
        Assert.Equal(home, _self.Feet);
        Run("/tp BOB");
        Assert.Equal(bob.Feet, _self.Feet);
        Run("/tp bobb");
        Assert.Equal(bobby.Feet, _self.Feet);

        _self.Teleport(home);
        Run("/tp xyz");
        Assert.Equal(home, _self.Feet);
        Assert.Contains("xyz", _host.LastReply);
    }

    [Fact]
    public void ALineThatStopsShortOrRunsOnIsAnsweredWithItsUsage()
    {
        var usage = "Usage: " + _commands.Usage(_commands.FindRoot("give")!, _host.SourceFor(_self));

        Run("/give");
        Assert.Equal(usage, _host.LastReply);

        Run("/give stone 2 Self extra");
        Assert.Equal(usage, _host.LastReply);
        Assert.Empty(_self.Given);

        // Two of the three coordinates: the usage, not an error about a player named "1"
        Run("/tp 1 2");
        Assert.StartsWith("Usage: /tp", _host.LastReply);
    }

    [Fact]
    public void ABadTokenIsAnsweredByName()
    {
        Run("/give stone many");
        Assert.Contains("'many'", _host.LastReply);

        Run("/give unobtainium");
        Assert.Contains("unobtainium", _host.LastReply);
        Assert.Empty(_self.Given);

        Run("/dance");
        Assert.Contains("/help", _host.LastReply);
    }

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

    [Fact]
    public void HelpListsExactlyTheCommandsTheSourceMayRun()
    {
        foreach (var permission in new[] { CommandPermission.Everyone, CommandPermission.Operator })
        {
            _host.Replies.Clear();
            var source = _host.SourceFor(_self, permission);
            _commands.Execute("/help", source);

            var listed = _host.Replies.Select(r => r.Text.Split(' ')[0].TrimStart('/')).ToHashSet();
            var visible = _commands.Visible(source).Select(root => root.Name).ToHashSet();
            Assert.Equal(visible, listed);
        }
        Assert.Contains(_commands.Roots, root => root.Permission == CommandPermission.Operator
            && !_commands.Visible(_host.SourceFor(_self, CommandPermission.Everyone)).Contains(root));
    }

    [Fact]
    public void GiveGrantsOneUnlessCountedAndCanGrantAnotherPlayer()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bob = _host.Add("Bob");

        Run("/give stone");
        Run("/give block/stone 3");
        Run("/give stone 4 Bob");

        Assert.Equal([(stone, 1), (stone, 3)], _self.Given);
        Assert.Equal([(stone, 4)], bob.Given);
    }

    [Fact]
    public void FlightComesWithCreativeAndSurvivalEndsBoth()
    {
        Run("/fly");
        Assert.True(_self.IsFlying);
        Assert.True(_self.IsCreative);

        Run("/fly off");
        Assert.False(_self.IsFlying);
        Assert.True(_self.IsCreative);

        Run("/fly on");
        Run("/gamemode survival");
        Assert.False(_self.IsFlying);
        Assert.False(_self.IsCreative);
    }

    [Fact]
    public void AModeAPlayerMayNotHaveIsRefusedWithTheReason()
    {
        var guest = _host.Add("Guest", mayBeCreative: false);

        Run("/gamemode creative Guest");

        Assert.False(guest.IsCreative);
        Assert.Contains("may not be creative", _host.LastReply);
    }

    [Fact]
    public void TimeSetsNamedPointsAndAddsToTheClock()
    {
        string[] lines = ["/time set 100", "/time add 50.5"];
        foreach (var line in lines)
            Run(line);
        Assert.Equal(150.5, _host.LightingTime);
        // Everyone hears about each change to the shared clock
        Assert.Equal(lines.Length, _host.Announced.Count);

        Run("/time NIGHT");
        Assert.Equal(Clock.MidnightTime, _host.LightingTime);
        Run("/time day");
        Assert.Equal(DayCycle.NoonTime, _host.LightingTime);
    }

    [Theory]
    [InlineData("1.7e308", "1.7e308")]
    [InlineData("-1.7e308", "-1.7e308")]
    public void TimeAddOverflowIsRejectedWithoutChangingTheClockOrAnnouncing(string initial, string addition)
    {
        Run($"/time set {initial}");
        var previousTime = _host.LightingTime;
        var announcementsBeforeAdd = _host.Announced.Count;
        var repliesBeforeAdd = _host.Replies.Count;

        Run($"/time add {addition}");

        var stateIsPreserved = double.IsFinite(_host.LightingTime)
            && _host.LightingTime == previousTime
            && _host.Announced.Count == announcementsBeforeAdd
            && _host.Replies.Count == repliesBeforeAdd + 1
            && _host.LastReply == "The resulting time must be finite";
        Assert.True(stateIsPreserved,
            $"clock={_host.LightingTime}, previous={previousTime}, announcements={_host.Announced.Count} (before {announcementsBeforeAdd}), replies={_host.Replies.Count} (before {repliesBeforeAdd}), last reply='{_host.LastReply}'");
    }

    [Fact]
    public void TimeAddKeepsLargeFiniteSums()
    {
        Run("/time set 1.2e308");
        var announcementsBeforeAdd = _host.Announced.Count;
        Run("/time add 5e307");

        Assert.Equal(1.7e308, _host.LightingTime);
        Assert.Equal(announcementsBeforeAdd + 1, _host.Announced.Count);
        Assert.Empty(_host.Replies);
    }

    [Fact]
    public void TheNamedTimesKeepTheirOrderThroughTheDay()
    {
        double At(string when)
        {
            Run($"/time {when}");
            return _host.LightingTime;
        }

        // The aliases name the same moment
        Assert.Equal(At("sunrise"), At("dawn"));
        Assert.Equal(At("sunset"), At("dusk"));
        Assert.Equal(At("noon"), At("day"));
        Assert.Equal(At("midnight"), At("night"));

        // Through one day from sunrise: morning, noon, sunset, then midnight
        double[] day = [At("dawn"), At("morning"), At("noon"), At("dusk"), At("midnight")];
        Assert.Equal(day.Order(), day);
        Assert.True(day[^1] - day[0] < SkyConfig.DayLengthSeconds);
        // The sun is up between dawn and dusk, down at midnight
        Assert.True(DayCycle.SunDirection(At("morning")).Y > 0f);
        Assert.True(DayCycle.SunDirection(At("midnight")).Y < 0f);
    }

    [Fact]
    public void SpawnSpawnsAtTheCoordinatesOrOnTheBlockTheSourceLooksAt()
    {
        var entity = VoxelEngine.Entities.EntityRegistry.ByName.Keys.First();
        var cell = new Vector3(14f, 19f, 30f);
        _host.BlockHit = (cell, Vector3.UnitY);

        Run($"/spawn {entity.ToUpperInvariant()} ~ ~5 ~");
        Run($"/summon {entity}");
        Run("/spawn unicorn");

        // Coordinates are relative to the feet like /tp's; without them the feet land centered on the face looked at
        Assert.Equal(2, _host.Spawned.Count);
        Assert.Equal((entity, _self.Feet + new Vector3(0f, 5f, 0f)), _host.Spawned[0]);
        var onFace = _host.Spawned[1].Feet;
        Assert.Equal(cell.Y + 1f, onFace.Y);
        Assert.True(onFace.X > cell.X && onFace.X < cell.X + 1f && onFace.Z > cell.Z && onFace.Z < cell.Z + 1f);
        Assert.Contains("unicorn", _host.LastReply);
    }

    [Fact]
    public void SpawnLookingAtNothingPutsTheCreatureAFewBlocksAlongTheLook()
    {
        var entity = VoxelEngine.Entities.EntityRegistry.ByName.Keys.First();
        _self.Look = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        _host.BlockHit = null;

        Run($"/spawn {entity}");

        var away = Assert.Single(_host.Spawned).Feet - _self.Eye;
        Assert.Equal(1f, Vector3.Dot(Vector3.Normalize(away), _self.Look), 3);
        Assert.InRange(away.Length(), 1f, CommandConfig.SpawnReachBlocks);
    }

    [Fact]
    public void KillKillsOnceAndThenSaysSo()
    {
        var bob = _host.Add("Bob");

        Run("/kill Bob");
        Assert.True(bob.IsDead);
        Assert.False(_self.IsDead);

        _host.Replies.Clear();
        Run("/kill Bob");
        Assert.Contains("already dead", _host.LastReply);
    }

    [Fact]
    public void KillMobsPicksByRadiusAroundTheSourceByKindOrAll()
    {
        var kinds = VoxelEngine.Entities.EntityRegistry.ByName.Keys.Take(2).ToArray();
        var near = _self.Feet + new Vector3(3f, 0f, 0f);
        var far = _self.Feet + new Vector3(50f, 0f, 0f);
        _host.Mobs.AddRange([(kinds[0], near), (kinds[0], far), (kinds[1], near), (kinds[1], far)]);

        // A radius alone takes every kind near the source
        Run("/killmobs 10");
        Assert.Equal([(kinds[0], far), (kinds[1], far)], _host.Mobs);

        // A kind takes only that kind, anywhere unless a radius narrows it
        Run($"/killmobs {kinds[0].ToUpperInvariant()} 10");
        Assert.Equal(2, _host.Mobs.Count);
        Run($"/butcher {kinds[0]}");
        Assert.Equal([(kinds[1], far)], _host.Mobs);

        Run("/killmobs all");
        Assert.Empty(_host.Mobs);

        // Nothing left to kill is answered, not silent
        _host.Replies.Clear();
        Run("/killmobs all");
        Assert.Contains("No creatures", _host.LastReply);
    }

    [Fact]
    public void FireSpreadIsSwitchedByOperatorsOnlyAndAnsweredWhenAsked()
    {
        Assert.True(_host.FireSpread);
        Run("/firespread off", CommandPermission.Everyone);
        Assert.True(_host.FireSpread);

        Run("/firespread off");
        Assert.False(_host.FireSpread);
        Assert.Single(_host.Announced);

        // Asked without a word it says which it is and changes nothing
        Run("/firespread");
        Assert.False(_host.FireSpread);
        Assert.Contains("off", _host.LastReply);

        Run("/firespread on");
        Assert.True(_host.FireSpread);
    }

    [Fact]
    public void ACommandThatNeedsAPlayerRefusesASourceWithNone()
    {
        var replies = new List<string>();
        var nobody = new CommandSource("Console", CommandPermission.Operator, Vector3.Zero, null, _host,
            (text, _) => replies.Add(text));

        _commands.Execute("/kill", nobody);

        Assert.Single(replies);
        Assert.False(_self.IsDead);
    }
}
