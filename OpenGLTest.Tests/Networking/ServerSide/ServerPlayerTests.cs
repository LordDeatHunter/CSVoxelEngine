using System;
using System.IO;
using System.Numerics;
using System.Text;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A hosted world keeps each multiplayer player in its own file: a player saved and loaded again
/// comes back with its inventory, pose, health and respawn eye, two names never share a file,
/// creative only comes back where the server allows it, and the store accepts the players
/// subfolder but no other directory.
/// </summary>
public sealed class ServerPlayerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public ServerPlayerTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    [Fact]
    public void APlayerComesBackWithItsInventoryPoseAndDiscoveredWaystones()
    {
        var store = new ChunkSaveStore(_dir);
        var player = new ServerPlayer(1, "Alice", new Vector3(10.5f, 70f, -3.25f)) { Yaw = 30f, Pitch = -12f };
        player.Inventory.Add(Stone, 7);
        player.Inventory.Select(4);
        player.Inventory.Waystones.Add(400, 11, -2, "Kafuziro");
        ServerPlayerSaves.Save(store, player);
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));

        // A new session over the same folder, the player joining under a fresh connection id
        var reopened = new ChunkSaveStore(_dir);
        try
        {
            var back = new ServerPlayer(9, "Alice", Vector3.Zero);
            Assert.True(back.Restore(ServerPlayerSaves.Load(reopened, "Alice"), allowCreative: false));
            Assert.Equal(player.Position, back.Position);
            Assert.Equal(player.Yaw, back.Yaw);
            Assert.Equal(player.Pitch, back.Pitch);
            Assert.Equal(player.Inventory.CountFor(Stone), back.Inventory.CountFor(Stone));
            Assert.Equal(player.Inventory.SelectedIndex, back.Inventory.SelectedIndex);
            Assert.Equal(player.Inventory.Waystones.Entries, back.Inventory.Waystones.Entries);

            // Somebody else's name loads nothing of Alice's
            var stranger = new ServerPlayer(10, "Bob", Vector3.Zero);
            Assert.False(stranger.Restore(ServerPlayerSaves.Load(reopened, "Bob"), allowCreative: false));
            Assert.Equal(0, stranger.Inventory.CountFor(Stone));
            Assert.Equal(0, stranger.Inventory.Waystones.Count);
        }
        finally
        {
            reopened.Shutdown(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void ACorruptHostedPlayerFileIsPreservedWhenThePlayerIsSaved()
    {
        var fileName = ServerPlayerSaves.FileNameFor("Alice");
        var file = Path.Combine(_dir, fileName.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[] original = "{\"Inventory\":"u8.ToArray();
        File.WriteAllBytes(file, original);

        var store = new ChunkSaveStore(_dir);
        try
        {
            var saved = ServerPlayerSaves.Load(store, "Alice");
            Assert.Null(saved);
            var player = new ServerPlayer(1, "Alice", Vector3.Zero);
            Assert.False(player.Restore(saved, allowCreative: false));
            ServerPlayerSaves.Save(store, player);
            Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));

            var backup = file + ".bad";
            Assert.True(File.Exists(backup), "a rejected hosted player file should be archived before replacement");
            Assert.Equal(original, File.ReadAllBytes(backup));
            Assert.NotNull(PlayerSaveCodec.TryParse(File.ReadAllBytes(file)));
        }
        finally
        {
            store.Shutdown(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void MissingNullAndValidPlayerInputsDoNotMarkFilesUnreadable()
    {
        AssertNotArchivedAfterReplacement("missing", null, expectPlayer: false);
        AssertNotArchivedAfterReplacement("literal-null", "null"u8.ToArray(), expectPlayer: false);
        AssertNotArchivedAfterReplacement("valid-object", "{}"u8.ToArray(), expectPlayer: true);
        AssertNotArchivedAfterReplacement("finite-field-degraded", "{\"Position\":[1e1000,2,3]}"u8.ToArray(), expectPlayer: true);
    }

    private void AssertNotArchivedAfterReplacement(string name, byte[]? original, bool expectPlayer)
    {
        var folder = Path.Combine(_dir, name);
        var fileName = ServerPlayerSaves.FileNameFor("Alice");
        var file = Path.Combine(folder, fileName.Replace('/', Path.DirectorySeparatorChar));
        if (original != null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, original);
        }

        var store = new ChunkSaveStore(folder);
        try
        {
            var saved = ServerPlayerSaves.Load(store, "Alice");
            Assert.Equal(expectPlayer, saved != null);
            ServerPlayerSaves.Save(store, new ServerPlayer(2, "Alice", Vector3.Zero));
            Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
            Assert.False(File.Exists(file + ".bad"), $"{name} must not be classified as a rejected JSON file");
            Assert.NotNull(PlayerSaveCodec.TryParse(File.ReadAllBytes(file)));
        }
        finally
        {
            store.Shutdown(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public void DistinctNamesGetDistinctFilesInsideThePlayersFolder()
    {
        var alice = ServerPlayerSaves.FileNameFor("Alice");
        Assert.NotEqual(alice, ServerPlayerSaves.FileNameFor("Bob"));
        Assert.StartsWith(WorldStore.PlayersDirectoryName + "/", alice);

        var store = new ChunkSaveStore(_dir);
        try
        {
            // The one subfolder whole files may use; anything else still is not a plain name
            store.EnqueueFile(alice, [1, 2, 3]);
            Assert.Equal(new byte[] { 1, 2, 3 }, store.ReadFile(alice));
            Assert.Throws<ArgumentException>(() => store.EnqueueFile($"{WorldStore.ChunksDirectoryName}/x.json", [1]));
            Assert.Throws<ArgumentException>(() => store.EnqueueFile($"{WorldStore.PlayersDirectoryName}/../x.json", [1]));
            Assert.Throws<ArgumentException>(() => store.EnqueueFile($"{WorldStore.PlayersDirectoryName}/", [1]));
        }
        finally
        {
            Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));
        }

        Assert.True(File.Exists(Path.Combine(_dir, WorldStore.PlayersDirectoryName, Path.GetFileName(alice))));
    }

    [Fact]
    public void CreativeOnlyComesBackWhereTheServerAllowsIt()
    {
        var saved = new PlayerSaveData { Creative = true, Flying = true };

        var strict = new ServerPlayer(1, "Alice", Vector3.Zero);
        strict.Restore(saved, allowCreative: false);
        Assert.False(strict.Creative);
        Assert.False(strict.Flying);

        var lenient = new ServerPlayer(2, "Alice", Vector3.Zero);
        lenient.Restore(saved, allowCreative: true);
        Assert.True(lenient.Creative);
        Assert.True(lenient.Flying);
    }

    [Fact]
    public void HealthAndRespawnEyeRoundTripThroughTheSave()
    {
        var hurt = new ServerPlayer(1, "Alice", new Vector3(4.5f, 70f, 4.5f))
        {
            RespawnEye = new Vector3(-12.5f, 66.62f, 30.5f),
        };
        hurt.Status.TakeDamage(PlayerHealth.MaxHealth / 3);
        Assert.True(hurt.Health < PlayerHealth.MaxHealth);
        Assert.True(hurt.Status.Mana.TrySpend(hurt.Status.Mana.Max / 3f, creative: false));

        var back = new ServerPlayer(2, "Alice", Vector3.Zero);
        back.Restore(PlayerSaveCodec.TryParse(PlayerSaveCodec.ToBytes(hurt.Capture())), allowCreative: false);
        Assert.Equal(hurt.Health, back.Health);
        Assert.Equal(hurt.Status.Mana.Current, back.Status.Mana.Current);
        Assert.Equal(hurt.RespawnEye, back.RespawnEye);

        // A player who never had a respawn eye comes back without one, so it respawns at the spawn
        var fresh = new ServerPlayer(3, "Bob", Vector3.Zero);
        var freshBack = new ServerPlayer(4, "Bob", Vector3.Zero);
        freshBack.Restore(PlayerSaveCodec.TryParse(PlayerSaveCodec.ToBytes(fresh.Capture())), allowCreative: false);
        Assert.Null(freshBack.RespawnEye);
        Assert.Equal(fresh.Health, freshBack.Health);
    }

    [Fact]
    public void HostedPlayerRestoreIgnoresNonFiniteSavedPoseFields()
    {
        var store = new ChunkSaveStore(_dir);
        store.EnqueueFile(ServerPlayerSaves.FileNameFor("Alice"), Encoding.UTF8.GetBytes(
            "{\"Position\":[1e1000,70,2],\"RespawnEye\":[1,-1e1000,2],\"Yaw\":1e1000,\"Pitch\":-1e1000,\"Health\":1}"));
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));

        var reopened = new ChunkSaveStore(_dir);
        try
        {
            var start = new Vector3(12f, 70f, -8f);
            var player = new ServerPlayer(2, "Alice", start) { Yaw = 22f, Pitch = 3f };

            Assert.False(player.Restore(ServerPlayerSaves.Load(reopened, "Alice"), allowCreative: false));

            Assert.Equal(start, player.Position);
            Assert.Null(player.RespawnEye);
            Assert.Equal(22f, player.Yaw);
            Assert.Equal(3f, player.Pitch);
            Assert.Equal(1, player.Health);
        }
        finally
        {
            Assert.True(reopened.Shutdown(TimeSpan.FromSeconds(10)));
        }
    }

    [Fact]
    public void AnIntentIsOnlyTakenWhenItIsNewerThanEveryEarlierOne()
    {
        var player = new ServerPlayer(1, "Alice", Vector3.Zero);
        Assert.True(player.AcceptSeq(1));
        Assert.True(player.AcceptSeq(5));
        // A replay, or one overtaken by a newer id, is refused and leaves the newest in place
        Assert.False(player.AcceptSeq(5));
        Assert.False(player.AcceptSeq(3));
        Assert.Equal(5, player.LastSeq);
        Assert.True(player.AcceptSeq(6));
    }

    [Fact]
    public void AttacksLandNoFasterThanTheirPace()
    {
        var player = new ServerPlayer(1, "Alice", Vector3.Zero);
        var punchGap = AttackPacing.MinGapSeconds(NetAttackKind.Punch, NetAttackKind.Punch, null);
        Assert.True(player.TryAttack(NetAttackKind.Punch, null, 10.0, 0.0));
        // A second punch inside the held item's pace is refused, and the refusal records nothing
        Assert.False(player.TryAttack(NetAttackKind.Punch, null, 10.0 + punchGap * 0.5, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.Punch, null, 10.0 + punchGap, 0.0));

        // A slice swing paces by the swing, which a buffered return swing cannot beat either
        var sliceGap = AttackPacing.MinGapSeconds(NetAttackKind.Punch, NetAttackKind.Slice, null);
        var start = 20.0;
        Assert.True(player.TryAttack(NetAttackKind.Slice, null, start, 0.0));
        Assert.False(player.TryAttack(NetAttackKind.SliceReturn, null, start + sliceGap * 0.5, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.SliceReturn, null, start + sliceGap, 0.0));
    }

    [Fact]
    public void AScytheSweepOwesOneHarvestOnceItsSwingHasPlayedOut()
    {
        var player = new ServerPlayer(1, "Alice", Vector3.Zero);
        var swing = PlayerModel.SwordDuration(SwordSwing.ScytheReap);
        var rest = swing * (1f - PlayerModel.SwordImpactProgress(SwordSwing.ScytheReap));
        // No sweep, no harvest
        Assert.False(player.TryReap(5.0, 0.0));

        Assert.True(player.TryAttack(NetAttackKind.ScytheReap, null, 10.0, 0.0));
        // The pull-back has to play out first, and then the harvest is cut once
        Assert.False(player.TryReap(10.0 + rest * 0.5, 0.0));
        Assert.True(player.TryReap(10.0 + rest, 0.0));
        Assert.False(player.TryReap(10.0 + rest + 0.1, 0.0));

        // The next sweep waits for the whole swing, and a punch in between owes nothing
        Assert.False(player.TryAttack(NetAttackKind.ScytheReap, null, 10.0 + swing * 0.9, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.ScytheReap, null, 10.0 + swing, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.Punch, null, 10.0 + swing * 3, 0.0));
        Assert.False(player.TryReap(10.0 + swing * 4, 0.0));
    }

    [Fact]
    public void ASwordSwingWaitsForTheSwingBeforeItInTheChain()
    {
        var player = new ServerPlayer(1, "Alice", Vector3.Zero);
        var cut = PlayerModel.SwordDuration(SwordSwing.Cut);
        var backCut = PlayerModel.SwordDuration(SwordSwing.BackCut);
        var chop = PlayerModel.SwordDuration(SwordSwing.Chop);
        // The chain's swings differ in length, so each one is paced by the one before it, not by itself
        Assert.NotEqual(cut, backCut);
        Assert.NotEqual(backCut, chop);

        var start = 30.0;
        Assert.True(player.TryAttack(NetAttackKind.SwordCut, null, start, 0.0));
        // The back cut cannot start before the cut has played out ...
        Assert.False(player.TryAttack(NetAttackKind.SwordBackCut, null, start + cut * 0.9, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.SwordBackCut, null, start + cut, 0.0));
        // ... nor the chop before the back cut, which is the quicker swing ...
        var backCutAt = start + cut;
        Assert.False(player.TryAttack(NetAttackKind.SwordChop, null, backCutAt + backCut * 0.9, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.SwordChop, null, backCutAt + backCut, 0.0));
        // ... and a fresh cut waits out the whole slow chop.
        var chopAt = backCutAt + backCut;
        Assert.False(player.TryAttack(NetAttackKind.SwordCut, null, chopAt + backCut, 0.0));
        Assert.True(player.TryAttack(NetAttackKind.SwordCut, null, chopAt + chop, 0.0));

        // After some other attack (the item was switched), a sword swing waits for the shortest swing at least
        var other = new ServerPlayer(2, "Bob", Vector3.Zero);
        Assert.True(other.TryAttack(NetAttackKind.Punch, null, 40.0, 0.0));
        Assert.False(other.TryAttack(NetAttackKind.SwordChop, null, 40.0 + PlayerModel.ShortestSwordSwingSeconds * 0.5, 0.0));
        Assert.True(other.TryAttack(NetAttackKind.SwordChop, null, 40.0 + PlayerModel.ShortestSwordSwingSeconds, 0.0));
    }

    [Fact]
    public void ARefusedModeRequestIsReportedOncePerRequest()
    {
        // Survival on a server that grants nothing: asking for creative is refused and reported,
        // the states that still carry the same request (sent before the client heard) are not
        var player = new ServerPlayer(1, "Alice", Vector3.Zero);
        Assert.True(player.ShouldReportModes(NetPlayerFlags.Creative));
        Assert.False(player.ShouldReportModes(NetPlayerFlags.Creative));
        // A different refused request is news again
        Assert.True(player.ShouldReportModes(NetPlayerFlags.Creative | NetPlayerFlags.Flying));

        // Once the client asks for what it has, a later refusal of the first request is news again
        Assert.False(player.ShouldReportModes(NetPlayerFlags.None));
        Assert.True(player.ShouldReportModes(NetPlayerFlags.Creative));

        // A granted request is never reported
        player.Creative = true;
        Assert.False(player.ShouldReportModes(NetPlayerFlags.Creative));
    }
}
