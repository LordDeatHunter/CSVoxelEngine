using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Data;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.HellMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Player.Look;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.UI.Hud;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>
/// The client's entity reconcile: a server snapshot spawns, updates by network id, removes and
/// rebuilds the mobs and drops the client renders, without the client running any AI. A client
/// world also mirrors the server's primed blocks and falling blocks, display-only: they never move,
/// land or detonate there, and a world that is not a client never takes them.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class NetworkEntitySyncTests : IDisposable
{
    private const double Dt = 1.0 / 30.0;

    // Two seconds of client frames: a mirror has long reached the point the last snapshot set it gliding toward
    private static void Glide(Mob mob)
    {
        for (var i = 0; i < 60; i++)
            mob.AnimateMirror((float)Dt);
    }

    private World? _world;
    private readonly List<World> _others = [];

    public NetworkEntitySyncTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        _world?.SaveAndDispose();
        foreach (var world in _others)
            world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void AThrowTheServerRefusesLeavesTheThrowersScreen()
    {
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        var javelin = ContentRegistry.RequireItem("javelin").Id;
        _world.Inventory.Add(javelin, 3);
        if (_world.Inventory.IdAt(0) != javelin) _world.Inventory.EquipStackable(0, javelin);
        _world.Inventory.Select(0);
        // The session tags the cosmetic copy with the sequence id its intent went out under
        var seq = 0;
        _world.Intents.IntentRaised = intent =>
        {
            if (intent.Kind != NetIntentKind.Throw) return;
            seq = 7;
            _world.Throws.TagNewestThrow(seq);
        };

        Assert.True(_world.Throws.TryBeginThrowCharge());
        _world.Throws.UpdateThrowCharge(PlayerConfig.ThrowChargeSeconds);
        Assert.True(_world.Throws.ReleaseThrow());
        Assert.Equal(7, seq);
        _world.Throws.RefreshProjectiles();
        Assert.Single(_world.Projectiles);

        // Another intent's refusal leaves it flying; its own takes it out of the air
        _world.Throws.DropRefusedThrow(seq + 1);
        _world.Throws.RefreshProjectiles();
        Assert.Single(_world.Projectiles);
        _world.Throws.DropRefusedThrow(seq);
        _world.Throws.RefreshProjectiles();
        Assert.Empty(_world.Projectiles);
    }

    // A look message as the server sends it, taken by the client's mirror
    private void TellLook(int id, PlayerLook look)
    {
        using var writer = new PacketWriter(NetMessage.PlayerLooks);
        PlayerLookCodec.WriteAll(writer, new Dictionary<int, PlayerLook> { [id] = look });
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.PlayerLooks, reader.Message);
        _world!.ClientMirror.Looks.Read(reader);
    }

    [Fact]
    public void ARemotePlayerWearsItsLookFromItsFirstListUntilItLeaves()
    {
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        var look = PlayerLook.Default.With(LookSlot.Hair, "from_the_future").With(LookColor.Shirt, new Rgba(1, 2, 3));
        var dressed = new RemotePlayerSnapshot(7, "Dressed", new Vector3(3f, 60f, 4f), 0f, 0f);
        var untold = dressed with { Id = 8, Name = "Untold" };

        TellLook(dressed.Id, look);
        _world.ClientMirror.SyncRemotePlayers([dressed, untold], selfId: 1);
        Assert.Equal(look, _world.Others.Players.Single(r => r.Id == dressed.Id).Look);
        Assert.Equal(PlayerLook.Default, _world.Others.Players.Single(r => r.Id == untold.Id).Look);

        // Further lists and somebody else leaving take nothing from it
        _world.ClientMirror.SyncRemotePlayers([dressed], selfId: 1);
        Assert.Equal(look, Assert.Single(_world.Others.Players).Look);

        // Once it left, nothing of it is kept
        _world.ClientMirror.SyncRemotePlayers([], selfId: 1);
        Assert.Equal(PlayerLook.Default, _world.ClientMirror.Looks.Of(dressed.Id));
    }

    [Fact]
    public void LeavingAServerForgetsItsPlayersLooks()
    {
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        TellLook(7, PlayerLook.Default.With(LookColor.Hair, new Rgba(1, 2, 3)));

        _world.ClientMirror.ClearRemotePlayers();

        Assert.Equal(PlayerLook.Default, _world.ClientMirror.Looks.Of(7));
    }

    [Fact]
    public void RemoteLanternSnapshotsKeepTheirLightAndSoundEachNewSwingOnce()
    {
        // A headless world's sound queue observes the mirror's actual positional dispatch without an audio device.
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
        var lantern = ContentRegistry.RequireBlock("lantern").Id;
        var eye = new Vector3(3f, 60f, 4f);
        var first = new RemotePlayerSnapshot(7, "Other", eye, 0f, 0f, Action: NetPlayerAction.Slice,
            ActionSeq: 4, HeldId: lantern, HeldLit: true);
        _world.ClientMirror.SyncRemotePlayers([first], selfId: 1);
        var remote = Assert.Single(_world.Others.Players);
        Assert.Empty(_world.Sounds.Pending); // First sighting records a swing already in progress.

        var next = first with { Eye = eye + Vector3.UnitX, ActionSeq = 5 };
        _world.ClientMirror.SyncRemotePlayers([next], selfId: 1);
        Assert.Equal(new SoundEvent(SfxLibrary.SwooshGroup, next.Eye), Assert.Single(_world.Sounds.Pending));
        Assert.Same(remote, Assert.Single(_world.Others.Players));
        Assert.Equal(lantern, remote.HeldId);
        Assert.True(remote.HeldLit);
        Assert.True(remote.Model.HoldingLantern);

        _world.ClientMirror.SyncRemotePlayers([next], selfId: 1);
        Assert.Single(_world.Sounds.Pending); // Repeated frames neither replay sounds nor erase held state.
        Assert.True(remote.HeldLit);
        _world.ClientMirror.SyncRemotePlayers([next with { HeldId = 0, HeldLit = false }], selfId: 1);
        Assert.Equal(0, remote.HeldId);
        Assert.False(remote.HeldLit);
        Assert.False(remote.Model.HoldingLantern);
        Assert.Single(_world.Sounds.Pending);
    }

    [Fact]
    public void HellMobsMirrorByKindFromASnapshotAndPlayTheirDeathWhenDropped()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var brutePos = new Vector3(4f, 60f, 4f);
        var casterPos = new Vector3(-4f, 60f, 4f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Hellbrute, 7, brutePos, 1f, 30, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Cinderwitch, 8, casterPos, 0.5f, 12, 0, 0, Vector3.Zero),
        ]);
        Assert.Equal(2, _world.Populations.HellMobs.Count);
        var brute = Assert.IsType<Hellbrute>(Assert.Single(_world.Populations.HellMobs, m => m is Hellbrute));
        var caster = Assert.IsType<Cinderwitch>(Assert.Single(_world.Populations.HellMobs, m => m is Cinderwitch));
        Assert.Equal(brutePos, brute.Position);
        Assert.Equal(30, brute.Health);
        Assert.Equal(12, caster.Health);

        // The same id updates in place; a kind that changed under one id is replaced, not reused
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Hellbrute, 7, brutePos + Vector3.UnitX, 1f, 20, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Hellbrute, 8, casterPos, 0.5f, 12, 0, 0, Vector3.Zero),
        ]);
        Assert.Contains(brute, _world.Populations.HellMobs);
        Assert.Equal(20, brute.Health);
        // ...gliding to the new position rather than jumping there
        Assert.Equal(brutePos, brute.Position);
        Glide(brute);
        Assert.True(Vector3.Distance(brutePos + Vector3.UnitX, brute.Position) < 0.01f, $"the brute stopped at {brute.Position}");
        Assert.True(caster.IsDying);

        // A mob the server stops reporting plays its death and is then dropped
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(brute.IsDying);
        for (var i = 0; i < 120 && _world.Populations.HellMobs.Count > 0; i++)
            _world.Update(Dt, null);
        Assert.Empty(_world.Populations.HellMobs);
    }

    [Fact]
    public void ASkeletonMirrorTakesItsLookFromTheSnapshotAndIsReplacedWhenTheLookDiffers()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var pos = new Vector3(4f, 60f, 4f);
        var archer = Skeleton.PackLook(SkeletonRole.Archer, SkeletonOutfit.FromCode(0));
        var warrior = Skeleton.PackLook(SkeletonRole.Warrior, SkeletonOutfit.FromCode(0));
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Skeleton, 7, pos, 1f, 22, 0, archer, Vector3.Zero),
        ]);
        var skeleton = Assert.IsType<Skeleton>(Assert.Single(_world.Populations.Skeletons));
        // Nothing about where it stands names its role: the look is the snapshot's, and so is its health
        Assert.Equal(SkeletonRole.Archer, skeleton.Role);
        Assert.Equal(22, skeleton.Health);

        // The same look updates in place, and its attack count plays the clip the count names
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Skeleton, 7, pos + Vector3.UnitX, 1f, 20, 1, archer, Vector3.Zero),
        ]);
        Assert.Same(skeleton, Assert.Single(_world.Populations.Skeletons, s => !s.IsDying));
        Assert.Equal(20, skeleton.Health);
        Assert.True(skeleton.Animation.IsPlaying(Skeleton.ShootClip));

        // A different look under the same id is a different mob: the old one dies, a new one takes the look
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Skeleton, 7, pos, 1f, 20, 1, warrior, Vector3.Zero),
        ]);
        Assert.True(skeleton.IsDying);
        Assert.True(skeleton.ShedsBones);
        skeleton.AnimateMirror(skeleton.DeathSeconds * 0.25f);
        Assert.InRange(skeleton.DeathProgress, 0.24f, 0.26f);
        var replaced = Assert.Single(_world.Populations.Skeletons, s => !s.IsDying);
        Assert.NotSame(skeleton, replaced);
        Assert.Equal(SkeletonRole.Warrior, replaced.Role);
    }

    [Fact]
    public void CaveMobsMirrorByKindFromASnapshotAndPlayTheirDeathWhenDropped()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var shardPos = new Vector3(4f, 60f, 4f);
        var sporePos = new Vector3(-4f, 60f, 4f);
        var magmaPos = new Vector3(4f, 60f, -4f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Shardling, 7, shardPos, 1f, 20, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Sporeling, 8, sporePos, 0.5f, 25, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Magmaborn, 9, magmaPos, 0f, 60, 0, 0, Vector3.Zero),
        ]);
        Assert.Equal(3, _world.Populations.CaveMobs.Count);
        var shard = Assert.IsType<Shardling>(Assert.Single(_world.Populations.CaveMobs, m => m is Shardling));
        var spore = Assert.IsType<Sporeling>(Assert.Single(_world.Populations.CaveMobs, m => m is Sporeling));
        var magma = Assert.IsType<Magmaborn>(Assert.Single(_world.Populations.CaveMobs, m => m is Magmaborn));
        Assert.Equal(shardPos, shard.Position);
        Assert.Equal(20, shard.Health);
        Assert.Equal(25, spore.Health);
        Assert.Equal(60, magma.Health);

        // The same id updates in place and its attack count plays the attack clip; a kind changed under an id is replaced
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Shardling, 7, shardPos + Vector3.UnitX, 1f, 15, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Shardling, 8, sporePos, 0.5f, 25, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Magmaborn, 9, magmaPos, 0f, 60, 1, 0, Vector3.Zero),
        ]);
        Assert.Contains(shard, _world.Populations.CaveMobs);
        Assert.Equal(15, shard.Health);
        Glide(shard);
        Assert.True(Vector3.Distance(shardPos + Vector3.UnitX, shard.Position) < 0.01f, $"the shardling stopped at {shard.Position}");
        Assert.True(spore.IsDying);
        Assert.True(magma.Animation.IsPlaying(magma.AttackClip));

        // A mob the server stops reporting plays its death and is then dropped
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(shard.IsDying);
        for (var i = 0; i < 120 && _world.Populations.CaveMobs.Count > 0; i++)
            _world.Update(Dt, null);
        Assert.Empty(_world.Populations.CaveMobs);
    }

    [Fact]
    public void ACaveMobMirrorTakesItsTierFromTheSnapshotNotWhereItIsFirstSeen()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        // Seen above the echo bottom, where the depth would give tier 0: the tier, and so the pool, is the snapshot's
        var pos = new Vector3(4f, 60f, 4f);
        Assert.Equal(0, CaveDifficulty.TierAt(pos.Y));
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Sporeling, 7, pos, 1f, 30, 0, 3, Vector3.Zero),
        ]);
        var sporeling = Assert.IsType<Sporeling>(Assert.Single(_world.Populations.CaveMobs));
        Assert.Equal(3, sporeling.Tier);
        var server = new Sporeling(EntityRegistry.Require(Sporeling.EntityName), new Vector3(0f, -300f, 0f), 3);
        Assert.Equal(server.MaxHealth, sporeling.MaxHealth);
        Assert.True(sporeling.MaxHealth > EntityRegistry.Require(Sporeling.EntityName).MaxHealth);
        Assert.Equal(30, sporeling.Health);

        // The same tier updates in place
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Sporeling, 7, pos + Vector3.UnitX, 1f, 25, 0, 3, Vector3.Zero),
        ]);
        Assert.Same(sporeling, Assert.Single(_world.Populations.CaveMobs, m => !m.IsDying));
        Assert.Equal(25, sporeling.Health);

        // A different tier under the same id is a different mob
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Sporeling, 7, pos, 1f, 25, 0, 1, Vector3.Zero),
        ]);
        Assert.True(sporeling.IsDying);
        var replaced = Assert.Single(_world.Populations.CaveMobs, m => !m.IsDying);
        Assert.NotSame(sporeling, replaced);
        Assert.Equal(1, replaced.Tier);

        // A tier past the deepest clamps, and then matches the clamped mirror instead of churning
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Magmaborn, 8, pos, 1f, 20, 0, 255, Vector3.Zero),
        ]);
        var clamped = Assert.Single(_world.Populations.CaveMobs, m => !m.IsDying && m is Magmaborn);
        Assert.Equal(MobConfig.CaveMaxTier, clamped.Tier);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Magmaborn, 8, pos, 1f, 20, 0, 255, Vector3.Zero),
        ]);
        Assert.False(clamped.IsDying);
    }

    [Fact]
    public void AVolcanoHallsGuardsMirrorByKindAtTheHallsTierAndAClientRaisesNoneItself()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        // The server raised the deepest hall's garrison: the client sees a knight and a caster of that hall's tier,
        // with the pools the server gave them, far from where the caves' depth would grant it
        var tier = VolcanoShaftSpawns.TierOf(VolcanoRooms.Floors - 1);
        var pos = new Vector3(4f, 60f, 4f);
        Assert.True(tier > CaveDifficulty.TierAt(pos.Y));
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.CinderKnight, 11, pos, 1f, 20, 0, (ushort)tier, Vector3.Zero),
            new NetEntity(NetEntityKind.Ashcaller, 12, pos + Vector3.UnitX * 3f, 1f, 20, 0, (ushort)tier, Vector3.Zero),
        ]);
        Assert.Equal(2, _world.Populations.CaveMobs.Count);
        var knight = Assert.IsType<CinderKnight>(Assert.Single(_world.Populations.CaveMobs, m => m is CinderKnight));
        var caller = Assert.IsType<Ashcaller>(Assert.Single(_world.Populations.CaveMobs, m => m is Ashcaller));
        Assert.Equal(tier, knight.Tier);
        Assert.Equal(tier, caller.Tier);
        Assert.Equal(new CinderKnight(EntityRegistry.Require(CinderKnight.EntityName), pos, tier).MaxHealth, knight.MaxHealth);
        Assert.True(knight.MaxHealth > EntityRegistry.Require(CinderKnight.EntityName).MaxHealth);
    }

    [Fact]
    public void TheSkeletonKingMirrorsByKindWithItsPhaseAndAttacks()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var pos = new Vector3(4f, 60f, 4f);
        var type = EntityRegistry.Require(SkeletonKing.EntityName);
        var wounded = type.MaxHealth / 2;
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 0, 2, Vector3.Zero),
        ]);
        var king = Assert.IsType<SkeletonKing>(Assert.Single(_world.Populations.SkeletonKings));
        Assert.True(king.IsBoss);
        Assert.Equal(2, king.Phase);
        Assert.Equal(wounded, king.Health);

        // The boss bar reads the mirror like the server's own king: its name and health share
        _world.Director.RefreshMobs();
        var bar = BossSelection.Nearest(_world.Mobs, pos + new Vector3(3f, 0f, 0f));
        Assert.NotNull(bar);
        Assert.Equal(type.DisplayName, bar.Value.Name);
        Assert.Equal(wounded / (float)king.MaxHealth, bar.Value.Share, 3);

        // The same id updates in place: the phase follows the item id, and an attack count of 1 plays the volley
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 1, 3, Vector3.Zero),
        ]);
        Assert.Same(king, Assert.Single(_world.Populations.SkeletonKings));
        Assert.Equal(3, king.Phase);
        Assert.True(king.Animation.IsPlaying(SkeletonKing.VolleyClip));

        // A phase byte out of range clamps to the king's three phases
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 1, 0, Vector3.Zero),
        ]);
        Assert.Equal(1, king.Phase);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 1, 200, Vector3.Zero),
        ]);
        Assert.Equal(3, king.Phase);
        Assert.False(king.Warded);

        // The ward rides above the phase byte, so the mirror sheds the ward's chips while the server's king is warded
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 1, (ushort)(2 | SkeletonKing.NetWardBit), Vector3.Zero),
        ]);
        Assert.Equal(2, king.Phase);
        Assert.True(king.Warded);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.SkeletonKing, 9, pos, 0f, wounded, 1, 2, Vector3.Zero),
        ]);
        Assert.False(king.Warded);

        // A king the server stops reporting dies on the client too
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(king.IsDying);
    }

    [Fact]
    public void SkyMobsMirrorByKindAndAFlyerKeepsItsHeight()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var raptorPos = new Vector3(4f, WorldGenerationConfig.SkyIslandBottomY + 40f, 4f);
        var golemPos = new Vector3(-4f, WorldGenerationConfig.SkyIslandBottomY + 20f, 4f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Galeraptor, 7, raptorPos, 1f, 20, 0, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.Cloudgolem, 8, golemPos, 0.5f, 90, 0, 0, Vector3.Zero),
        ]);
        Assert.Equal(2, _world.Populations.SkyMobs.Count);
        var raptor = Assert.IsType<Galeraptor>(Assert.Single(_world.Populations.SkyMobs, m => m is Galeraptor));
        var golem = Assert.IsType<Cloudgolem>(Assert.Single(_world.Populations.SkyMobs, m => m is Cloudgolem));
        Assert.Equal(raptorPos, raptor.Position);
        Assert.Equal(golemPos, golem.Position);
        Assert.Equal(90, golem.Health);

        // A mirrored flyer neither falls nor drifts between snapshots, and the next one moves it in 3D
        for (var i = 0; i < 60; i++)
            raptor.AnimateMirror((float)Dt);
        Assert.Equal(raptorPos.Y, raptor.Position.Y);
        var climbed = raptorPos + new Vector3(1f, 3f, 0f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Galeraptor, 7, climbed, 1f, 20, 0, 0, new Vector3(0f, 2f, 0f)),
            new NetEntity(NetEntityKind.Cloudgolem, 8, golemPos, 0.5f, 90, 0, 0, Vector3.Zero),
        ]);
        Assert.Same(raptor, Assert.Single(_world.Populations.SkyMobs, m => m is Galeraptor));
        // It glides there and carries on along the climb for at most the extrapolation window, never further
        Glide(raptor);
        var reckoned = climbed + new Vector3(0f, 2f, 0f) * NetworkConfig.NetMirrorExtrapolateSeconds;
        Assert.True(Vector3.Distance(reckoned, raptor.Position) < 0.01f, $"the raptor stopped at {raptor.Position}");

        // A kind that changed under one id is replaced, and a mob the server drops plays its death
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Cloudgolem, 7, climbed, 1f, 20, 0, 0, Vector3.Zero),
        ]);
        Assert.True(raptor.IsDying);
        Assert.True(golem.IsDying);
    }

    [Fact]
    public void ASandwormMirrorsItsPhaseAndTargetAndDragsItsChainAfterTheHead()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;
        var head = new Vector3(4f, 40f, 4f);
        var target = new Vector3(20f, 66f, 4f);
        var wounded = EntityRegistry.Require(Sandworm.EntityName).MaxHealth - 10;

        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Sandworm, 5, head, 0.5f, wounded, (int)SandwormPhase.Dig, 0, Vector3.Zero),
            new NetEntity(NetEntityKind.SandwormTarget, 5, target, 0f, 750, 0, 0, Vector3.Zero),
        ]);

        var worm = Assert.Single(_world.Populations.Sandworms);
        Assert.True(worm.IsMirror);
        Assert.Equal(SandwormPhase.Dig, worm.Phase);
        Assert.Equal(head, worm.Position);
        Assert.Equal(wounded, worm.Health);
        Assert.Equal(target, worm.SurfacePoint);
        Assert.Equal(0.75f, worm.Telegraph, 3);
        Assert.Contains(worm, _world.Mobs);

        // Between snapshots the head dead-reckons along the server's velocity and the body is dragged after it
        var velocity = new Vector3(8f, 0f, 0f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Sandworm, 5, head, 0.5f, wounded, (int)SandwormPhase.Dig, 0, velocity),
        ]);
        var tailBefore = worm.Chain[worm.Chain.Count - 1];
        for (var i = 0; i < 120; i++)
            worm.AnimateMirrorFrame((float)Dt, (_, _) => (65f, true));
        Assert.True(worm.Position.X > head.X + 10f);
        Assert.True(worm.Chain[worm.Chain.Count - 1].X > tailBefore.X);
        // No target entry this snapshot: nothing to telegraph
        Assert.Equal(0f, worm.Telegraph);

        // The server's body segments replace the mirror's own, so every client draws the same body
        var bent = new NetEntity[worm.Chain.Count];
        bent[0] = new NetEntity(NetEntityKind.Sandworm, 5, head, 0.5f, wounded, (int)SandwormPhase.Dig, 0, Vector3.Zero);
        for (var s = 1; s < worm.Chain.Count; s++)
            bent[s] = new NetEntity(NetEntityKind.SandwormSegment, 5, head + new Vector3(0f, -s, s * 0.5f), 0f, 0, s, 0,
                Vector3.Zero);
        _world.ClientMirror.ApplyNetworkEntities(bent);
        for (var s = 1; s < worm.Chain.Count; s++)
            Assert.Equal(bent[s].Position, worm.Chain[s]);
        Assert.Same(worm, Assert.Single(_world.Populations.Sandworms));

        // A phase change restarts the phase clock; the server dropping the worm plays its death
        worm.MirrorPhase(SandwormPhase.Breach);
        Assert.Equal(SandwormPhase.Breach, worm.Phase);
        Assert.Equal(0f, worm.PhaseSeconds);
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(worm.IsDying);
    }

    [Fact]
    public void AClientHoldsTheVeryPoolsOfQuicksandTheLastSnapshotListed()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;
        var pool = new NetEntity(NetEntityKind.Quicksand, 0, new Vector3(4f, 66f, 4f), 0f, 2500, 0, 0, Vector3.Zero);
        var other = pool with { Id = 1, Position = new Vector3(9f, 66f, 4f) };

        _world.ClientMirror.ApplyNetworkEntities([pool, other]);
        Assert.Equal([pool.Position, other.Position], _world.Populations.Quicksand.Select(p => p.Center));
        Assert.Equal(2.5f, _world.Populations.Quicksand[0].Left, 3);
        Assert.False(NetEntity.IsMob(NetEntityKind.Quicksand));

        _world.ClientMirror.ApplyNetworkEntities([other]);
        Assert.Equal(other.Position, Assert.Single(_world.Populations.Quicksand).Center);
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.Empty(_world.Populations.Quicksand);
    }

    [Fact]
    public void TheSandwormHeadIsAMobEntryAndItsTargetIsNot()
    {
        Assert.True(NetEntity.IsMob(NetEntityKind.Sandworm));
        Assert.False(NetEntity.IsMob(NetEntityKind.SandwormTarget));
        Assert.False(NetEntity.IsMob(NetEntityKind.SandwormSegment));
    }

    [Fact]
    public void MobsAndDropsReconcileFromASnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        var pos = new Vector3(4f, 60f, 4f);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 3, 0, 0, Vector3.Zero)]);
        Assert.Single(_world.Populations.Slimes);
        Assert.Equal(pos, _world.Populations.Slimes[0].Position);
        Assert.Equal(3, _world.Populations.Slimes[0].Health);

        // The same network id updates in place rather than spawning a second mob.
        var moved = pos + new Vector3(2f, 0f, 0f);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, moved, 1f, 2, 0, 0, Vector3.Zero)]);
        Assert.Single(_world.Populations.Slimes);
        Assert.Equal(2, _world.Populations.Slimes[0].Health);
        Glide(_world.Populations.Slimes[0]);
        Assert.True(Vector3.Distance(moved, _world.Populations.Slimes[0].Position) < 0.01f);

        var stone = TerrainGenerator.RockBlock;
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, pos, 0f, 0, 0, stone, Vector3.Zero)]);
        var drop = Assert.Single(_world.Drops);
        Assert.Equal(stone, drop.BlockId);

        // Hot metal that cooled in water stays the same drop, by which its steam is told
        var (coldMetal, hotMetal) = HotMetals.Pairs.First();
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, pos, 0f, 0, 0, stone, Vector3.Zero),
            new NetEntity(NetEntityKind.Drop, 10, pos, 0f, 4, 0, hotMetal, Vector3.Zero)]);
        var metal = _world.Drops.Single(d => d.BlockId == hotMetal);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, pos, 0f, 0, 0, stone, Vector3.Zero),
            new NetEntity(NetEntityKind.Drop, 10, pos, 0f, 4, 0, coldMetal, Vector3.Zero)]);
        Assert.Same(metal, _world.Drops.Single(d => d.BlockId == coldMetal));
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, pos, 0f, 0, 0, stone, Vector3.Zero)]);

        // The same drop id is the same drop: its spin clock carries on and it glides to the new position
        _world.ClientMirror.AnimateMirrors(0.5f);
        var age = drop.Age;
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, moved, 0f, 0, 0, stone, Vector3.Zero)]);
        Assert.Same(drop, Assert.Single(_world.Drops));
        Assert.Equal(age, drop.Age);
        for (var i = 0; i < 60; i++)
            _world.ClientMirror.AnimateMirrors((float)Dt);
        Assert.True(Vector3.Distance(moved, drop.Position) < 0.01f);

        // A merged stack's size rides the health field, and a change of size updates the same mirror
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Drop, 9, moved, 0f, 5, 0, stone, Vector3.Zero)]);
        Assert.Same(drop, Assert.Single(_world.Drops));
        Assert.Equal(5, drop.Count);

        // An empty snapshot removes everything.
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.Empty(_world.Mobs);
        Assert.Empty(_world.Drops);
    }

    [Fact]
    public void GoblinMirrorSwitchesToTheAssignedRigWhenAKindReplacesAnother()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;
        var pos = new Vector3(4f, 60f, 4f);
        foreach (var (kind, name) in new[] { (NetEntityKind.Goblin, "goblin"),
                     (NetEntityKind.GoblinChieftain, Goblin.ChieftainEntityName), (NetEntityKind.Goblin, "goblin") })
        {
            _world.ClientMirror.ApplyNetworkEntities([new NetEntity(kind, 21, pos, 0f, 10, 0, 0, Vector3.Zero)]);
            // The outgoing rig remains visible during its death clip.
            var goblin = Assert.Single(_world.Populations.Goblins, g => !g.IsDying);
            Assert.Same(EntityRegistry.Require(name).Model, goblin.Type.Model);
        }
    }

    [Fact]
    public void ADungeonSleeperMirrorsLyingDownAndGetsUpWhenTheServerWakesIt()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        // The item field carries the torch count and, over it, the dormant bit (Goblin.NetItemField)
        var pos = new Vector3(4f, 60f, 4f);
        var asleep = (ushort)(Goblin.DormantNetBit | 1);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Goblin, 21, pos, 0f, 10, 0, asleep, Vector3.Zero)]);
        var goblin = Assert.Single(_world.Populations.Goblins);
        Assert.True(goblin.IsDormant);
        Assert.Equal(1, goblin.Torches);

        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Goblin, 21, pos, 0f, 10, 0, 1, Vector3.Zero)]);
        Assert.Same(goblin, Assert.Single(_world.Populations.Goblins));
        Assert.False(goblin.IsDormant);
    }

    [Fact]
    public void ACamelMirrorsByKindLiesDownWhenTheServersRestsAndRunsWhenItRuns()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;

        // The item field is the animal's posture with the asleep bit over it (Animal.NetPosture): the server's camel
        // resting by day reads exactly like one sleeping at night
        var pos = new Vector3(4f, 60f, 4f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Camel, 31, pos, 0f, 30, 0, Animal.AsleepBit, Vector3.Zero),
        ]);
        var camel = Assert.IsType<Deer>(Assert.Single(_world.Populations.Wildlife));
        Assert.Equal(WildlifeKind.Camel, camel.Kind);
        Assert.True(camel.IsAsleep);
        for (var i = 0; i < 90; i++) camel.AnimateMirror((float)Dt);
        Assert.True(camel.Animation.LocalTransform("Torso").Translation.Y < -0.05f, "the mirrored camel did not lie down");

        // Up again, then a flight: the mirror's gait follows the velocity alone, into the run and back
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Camel, 31, pos, 0f, 29, 0, 0, Vector3.Zero),
        ]);
        Assert.Same(camel, Assert.Single(_world.Populations.Wildlife));
        Assert.False(camel.IsAsleep);
        var fleeing = new Vector3(Deer.TuningOf(WildlifeKind.Camel).RunSpeed, 0f, 0f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Camel, 31, pos + Vector3.UnitX, 0f, 29, 0, 0, fleeing),
        ]);
        camel.AnimateMirror((float)Dt);
        Assert.True(camel.IsRunning, "the mirrored camel walked while the server's ran");
        Assert.Equal(29, camel.Health);
    }

    [Fact]
    public void AKingCrabMirrorsItsRaisedClawsAndItsSlamFromTheSnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var pos = new Vector3(4f, 60f, 4f);

        // The item field's guard bit raises the claws, and they stay up while it holds, past the clip's own length
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.KingCrab, 41, pos, 0f, 100, 0, KingCrab.GuardBit, Vector3.Zero),
        ]);
        var crab = Assert.IsType<KingCrab>(Assert.Single(_world.Populations.Wildlife));
        Assert.True(crab.IsGuarding);
        for (var i = 0; i < 180; i++) crab.AnimateMirror((float)Dt);
        Assert.True(crab.Animation.IsPlaying(RiggedMob.GuardClip), "the mirrored claws dropped while the server's stayed up");

        // The attack count moving to a slam lowers them and plays the slam where the server's does
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.KingCrab, 41, pos, 0f, 100, 2, 0, Vector3.Zero),
        ]);
        Assert.False(crab.IsGuarding);
        Assert.True(crab.Animation.IsPlaying(KingCrab.SlamClip));
    }

    [Fact]
    public void AVultureMirrorsItsPerchItsCircleItsDiveAndItsRakeFromTheSnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var pos = new Vector3(4f, 60f, 4f);
        var server = new Vulture(EntityRegistry.Require(Vulture.EntityName), pos, spawnIn: false);

        NetEntity Entry(byte posture, int attacks) =>
            new(NetEntityKind.Vulture, 51, pos, 0f, server.Health, attacks, posture, Vector3.Zero);

        _world.ClientMirror.ApplyNetworkEntities([Entry(server.PostureShowing(Vulture.GlideTurnClip), 0)]);
        var vulture = Assert.IsType<Vulture>(Assert.Single(_world.Populations.Wildlife));
        Assert.True(vulture.IsCircling);
        Assert.False(vulture.IsPerched);

        _world.ClientMirror.ApplyNetworkEntities([Entry(server.PostureShowing(Vulture.DiveClip), 0)]);
        Assert.True(vulture.IsDiving);
        Assert.False(vulture.IsCircling);

        // The attack count moving plays the clip it names: the first is the rake at the end of the dive
        _world.ClientMirror.ApplyNetworkEntities([Entry(0, vulture.AttackCount + 6)]);
        Assert.False(vulture.IsDiving);
        Assert.True(vulture.Animation.IsPlaying(Vulture.RakeClip));

        _world.ClientMirror.ApplyNetworkEntities([Entry(server.PostureShowing(EntityAnimator.IdleClip), vulture.AttackCount)]);
        Assert.True(vulture.IsPerched);
    }

    [Fact]
    public void AGiantScarabMirrorsItsTellItsChargeAndItsBurrowFromTheSnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var pos = new Vector3(4f, 60f, 4f);

        NetEntity Entry(int attacks, Vector3 velocity) =>
            new(NetEntityKind.GiantScarab, 52, pos, 0f, 30, attacks, 0, velocity);

        _world.ClientMirror.ApplyNetworkEntities([Entry(0, Vector3.Zero)]);
        var scarab = Assert.IsType<GiantScarab>(Assert.Single(_world.Populations.Wildlife));

        // The tell is a counted clip, so every client sees the charge coming
        _world.ClientMirror.ApplyNetworkEntities([Entry(1, Vector3.Zero)]);
        Assert.True(scarab.Animation.IsPlaying(GiantScarab.WindupClip));

        // The charge itself is its speed: the mirror runs when the server's body does
        _world.ClientMirror.ApplyNetworkEntities([Entry(1, new Vector3(0f, 0f, -GiantScarabConfig.ChargeSpeed))]);
        for (var i = 0; i < 120; i++) scarab.AnimateMirror((float)Dt);
        Assert.True(scarab.IsRunning, "the mirror should play its charge gait at the charge's speed");

        // The burrow hides it on the client as on the server, before the server takes it out of the world
        _world.ClientMirror.ApplyNetworkEntities([Entry(GiantScarab.BurrowAction, Vector3.Zero)]);
        Assert.True(scarab.IsBurrowing);
        for (var i = 0; i < 180; i++) scarab.AnimateMirror((float)Dt);
        Assert.True(scarab.HasStrayed);
    }

    // A client world, and one entry of it for an animal at rest: its actions counted, its posture in the item field
    private NetEntity SkyEntry(NetEntityKind kind, int actions, byte posture)
    {
        if (_world == null)
        {
            WorldSeed.Apply(WorldSeed.Default);
            _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
            _world.GetChunkManager().Headless = true;
        }
        return new NetEntity(kind, 61, new Vector3(4f, 60f, 4f), 0f, 10, actions, posture, Vector3.Zero);
    }

    [Fact]
    public void ASkyMantaMirrorsItsGlideAndItsRollFromTheSnapshot()
    {
        var entry = SkyEntry(NetEntityKind.SkyManta, 0, 0);
        _world!.ClientMirror.ApplyNetworkEntities([entry]);
        var manta = Assert.IsType<SkyManta>(Assert.Single(_world.Populations.Wildlife));
        Assert.False(manta.IsGliding);

        _world.ClientMirror.ApplyNetworkEntities([SkyEntry(NetEntityKind.SkyManta, 1, manta.PostureShowing(SkyManta.GlideClip))]);
        Assert.True(manta.IsGliding);
        Assert.True(manta.Animation.IsPlaying(SkyManta.RollClip));
    }

    [Fact]
    public void ACloudSheepMirrorsItsMissingFleeceAndItsHopFromTheSnapshot()
    {
        var shorn = new CloudSheep(EntityRegistry.Require(CloudSheep.EntityName), Vector3.Zero, spawnIn: false);
        Assert.True(shorn.TryShear());
        var entry = SkyEntry(NetEntityKind.CloudSheep, 0, 0);
        _world!.ClientMirror.ApplyNetworkEntities([entry]);
        var sheep = Assert.IsType<CloudSheep>(Assert.Single(_world.Populations.Wildlife));
        Assert.True(sheep.IsWoolly);

        // The shudder is a counted clip and the bare body its posture, so every client sees it shorn
        _world.ClientMirror.ApplyNetworkEntities([SkyEntry(NetEntityKind.CloudSheep, shorn.AttackCount, shorn.NetPosture)]);
        Assert.True(sheep.Animation.IsPlaying(CloudSheep.ShornClip));
        Assert.False(sheep.IsWoolly);
    }

    [Fact]
    public void AShrineFoxMirrorsItsSitAndItsDiggingFromTheSnapshot()
    {
        var entry = SkyEntry(NetEntityKind.ShrineFox, 0, 0);
        _world!.ClientMirror.ApplyNetworkEntities([entry]);
        var fox = Assert.IsType<ShrineFox>(Assert.Single(_world.Populations.Wildlife));
        var dig = Enumerable.Range(1, 6).First(n => fox.AttackClipFor(n) == ShrineFox.DigClip);

        _world.ClientMirror.ApplyNetworkEntities([SkyEntry(NetEntityKind.ShrineFox, 0, fox.PostureShowing(ShrineFox.SitClip))]);
        Assert.True(fox.IsSitting);
        _world.ClientMirror.ApplyNetworkEntities([SkyEntry(NetEntityKind.ShrineFox, dig, 0)]);
        Assert.False(fox.IsSitting);
        Assert.True(fox.Animation.IsPlaying(ShrineFox.DigClip));
        // The cache is the server's to lay: a mirror only shows the paws
        for (var i = 0; i < 300; i++) fox.AnimateMirror((float)Dt);
        Assert.False(fox.TryTakeUnearthed(out _));
    }

    [Fact]
    public void ASlimesSizeRidesTheSnapshotIntoTheMirror()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;

        // The ammo field carries a slime's size; a full large slime's health is above the small pool
        var pos = new Vector3(4f, 60f, 4f);
        var large = new Slime(EntityRegistry.Require("slime"), pos, SlimeSize.Max);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, large.MaxHealth, large.Size, 0, Vector3.Zero)]);
        var mirrored = Assert.Single(_world.Populations.Slimes);
        Assert.Equal(large.Size, mirrored.Size);
        Assert.Equal(large.MaxHealth, mirrored.Health);
        Assert.Equal(large.BodyHalfExtent, mirrored.BodyHalfExtent);

        // The same id at the same size updates in place
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 2, large.Size, 0, Vector3.Zero)]);
        Assert.Same(mirrored, Assert.Single(_world.Populations.Slimes));

        // A client never splits: its mirror's health arrives from the server, so a snapshot that
        // drops it across the half line, and client frames after it, leave it one slime
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, large.MaxHealth, large.Size, 0, Vector3.Zero)]);
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 1, large.Size, 0, Vector3.Zero)]);
        for (var i = 0; i < 10; i++)
            _world.Update(Dt, null);
        Assert.Same(mirrored, Assert.Single(_world.Populations.Slimes));

        // An older server's 0 reads as the smallest size, which replaces the mirror (a size is for life)
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 2, 0, 0, Vector3.Zero)]);
        var replaced = Assert.Single(_world.Mobs);
        Assert.NotSame(mirrored, replaced);
        Assert.Equal(SlimeSize.Min, Assert.IsType<Slime>(replaced).Size);
    }

    [Fact]
    public void AMobMirrorTakesTheEffectMaskAndDropsUnknownBits()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var burning = StatusEffectRegistry.Require("burning");
        var unknown = (byte)(~StatusEffectRegistry.KnownMask & 0xFF);

        // A fresh mirror spawns burning, carrying no bit the loaded content does not define
        var pos = new Vector3(4f, 60f, 4f);
        _world.ClientMirror.ApplyNetworkEntities(
            [new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 3, 0, 0, Vector3.Zero, (byte)(burning.Bit | unknown))]);
        var mirrored = Assert.Single(_world.Populations.Slimes);
        Assert.True(mirrored.Effects.IsActive(burning));
        Assert.Equal(burning.Bit, mirrored.Effects.Mask);

        // The same mirror updated in place takes the server's newest mask, here none
        _world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 3, 0, 0, Vector3.Zero)]);
        Assert.Same(mirrored, Assert.Single(_world.Populations.Slimes));
        Assert.False(mirrored.Effects.IsActive(burning));
        Assert.Equal(0u, mirrored.Effects.Mask);

        // ...and a mask of nothing but unknown bits stays empty
        _world.ClientMirror.ApplyNetworkEntities(
            [new NetEntity(NetEntityKind.Slime, 7, pos, 1f, 3, 0, 0, Vector3.Zero, unknown)]);
        Assert.Equal(0u, mirrored.Effects.Mask);
    }

    [Fact]
    public void AClientNeverTicksAMirroredPlayerEffect()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var burning = StatusEffectRegistry.Require("burning");
        Assert.True(burning.DamageShare > 0f && burning.TickSeconds > 0f);

        // The server says the player burns; the client shows it, and its physics reads the same set
        _world.ClientMirror.ApplyNetworkEffects(burning.Bit);
        Assert.True(_world.Camera.Effects!.IsActive(burning));
        var health = _world.LocalPlayer.Health;

        // Frames spanning several of the effect's tick intervals: the client deals itself no damage
        // and expires nothing, since only the server ticks effects and reports the health
        var frames = (int)Math.Ceiling(burning.TickSeconds * 3 / Dt);
        for (var i = 0; i < frames; i++)
            _world.Update(Dt, null);
        Assert.Equal(health, _world.LocalPlayer.Health);
        Assert.True(_world.Camera.Effects.IsActive(burning));

        // The server's next status, with the effect gone, clears it
        _world.ClientMirror.ApplyNetworkEffects(0);
        Assert.False(_world.Camera.Effects.IsActive(burning));
    }

    [Fact]
    public void PrimedAndFallingBlocksMirrorFromASnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;

        var sand = TerrainGenerator.SandBlock;
        Assert.True(BlockType.IsFalling(sand));

        // The wire carries the fuse in milliseconds: what is left, then the whole fuse
        var primedAt = new Vector3(3.5f, 70.5f, -2.5f);
        var primed = new NetEntity(NetEntityKind.PrimedBlock, 11, primedAt, 0f, 1500, 2000, TestExplosives.Block, Vector3.Zero);
        var cell = (X: 6, Y: 71, Z: 4);
        var cube = new NetEntity(NetEntityKind.FallingBlock, 12,
            new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f), 0f, 0, 0, sand, Vector3.Zero);
        var slime = new NetEntity(NetEntityKind.Slime, 13, new Vector3(-4f, 60f, 4f), 1f, 3, 0, 0, Vector3.Zero);
        _world.ClientMirror.ApplyNetworkEntities([primed, cube, slime]);

        var mirrored = Assert.Single(_world.Explosions.Primed);
        Assert.Equal(primedAt, mirrored.Position);
        Assert.Equal(TestExplosives.Block, mirrored.BlockId);
        Assert.Equal(primed.Health / 1000f, mirrored.FuseRemaining);
        Assert.Equal(primed.Ammo / 1000f, mirrored.FuseDuration);

        var falling = Assert.Single(_world.Falling);
        Assert.Equal(sand, falling.BlockId);
        Assert.Equal(cube.Position, falling.Position);
        Assert.True(falling.OverlapsCell(cell.X, cell.Y, cell.Z));
        Assert.False(falling.OverlapsCell(cell.X, cell.Y - 1, cell.Z));

        // Neither kind is taken for a mob: only the slime is mirrored as one
        Assert.Single(_world.Mobs);
        Assert.Single(_world.Populations.Slimes);
        Assert.Empty(_world.Drops);

        // The same id updates the same cube in place; a new id is a second cube
        var later = primed with { Position = primedAt + Vector3.UnitY, Health = primed.Health / 2 };
        var second = new NetEntity(NetEntityKind.PrimedBlock, 14, primedAt - Vector3.UnitX, 0f, 400, 500, TestExplosives.Block, Vector3.Zero);
        _world.ClientMirror.ApplyNetworkEntities([later, second, cube]);
        Assert.Equal(2, _world.Explosions.Primed.Count);
        Assert.Contains(_world.Explosions.Primed, t => ReferenceEquals(t, mirrored));
        Assert.Equal(later.Position, mirrored.Position);
        Assert.Equal(later.Health / 1000f, mirrored.FuseRemaining);
        Assert.Equal(primed.Ammo / 1000f, mirrored.FuseDuration);
        Assert.Empty(_world.Mobs);

        // A cube the next snapshot no longer lists goes, while the one still listed stays itself
        _world.ClientMirror.ApplyNetworkEntities([later, cube]);
        Assert.Same(mirrored, Assert.Single(_world.Explosions.Primed));

        // Client frames burn a mirror's fuse down to nothing and no further, but nothing lands or detonates (the server
        // alone runs both), and over unloaded chunks nothing falls through the void either
        var frames = (int)MathF.Ceiling(mirrored.FuseRemaining / (float)Dt) + 5;
        for (var i = 0; i < frames; i++)
            _world.Update(Dt, null);
        Assert.Same(mirrored, Assert.Single(_world.Explosions.Primed));
        Assert.Equal(0f, mirrored.FuseRemaining);
        Assert.Equal(later.Position, mirrored.Position);
        Assert.Equal(cube.Position, Assert.Single(_world.Falling).Position);

        // An empty snapshot clears both
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.Empty(_world.Explosions.Primed);
        Assert.Empty(_world.Falling);

        // A world that is not a client never takes mirrors, which its own Update would tick and
        // detonate
        var local = new World(null!, null!, null!, null!, null!, null!, null, null);
        local.GetChunkManager().Headless = true;
        _others.Add(local);
        local.ClientMirror.ApplyNetworkEntities([primed, cube]);
        Assert.Empty(local.Explosions.Primed);
        Assert.Empty(local.Falling);
    }

    [Fact]
    public void AShovedPrimedBlockAndAFallingCubeGlideOnBetweenSnapshotsOverLoadedGround()
    {
        TestContent.EnsureLoaded();
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var start = new Vector3(4.5f, 6.5f, 4.5f);

        var primed = new PrimedBlock(start, TestExplosives.Block, TestExplosives.Charge, 4f, 3f);
        primed.MirrorSetState(start, 3f, new Vector3(3f, 0f, 0f));
        var cube = new FallingBlock(start, TerrainGenerator.SandBlock);
        cube.MirrorSetState(start, new Vector3(0f, -5f, 2f));
        for (var i = 0; i < 6; i++)
        {
            primed.AnimateMirror((float)Dt, chunks);
            cube.Update((float)Dt, chunks);
        }

        // Each moved along the server's velocity (and fell), instead of waiting for the next snapshot
        Assert.True(primed.Position.X > start.X + 0.2f);
        Assert.True(primed.Position.Y < start.Y);
        Assert.True(cube.Position.Z > start.Z + 0.2f);
        Assert.True(cube.Position.Y < start.Y);
        // ...and never into the floor
        Assert.True(primed.Position.Y - PrimedBlock.HalfExtent >= 1f - 1e-3f);
        Assert.True(cube.Position.Y - FallingBlock.HalfExtent >= 1f - 1e-3f);
    }

    [Fact]
    public void AThrownStickIsLitAtOnceAndBecomesTheServersCopyOrGoesWhenRefused()
    {
        const int self = 5;
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var dynamite = ContentRegistry.RequireItem("dynamite").Id;
        _world.Inventory.Add(dynamite, 3);
        if (_world.Inventory.IdAt(0) != dynamite) _world.Inventory.EquipStackable(0, dynamite);
        _world.Inventory.Select(0);
        var seq = 0;
        _world.Intents.IntentRaised = intent =>
        {
            if (intent.Kind == NetIntentKind.Throw) _world.Throws.TagNewestThrow(++seq);
        };
        LitStick ThrowOne()
        {
            Assert.True(_world.Throws.TryBeginThrowCharge());
            _world.Throws.UpdateThrowCharge(PlayerConfig.ThrowChargeSeconds);
            Assert.True(_world.Throws.ReleaseThrow());
            return _world.Explosions.Sticks[^1];
        }

        // The server's entry for it is the stick already flying, never a second one beside it
        var thrown = ThrowOne();
        var listed = new NetEntity(NetEntityKind.LitStick, 21, thrown.Position + Vector3.UnitX, 0f, 2500, self, dynamite,
            thrown.Velocity);
        _world.ClientMirror.ApplyNetworkEntities([listed], self);
        Assert.Same(thrown, Assert.Single(_world.Explosions.Sticks));
        Assert.Equal(listed.Position, thrown.Position);
        // Somebody else's is one more, and is no mob
        var other = listed with { Id = 22, Ammo = self + 1 };
        _world.ClientMirror.ApplyNetworkEntities([listed, other], self);
        Assert.Equal(2, _world.Explosions.Sticks.Count);
        Assert.Empty(_world.Mobs);

        // A refused one is taken back, and what the server no longer lists went off
        var refused = ThrowOne();
        _world.Throws.DropRefusedThrow(seq);
        Assert.DoesNotContain(refused, _world.Explosions.Sticks);
        _world.ClientMirror.ApplyNetworkEntities([], self);
        Assert.Empty(_world.Explosions.Sticks);
    }

    [Fact]
    public void AMirroredFallingCubeShovesTheClientsOwnBody()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var eye = _world.Camera.Position;
        // A cube reported right where the client's body stands pushes it aside on the client's own frame
        var at = eye - new Vector3(0f, VoxelEngine.Player.Camera.EyeHeight - 0.5f, 0f);
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.FallingBlock, 21, at, 0f, 0, 0, TerrainGenerator.SandBlock, Vector3.Zero),
        ]);
        _world.Update(Dt, null);
        Assert.NotEqual(eye, _world.Camera.Position);
    }

    [Fact]
    public void TheMagmaElementalMirrorsItsStanceItsStateAndItsMarksFromTheWire()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        NetEntity Boss(int count, ushort state, int health = 900) =>
            new(NetEntityKind.MagmaElemental, 7, at, 0f, health, count, state, Vector3.Zero);
        ushort State(int phase, bool spent = false, bool shielded = false, bool dormant = false)
        {
            var source = new MagmaElemental(EntityRegistry.Require(MagmaElemental.EntityName), at, tier: 0)
            {
                Phase = phase, Spent = spent, Shielded = shielded, Dormant = dormant,
            };
            return source.PackNet();
        }

        // A fresh count is down: under the lava, asleep, no boss bar
        _world.ClientMirror.ApplyNetworkEntities([Boss((int)MagmaMove.Submerge, State(1, dormant: true))]);
        var boss = Assert.IsType<MagmaElemental>(Assert.Single(_world.Populations.CaveMobs));
        Assert.True(boss.IsSubmerged);
        Assert.True(boss.Dormant);
        Assert.False(boss.IsBoss);
        var down = boss.BodyHeight;

        // The count moving to the entrance rises it and plays the clip, shielded; to a strike, it stays up
        _world.ClientMirror.ApplyNetworkEntities([Boss((int)MagmaMove.Entrance, State(1, shielded: true))]);
        Assert.False(boss.IsSubmerged);
        Assert.True(boss.IsBoss);
        Assert.True(boss.Shielded);
        Assert.True(boss.Animation.IsPlaying(MagmaElemental.ClipOf(MagmaMove.Entrance)));
        Assert.True(boss.BodyHeight > down);

        // A strike arrives with its mark, which the mirror holds and runs down by itself between snapshots
        var mark = MagmaMark.Disc(MagmaMarkKind.Crush, at + new Vector3(3f, -3f, 0f), 3f, 1.2f) with { Id = 5 };
        _world.ClientMirror.ApplyNetworkEntities([
            Boss((int)MagmaMove.Crush, State(2), 600), NetMagmaMark.Pack(7, mark),
        ]);
        Assert.Equal(2, boss.Phase);
        Assert.False(boss.Shielded);
        Assert.Equal(600, boss.Health);
        Assert.True(boss.Animation.IsPlaying(MagmaElemental.ClipOf(MagmaMove.Crush)));
        var held = Assert.Single(boss.Marks);
        Assert.Equal(mark.Kind, held.Kind);
        Assert.Equal(mark.Origin, held.Origin);
        Assert.Equal(mark.Outer, held.Outer, 3);
        Assert.Equal(mark.Left, held.Left, 2);
        boss.AnimateMirror(0.25f);
        Assert.Equal(mark.Left - 0.25f, Assert.Single(boss.Marks).Left, 2);
        Assert.False(boss.TryTakeStruck(out _));

        // The mark leaving the list when its clock had all but run out is its strike, reported once for the burst;
        // one called off early is not
        boss.AnimateMirror(0.8f);
        var early = MagmaMark.Disc(MagmaMarkKind.Slam, at, 2f, 1.5f) with { Id = 6 };
        _world.ClientMirror.ApplyNetworkEntities([Boss((int)MagmaMove.Crush, State(2, spent: true), 600), NetMagmaMark.Pack(7, early)]);
        Assert.True(boss.Spent);
        Assert.True(boss.TryTakeStruck(out var struck));
        Assert.Equal(MagmaMarkKind.Crush, struck.Kind);
        Assert.False(boss.TryTakeStruck(out _));
        _world.ClientMirror.ApplyNetworkEntities([Boss((int)MagmaMove.Submerge, State(2), 600)]);
        Assert.Empty(boss.Marks);
        Assert.False(boss.TryTakeStruck(out _));
        Assert.True(boss.IsSubmerged);
        Assert.Same(boss, Assert.Single(_world.Populations.CaveMobs));
    }

    [Fact]
    public void TheOldBloomMirrorsItsHeartsItsPetalsAndItsMarksFromTheWire()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        var source = new OldBloom(EntityRegistry.Require(OldBloom.EntityName), at);
        NetEntity Boss(BloomMove move) =>
            new(NetEntityKind.OldBloom, 7, at, 0f, source.Health, (int)move, source.PackNet(), source.NetVector);

        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Rise)]);
        var boss = Assert.IsType<OldBloom>(Assert.Single(_world.Populations.GardenBosses));
        Assert.True(boss.Dormant);
        Assert.False(boss.IsBoss);

        // Awake for two players and open, its pool and its hearts are the server's
        source.Wake(2);
        source.Open = true;
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Peel)]);
        Assert.True(boss.IsBoss);
        Assert.True(boss.Open);
        Assert.Equal(source.MaxHealth, boss.MaxHealth);
        Assert.Equal(source.BossBarParts, boss.BossBarParts);
        var bars = new BossBarPieces();
        IReadOnlyList<BossBarPiece> Bars(float dt) =>
            bars.Step(BossSelection.Nearest(_world.Populations.GardenBosses.ToArray<Mob>(), at)!.Value, dt, 600f, 12f);
        Assert.Equal(3, Bars(0f).Count);
        Assert.True(boss.Animation.IsPlaying(OldBloom.ClipOf(BloomMove.Peel)));
        // Opening is what its burst of spores is shown by
        Assert.True(boss.TryTakeCue(out var opened));
        Assert.Equal(GardenBossCue.Burst, opened);
        while (boss.TryTakeCue(out _)) { }

        // Blows its cover stopped there sway the same leaves here, each once, and bare hearts sway none
        source.Open = false;
        source.ScaleDamage(10, at + BloomLeaves.SideOf(4) * 4f);
        source.ScaleDamage(10, at + BloomLeaves.SideOf(1) * 4f);
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Peel)]);
        Assert.True(boss.Leaves.TryTakeStruck(out var first));
        Assert.True(boss.Leaves.TryTakeStruck(out var second));
        Assert.Equal((1, 4), (Math.Min(first, second), Math.Max(first, second)));
        source.Open = true;
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Peel)]);
        Assert.False(boss.Leaves.TryTakeStruck(out _));
        while (boss.TryTakeCue(out _)) { }

        // A heart dies there: it goes dark here, its burst shown once, and the petals close
        var side = at + OldBloom.HeartSide(1) * 4f;
        source.TakeDamage(source.ScaleDamage(source.MaxHealth, side));
        var mark = GardenMark.Disc(GardenMarkKind.RootWhip, at + new Vector3(6f, 0f, 0f), 1.6f, 1f) with { Id = 5 };
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Shriek), NetGardenMark.Pack(7, mark)]);
        Assert.Equal(source.DeadHearts, boss.DeadHearts);
        Assert.Equal(0, boss.HeartHealth(1));
        Assert.Equal(source.Health, boss.Health);
        Assert.False(boss.Open);
        Assert.True(boss.TryTakeCue(out var cue));
        Assert.Equal(GardenBossCue.HeartLost, cue);
        Assert.Equal(at, boss.Position);
        // Its bar goes from the client's HUD, and one that only now looks never gets it
        Bars(1f);
        Assert.Equal(2, Bars(1f).Count);
        bars.Reset();
        Assert.Equal(2, Bars(0f).Count);

        // The mark runs down by itself between snapshots, and leaving the list then is its strike
        Assert.Equal(mark.Kind, Assert.Single(boss.Marks).Kind);
        boss.AnimateMirror(0.9f);
        Assert.False(boss.TryTakeStruck(out _));
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Shriek)]);
        Assert.Empty(boss.Marks);
        Assert.True(boss.TryTakeStruck(out var struck));
        Assert.Equal(mark.Id, struck.Id);
        Assert.Same(boss, Assert.Single(_world.Populations.GardenBosses));

        // It cowers here for as long as it does there
        source.Recovering = true;
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Shriek)]);
        Assert.True(boss.Recovering);
        Assert.False(boss.Open);
        source.Recovering = false;
        _world.ClientMirror.ApplyNetworkEntities([Boss(BloomMove.Shriek)]);
        Assert.False(boss.Recovering);
    }

    [Fact]
    public void TheAntleredOneMirrorsItsStanceAndTheHitsOnItsBackFromTheWire()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        var source = new AntleredOne(EntityRegistry.Require(AntleredOne.EntityName), at);
        source.Wake(1);
        NetEntity Boss(AntlerMove move) =>
            new(NetEntityKind.AntleredOne, 7, at, source.Facing, source.Health, (int)move, source.PackNet(), Vector3.Zero);

        // A client that joins mid-fight replays nothing, neither a clip nor a hit it did not see
        source.Raging = true;
        source.TakeDamage(source.ScaleDamage(100, at - source.Heading * 3f));
        _world.ClientMirror.ApplyNetworkEntities([Boss(AntlerMove.Stomp)]);
        var boss = Assert.IsType<AntleredOne>(Assert.Single(_world.Populations.GardenBosses));
        Assert.True(boss.Raging);
        Assert.False(boss.Animation.IsActionPlaying);
        Assert.False(boss.TryTakeCue(out _));

        source.Stuck = true;
        source.TakeDamage(source.ScaleDamage(100, at - source.Heading * 3f));
        _world.ClientMirror.ApplyNetworkEntities([Boss(AntlerMove.Crash)]);
        Assert.True(boss.Stuck);
        Assert.Equal(source.Health, boss.Health);
        Assert.True(boss.Animation.IsPlaying(AntleredOne.ClipOf(AntlerMove.Crash)));
        Assert.True(boss.TryTakeCue(out var cue));
        Assert.Equal(GardenBossCue.BackHit, cue);

        // Gone from the list it falls: the client plays its death out
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(boss.IsDying);
    }

    [Fact]
    public void AMirroredLeapRisesFromWhereTheStagStoodAndLandsOnItsMarkWithoutAnotherSnapshot()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        var source = new AntleredOne(EntityRegistry.Require(AntleredOne.EntityName), at);
        source.Wake(1);
        NetEntity Boss(AntlerMove move, Vector3 position, Vector3 velocity) =>
            new(NetEntityKind.AntleredOne, 7, position, source.Facing, source.Health, (int)move, source.PackNet(), velocity);

        _world.ClientMirror.ApplyNetworkEntities([Boss(AntlerMove.Roar, at, Vector3.Zero)]);
        var boss = Assert.IsType<AntleredOne>(Assert.Single(_world.Populations.GardenBosses));

        // It is in the air already when the client hears of it
        var landing = source.Feet + new Vector3(10f, 0f, -5f);
        var velocity = new Vector3(10f, 0f, -5f);
        var mark = GardenMark.Landing(landing, 5f, 4f, 1f).After(0.1f) with { Id = 3 };
        var up = source.Position - source.Feet;
        _world.ClientMirror.ApplyNetworkEntities([
            Boss(AntlerMove.Leap, mark.LeapPoint(velocity) + up, velocity), NetGardenMark.Pack(7, mark),
        ]);
        const float step = 0.05f;
        var (before, highest) = (boss.Position, 0f);
        for (var left = mark.Left; left > step * 0.5f; left -= step)
        {
            boss.AnimateMirror(step);
            Assert.True(Vector3.Distance(before, boss.Position) < 3f, "it jumped there");
            before = boss.Position;
            highest = MathF.Max(highest, boss.Feet.Y - landing.Y);
        }
        Assert.True(highest > 3f, $"it rose {highest} blocks");
        Assert.True(Vector3.Distance(landing, boss.Feet) < 0.05f, $"it came down at {boss.Feet}, not at {landing}");

        _world.ClientMirror.ApplyNetworkEntities([Boss(AntlerMove.Leap, landing + up, Vector3.Zero)]);
        Assert.True(boss.TryTakeStruck(out var struck));
        Assert.Equal(GardenMarkKind.Leap, struck.Kind);
        boss.AnimateMirror(step);
        Assert.True(Vector3.Distance(landing, boss.Feet) < 0.05f);
    }

    [Fact]
    public void TheForestEntMirrorsItsSleepItsWakingAndItsRageFromTheWire()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        var source = new ForestEnt(EntityRegistry.Require(ForestEnt.EntityName), at);
        NetEntity Ent(EntMove move) =>
            new(NetEntityKind.ForestEnt, 7, at, source.Facing, source.Health, (int)move, source.PackNet(), Vector3.Zero);

        // Asleep it is a tree here too, and one that leaves the list so is gone at once, not felled
        _world.ClientMirror.ApplyNetworkEntities([Ent(EntMove.Rise)]);
        var tree = Assert.Single(_world.Populations.ForestEnts);
        Assert.True(tree.IsConcealed);
        Assert.True(tree.StandsAsOak);
        Assert.Equal(source.CrownShare, tree.CrownShare);
        Assert.Equal(source.Feet, tree.Feet);
        _world.ClientMirror.ApplyNetworkEntities([]);
        tree.AnimateMirror(0.05f);
        Assert.True(tree.IsRemovable);

        _world.ClientMirror.ApplyNetworkEntities([Ent(EntMove.Rise) with { Id = 8 }]);
        var ent = Assert.Single(_world.Populations.ForestEnts, e => !e.IsDying);
        source.Wake(1);
        // A move's attack count names it by its remainder, so the same clip again is a whole round on
        var moves = Enum.GetValues<EntMove>().Length;
        _world.ClientMirror.ApplyNetworkEntities([Ent(EntMove.Rise) with { Id = 8, Ammo = moves }]);
        Assert.False(ent.Dormant);
        Assert.True(ent.IsChanging);
        Assert.False(ent.IsBoss);
        // Its own trunk stands in the oak's place, still under the oak's leaves
        Assert.False(ent.StandsAsOak);
        Assert.Equal(1f, ent.CrownShare);

        source.Raging = true;
        _world.ClientMirror.ApplyNetworkEntities([Ent(EntMove.Rise) with { Id = 8, Ammo = moves + (int)EntMove.Slam }]);
        Assert.Equal(EntMove.Slam, ent.Move);
        Assert.True(ent.Raging);
        Assert.True(ent.IsBoss);
        Assert.Equal(0f, ent.CrownShare);

        // Slain it falls: the client plays its death out
        _world.ClientMirror.ApplyNetworkEntities([]);
        Assert.True(ent.IsDying);
        ent.AnimateMirror(0.05f);
        Assert.False(ent.IsRemovable);
    }

    [Fact]
    public void AClientJoiningMidFightSeesTheMagmaElementalUpInItsPhaseWithItsMarks()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var at = new Vector3(4f, 60f, 4f);
        var source = new MagmaElemental(EntityRegistry.Require(MagmaElemental.EntityName), at, tier: 0)
        {
            Phase = 3, Dormant = false,
        };
        var mark = MagmaMark.Disc(MagmaMarkKind.Smash, at, 3f, 1f) with { Id = 9 };

        // Its very first snapshot: the count's remainder says it is up, mid-smash, and nothing is replayed
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.MagmaElemental, 7, at, 0f, 200, Enum.GetValues<MagmaMove>().Length * 3 + (int)MagmaMove.Smash, source.PackNet(), Vector3.Zero),
            NetMagmaMark.Pack(7, mark),
        ]);
        var boss = Assert.IsType<MagmaElemental>(Assert.Single(_world.Populations.CaveMobs));
        Assert.False(boss.IsSubmerged);
        Assert.False(boss.Dormant);
        Assert.Equal(3, boss.Phase);
        Assert.Equal(MagmaMove.Smash, boss.Move);
        Assert.False(boss.Animation.IsActionPlaying);
        Assert.Single(boss.Marks);
    }

    [Fact]
    public void AMirroredShotIsKnownByItsDrawAndTheBowItsArcherHolds()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        var bow = ContentRegistry.RequireItem("webshot_bow").Id;
        var arrow = ContentRegistry.RequireItem("flint_arrow").Id;
        var eye = _world.Camera.Position;
        _world.ClientMirror.SyncRemotePlayers([new RemotePlayerSnapshot(7, "Archer", eye, 0f, 0f, HeldId: bow),
            new RemotePlayerSnapshot(8, "Lefty", eye, 0f, 0f, OffhandId: bow)], selfId: 1);
        NetEntity Shot(int id, int archer, float draw = 1f) => new(NetEntityKind.Projectile, id, eye, 0f,
            NetEntity.PackShot(draw >= 1f, draw), archer, arrow, new Vector3(10f, 0f, 0f));

        _world.ClientMirror.ApplyNetworkEntities([Shot(21, 7), Shot(22, 8)], 1);
        Assert.All(_world.ClientMirror.Projectiles, p => Assert.Equal(bow, p.BowId));
        Assert.All(_world.ClientMirror.Projectiles, p => Assert.True(p.Critical && p.Draw >= 1f));

        // An archer this client does not know leaves the bow unknown, and a half-drawn shot is one here too
        _world.ClientMirror.ApplyNetworkEntities([Shot(23, 9, draw: 0.5f)], 1);
        var mirrored = Assert.Single(_world.ClientMirror.Projectiles);
        Assert.Equal(0, mirrored.BowId);
        Assert.False(mirrored.Critical);
        Assert.Equal(0.5f, mirrored.Draw, 2);
    }

    [Fact]
    public void ProjectilesMirrorFromASnapshotFlyOnBetweenThemAndSkipTheClientsOwnThrows()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var bolt = ContentRegistry.RequireItem("ember_shard").Id;
        var javelin = ContentRegistry.RequireItem("javelin").Id;
        const int self = 3;

        // A mob's bolt (no thrower), another player's javelin and this client's own javelin
        var mobBolt = new NetEntity(NetEntityKind.Projectile, 21, new Vector3(0f, 200f, 0f), 0f, 0, 0, bolt,
            new Vector3(10f, 0f, 0f));
        var theirs = new NetEntity(NetEntityKind.Projectile, 22, new Vector3(5f, 200f, 5f), 0f, 0, 5, javelin,
            new Vector3(0f, 0f, -10f));
        var mine = new NetEntity(NetEntityKind.Projectile, 23, new Vector3(-5f, 200f, 5f), 0f, 0, self, javelin,
            new Vector3(0f, 0f, -10f));
        _world.ClientMirror.ApplyNetworkEntities([mobBolt, theirs, mine], self);

        Assert.Equal(2, _world.ClientMirror.Projectiles.Count);
        Assert.Contains(_world.ClientMirror.Projectiles, p => p.ItemId == bolt);
        Assert.Contains(_world.ClientMirror.Projectiles, p => p.ItemId == javelin);
        Assert.Empty(_world.Mobs);
        Assert.Empty(_world.Drops);

        // Between snapshots they fly on along their velocity and are drawn
        var flying = Assert.Single(_world.ClientMirror.Projectiles, p => p.ItemId == bolt);
        _world.Update(Dt, null);
        Assert.True(flying.Position.X > mobBolt.Position.X);
        Assert.Contains(_world.Projectiles, p => ReferenceEquals(p, flying));

        // The next snapshot corrects the same mirror in place; one it no longer lists is gone
        var later = mobBolt with { Position = new Vector3(3f, 199f, 0f) };
        _world.ClientMirror.ApplyNetworkEntities([later], self);
        Assert.Same(flying, Assert.Single(_world.ClientMirror.Projectiles));
        Assert.Equal(later.Position, flying.Position);
        _world.ClientMirror.ApplyNetworkEntities([], self);
        Assert.Empty(_world.ClientMirror.Projectiles);
    }

    [Fact]
    public void AMirroredProjectileTurnsInTheAirLikeTheServersFromWhatTheSnapshotCarries()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;

        // Every flight style: a tumbling bone, a point-first ember shard and a spinning stone
        var id = 30;
        foreach (var name in new[] { "bone", "ember_shard", "flint" })
        {
            var item = ContentRegistry.RequireItem(name).Id;
            var origin = new Vector3(id, 200f, 0f);
            var velocity = new Vector3(6f, 2f, -3f);
            var server = new ThrownProjectile(item, origin, velocity, 3f, 1f, gravityScale: 0.5f);
            _world.ClientMirror.ApplyNetworkEntities(
                [new NetEntity(NetEntityKind.Projectile, id++, origin, server.GravityScale, 0, 0, item, velocity)]);
            var mirror = Assert.Single(_world.ClientMirror.Projectiles);

            // The item, the launch point and the velocity are all a client gets, and all the turn is made of
            Assert.Equal(server.Flight, mirror.Flight);
            Assert.Equal(server.Orientation, mirror.Orientation);
            for (var i = 0; i < 10; i++)
            {
                server.Update((float)Dt, _world.GetChunkManager(), null, out _);
                _world.ClientMirror.AdvanceProjectiles((float)Dt);
            }
            Assert.Equal(server.Position, mirror.Position);
            Assert.Equal(server.Orientation, mirror.Orientation);
            _world.ClientMirror.ApplyNetworkEntities([]);
        }
    }

    [Fact]
    public void LuresMirrorFromASnapshotFlyOnWhileAirborneHoldWhileFloatingAndGoWhenReeledIn()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        _world.GetChunkManager().Headless = true;
        var bait = ItemRegistry.All.First(i => i.Bait != null).Id;
        const int self = 3;

        // This client's own lure in flight and another angler's floating, bitten one: both are drawn
        var flying = new NetEntity(NetEntityKind.Lure, 31, new Vector3(0f, 200f, 0f), 0f, 0, self, bait,
            new Vector3(6f, 0f, 0f));
        var floating = new NetEntity(NetEntityKind.Lure, 32, new Vector3(5f, 200f, 5f), 0f,
            NetEntity.NetLureFloating | NetEntity.NetLureBitten, 5, 0, Vector3.Zero);
        _world.ClientMirror.ApplyNetworkEntities([flying, floating], self);

        Assert.Equal(2, _world.Angling.Lures.Count);
        var mine = Assert.Single(_world.Angling.Lures, l => l.OwnerId == self);
        var theirs = Assert.Single(_world.Angling.Lures, l => l.OwnerId == 5);
        Assert.Equal(bait, mine.BaitId);
        Assert.True(theirs.InWater);
        Assert.True(theirs.IsBitten);
        Assert.Empty(_world.Mobs);

        // Between snapshots the airborne one flies on and falls, the floating one holds
        _world.Update(Dt, null);
        Assert.True(mine.Position.X > flying.Position.X);
        Assert.True(mine.Position.Y < flying.Position.Y);
        Assert.Equal(floating.Position, theirs.Position);

        // The next snapshot corrects the same copy; one it no longer lists was reeled in
        var landed = flying with { Position = new Vector3(2f, 198f, 0f), Health = NetEntity.NetLureFloating };
        _world.ClientMirror.ApplyNetworkEntities([landed], self);
        Assert.Same(mine, Assert.Single(_world.Angling.Lures));
        Assert.True(mine.InWater);
        Assert.Equal(landed.Position, mine.Position);
        _world.ClientMirror.ApplyNetworkEntities([], self);
        Assert.Empty(_world.Angling.Lures);
    }

    [Fact]
    public void A_mummy_mirrors_its_entrance_and_its_sinking_and_a_pharaoh_its_scaled_pool_and_its_rising()
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null);
        _world.GetChunkManager().Headless = true;
        var pos = new Vector3(4f, 60f, 4f);
        var pharaohType = EntityRegistry.Require(Pharaoh.EntityName);
        var trio = new Pharaoh(pharaohType, pos, players: 3);
        var risen = new Mummy(EntityRegistry.Require(Mummy.EntityName), pos, MummyEntrance.Rise);

        // A mummy still climbing out of its sarcophagus and a seated pharaoh whose pool the server scaled for three
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Mummy, 21, pos, 0f, 80, 0, risen.PackNet(), Vector3.Zero),
            new NetEntity(NetEntityKind.Pharaoh, 22, pos + Vector3.UnitX * 4f, 0f, trio.MaxHealth, 0, trio.PackNet(),
                Vector3.Zero),
        ]);
        var mummy = Assert.IsType<Mummy>(Assert.Single(_world.Populations.CaveMobs, m => m is Mummy));
        var pharaoh = Assert.IsType<Pharaoh>(Assert.Single(_world.Populations.CaveMobs, m => m is Pharaoh));
        Assert.True(mummy.Animation.IsPlaying(Mummy.RiseClip));
        Assert.True(pharaoh.IsSeated);
        Assert.Equal(trio.MaxHealth, pharaoh.MaxHealth);
        Assert.Equal(trio.MaxHealth, pharaoh.Health);
        Assert.True(pharaoh.MaxHealth > new Pharaoh(pharaohType, pos).MaxHealth);

        // The mummy sinks back into the sand at dawn and the pharaoh rises from its throne: both show it
        var sinking = new Mummy(EntityRegistry.Require(Mummy.EntityName), pos, MummyEntrance.None);
        sinking.BeginSink();
        _world.ClientMirror.ApplyNetworkEntities([
            new NetEntity(NetEntityKind.Mummy, 21, pos, 0f, 80, 0, sinking.PackNet(), Vector3.Zero),
            new NetEntity(NetEntityKind.Pharaoh, 22, pos + Vector3.UnitX * 4f, 0f, trio.MaxHealth, 1, trio.PackNet(),
                Vector3.Zero),
        ]);
        Assert.True(mummy.IsSinking);
        Assert.False(pharaoh.IsSeated);
    }
}
