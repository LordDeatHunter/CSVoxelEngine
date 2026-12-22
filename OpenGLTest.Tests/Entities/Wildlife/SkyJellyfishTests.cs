using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Silk.NET.Input;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The sky jellyfish, driven headless: it keeps to its band of heights by pulsing, its pulse's thrust is the only
/// push it gives itself, it harms nobody, and its bell is a one-way platform that catches a body coming down onto
/// it, carries it, cushions its landing and reads as ground to the server's movement rules.
/// </summary>
public sealed class SkyJellyfishTests
{
    public SkyJellyfishTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static SkyJellyfish Spawned(WildlifeManager manager, Vector3 center) =>
        (SkyJellyfish)manager.Spawn(SkyJellyfish.EntityName, center, spawnIn: false)!;

    // Somebody far away keeps a mob in play (with no one about it does not wander)
    private static readonly IMobTarget[] Bystander = [new StubTarget(new Vector3(40f, 100f, 40f)) { IsFlying = true }];

    private static ChunkManager OpenSky() => new(null!);

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    private static Vector3 EyeAtFeet(float x, float feet, float z) => new(x, feet + Camera.EyeHeight, z);

    private static float FeetOf(Camera camera) => camera.Position.Y - Camera.EyeHeight;

    [Fact]
    public void OverOpenSkyItKeepsToItsBandOfHeightsByPulsing()
    {
        var chunks = OpenSky();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 100f, 8f));
        var drops = new DropManager();

        var lowest = jelly.Position.Y;
        var highest = jelly.Position.Y;
        for (var t = 0f; t < 240f; t += Dt)
        {
            manager.Update(Dt, chunks, drops, Bystander);
            lowest = MathF.Min(lowest, jelly.Position.Y);
            highest = MathF.Max(highest, jelly.Position.Y);
        }

        // A pulse takes a moment to lift it and its thrust carries it a little past where it began
        var thrustCarry = WildlifeConfig.SkyJellyThrustSpeed * WildlifeConfig.SkyJellyThrustSpeed
                          / (2f * WildlifeConfig.SkyJellyThrustDrag) + WildlifeConfig.SkyJellyRiseSpeed;
        Assert.True(jelly.AttackCount > 0, "it never pulsed");
        Assert.True(lowest > jelly.Home.Y - WildlifeConfig.SkyJellyRoamDropBlocks - 2f, $"it sank to {lowest}");
        Assert.True(highest < jelly.Home.Y + WildlifeConfig.SkyJellyRoamRiseBlocks + thrustCarry + 1f, $"it rose to {highest}");
    }

    [Fact]
    public void ThePulsesThrustIsTheOnlyPushItGivesItself()
    {
        var chunks = OpenSky();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 100f, 8f));
        var drops = new DropManager();

        var thrusts = 0;
        for (var t = 0f; t < 120f; t += Dt)
        {
            var before = jelly.Velocity.Y;
            manager.Update(Dt, chunks, drops, Bystander);
            if (jelly.Velocity.Y <= before + 0.5f) continue;

            thrusts++;
            Assert.True(jelly.Animation.IsPlaying(SkyJellyfish.PulseClip), "it sped upward without a pulse");
            Assert.True(jelly.IsRising);
        }

        Assert.True(thrusts > 0, "no pulse ever lifted it");
        Assert.Equal(jelly.AttackCount, thrusts);
    }

    [Fact]
    public void ABlowMakesAGlidingOnePulseAtOnce()
    {
        var chunks = OpenSky();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 100f, 8f));
        var drops = new DropManager();
        for (var t = 0f; t < 60f && (jelly.IsRising || jelly.Animation.IsActionPlaying || t < 1f); t += Dt)
            manager.Update(Dt, chunks, drops, Bystander);
        Assert.False(jelly.IsRising);

        var pulses = jelly.AttackCount;
        jelly.TakeDamage(1);
        manager.Update(Dt, chunks, drops, Bystander);
        // The hurt flinch is an overlay: the pulse plays under it
        Assert.Equal(pulses + 1, jelly.AttackCount);
    }

    [Fact]
    public void ItHeedsAndHurtsNobodyHoweverClose()
    {
        var chunks = OpenSky();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 100f, 8f));
        var drops = new DropManager();
        var player = new StubTarget(jelly.Position);
        IMobTarget[] targets = [player];

        for (var t = 0f; t < 30f; t += Dt)
        {
            player.Eye = jelly.Position + new Vector3(0.5f, 0f, 0f);
            manager.Update(Dt, chunks, drops, targets);
        }

        Assert.False(jelly.Heeds(targets));
        Assert.Equal(0, player.DamageTaken);
        Assert.Equal(0, manager.DamageDealtThisFrame);
    }

    // At every frame rate: a short frame's gravity moves a resting body less than the bell sinks under it
    [Theory]
    [InlineData(1f / 30f)]
    [InlineData(1f / 60f)]
    [InlineData(1f / 300f)]
    public void ABodyComingDownOntoItsBellStandsThereAndIsCarriedThroughItsPulses(float dt)
    {
        var chunks = StoneFloor();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 9f, 8f));
        var drops = new DropManager();
        IReadOnlyList<Mob> mobs = manager.Mobs;
        var camera = new Camera(null, null);
        camera.TestTeleport(EyeAtFeet(8f, MobPlatforms.TopOf(jelly) + 4f, 8f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        IMobTarget[] targets = [camera];

        var landed = false;
        var pulsesAtLanding = 0;
        for (var t = 0f; t < 90f; t += dt)
        {
            camera.Update(dt, keys, chunks, mobs);
            manager.Update(dt, chunks, drops, targets);
            if (!landed)
            {
                landed = camera.IsOnPlatform;
                pulsesAtLanding = jelly.AttackCount;
                continue;
            }

            Assert.True(camera.IsOnPlatform && camera.IsGrounded, $"the bell dropped its rider after {t} s");
            Assert.True(MathF.Abs(FeetOf(camera) - MobPlatforms.TopOf(jelly)) < 0.25f, "the rider left the bell's top");
            Assert.True(MobPlatforms.Over(camera.Position, jelly), "the rider was not carried along");
        }

        Assert.True(landed, "the body fell through the bell");
        Assert.True(jelly.AttackCount > pulsesAtLanding, "the ride never saw a pulse");
    }

    [Fact]
    public void TheBellHoldsOnlyWhatComesDownOntoIt()
    {
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 9f, 8f));
        IReadOnlyList<Mob> mobs = manager.Mobs;
        var top = MobPlatforms.TopOf(jelly);

        // Down onto the top: held
        Assert.Same(jelly, MobPlatforms.Catch(mobs, EyeAtFeet(8f, top - 0.2f, 8f), top + 0.3f, -12f, null, Dt));
        // Walking through its tentacles, or rising through it from below: never
        Assert.Null(MobPlatforms.Catch(mobs, EyeAtFeet(8f, top - 2f, 8f), top - 2f, -0.5f, null, Dt));
        Assert.Null(MobPlatforms.Catch(mobs, EyeAtFeet(8f, top - 0.1f, 8f), top - 0.3f, 8f, null, Dt));
        // Beside it: nothing under the feet
        var beside = jelly.BodyHalfExtent + PlayerPhysics.PlayerRadius + 0.2f;
        Assert.Null(MobPlatforms.Catch(mobs, EyeAtFeet(8f + beside, top - 0.2f, 8f), top + 0.3f, -12f, null, Dt));
    }

    // The lengths of a part matrix's three axes: how big the part is drawn along each
    private static Vector3 SizeOf(Matrix4x4 m) => new(
        new Vector3(m.M11, m.M12, m.M13).Length(),
        new Vector3(m.M21, m.M22, m.M23).Length(),
        new Vector3(m.M31, m.M32, m.M33).Length());

    [Fact]
    public void ABodyLandingOnItsBellSetsTheBellWobblingAndTheWobbleRingsOutToRest()
    {
        var chunks = StoneFloor();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 9f, 8f));
        IReadOnlyList<Mob> mobs = manager.Mobs;
        var camera = new Camera(null, null);
        camera.TestTeleport(EyeAtFeet(8f, MobPlatforms.TopOf(jelly) + 4f, 8f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();

        for (var i = 0; i < 240 && !camera.IsOnPlatform; i++)
        {
            Assert.Equal(0f, jelly.BellSquash);
            camera.Update(Dt, keys, chunks, mobs);
            jelly.AnimateCosmetics(Dt, chunks);
        }
        Assert.True(camera.IsOnPlatform);

        // Standing there afterwards kicks it no further: only the landing does
        var deepest = 0f;
        var highest = 0f;
        for (var t = 0f; t < 10f; t += Dt)
        {
            camera.Update(Dt, keys, chunks, mobs);
            jelly.AnimateCosmetics(Dt, chunks);
            deepest = MathF.Max(deepest, jelly.BellSquash);
            highest = MathF.Min(highest, jelly.BellSquash);
        }

        Assert.True(deepest > 0f, "the landing did not press the bell");
        Assert.True(highest < 0f, "the bell never sprang back past its shape");
        Assert.True(-highest < deepest, "the wobble grew instead of dying down");
        Assert.Equal(0f, jelly.BellSquash);
        var rig = PlayerRig.FromBbmodel(jelly.Type.Model);
        Assert.Equal(jelly.Animation.GetPartMatrix(SkyJellyfish.BellPart, rig, jelly.Feet, jelly.Facing),
            Posed(jelly, rig, SkyJellyfish.BellPart));
    }

    private static Matrix4x4 Posed(SkyJellyfish jelly, PlayerRig rig, string part)
    {
        var skeleton = new RigSkeleton(rig);
        var parts = new Matrix4x4[skeleton.Names.Length];
        jelly.PoseParts(skeleton, parts);
        return parts[skeleton.IndexOf(part)];
    }

    [Fact]
    public void TheWobbleSquashesTheBellAndItsRimWhileTheTentaclesKeepTheirSizeAndFollowIt()
    {
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 100f, 8f));
        var rig = PlayerRig.FromBbmodel(jelly.Type.Model);
        Matrix4x4 Clips(string part) => jelly.Animation.GetPartMatrix(part, rig, jelly.Feet, jelly.Facing);

        jelly.LandedOn(WildlifeConfig.SkyJellyBounceFullSpeed);
        // A few frames in the bell is on its way down
        for (var i = 0; i < 6; i++) jelly.AnimateCosmetics(Dt, null);
        Assert.True(jelly.BellSquash > 0f);

        foreach (var part in new[] { SkyJellyfish.BellPart, SkyJellyfish.RimPart })
        {
            var rest = SizeOf(Clips(part));
            var pressed = SizeOf(Posed(jelly, rig, part));
            Assert.True(pressed.Y < rest.Y, $"{part} is no flatter");
            Assert.True(pressed.X > rest.X && pressed.Z > rest.Z, $"{part} did not bulge");
        }

        // What hangs from the bell rides it down at its own size, in the pose its clips give it
        foreach (var part in new[] { "Arm1", "Tentacle1", "Tentacle1Lower" })
        {
            var rest = Clips(part);
            var pressed = Posed(jelly, rig, part);
            // A part its clip has tilted keeps a trace of the squash, a small share of what the bell shows
            Assert.True((SizeOf(pressed) - SizeOf(rest)).Length() < jelly.BellSquash * 0.05f, $"{part} changed size");
            Assert.True(pressed.Translation.Y < rest.Translation.Y, $"{part} did not follow the bell down");
        }
    }

    [Fact]
    public void AHarderLandingWobblesTheBellMoreUpToACapAndADyingOneNotAtAll()
    {
        var soft = SkyJellyfish.BounceKick(0f);
        var full = SkyJellyfish.BounceKick(WildlifeConfig.SkyJellyBounceFullSpeed);
        Assert.True(soft > 0f, "a soft step onto the bell shows nothing");
        Assert.True(SkyJellyfish.BounceKick(WildlifeConfig.SkyJellyBounceFullSpeed * 0.75f) is var mid && mid > soft && mid < full);
        Assert.Equal(full, SkyJellyfish.BounceKick(WildlifeConfig.SkyJellyBounceFullSpeed * 10f));

        var jelly = Spawned(NewManager(), new Vector3(8f, 100f, 8f));
        jelly.TakeDamage(jelly.MaxHealth);
        jelly.LandedOn(WildlifeConfig.SkyJellyBounceFullSpeed);
        jelly.AnimateCosmetics(Dt, null);
        Assert.Equal(0f, jelly.BellSquash);
    }

    [Fact]
    public void AJumpLeavesTheBellAndADyingOneHoldsNobody()
    {
        var chunks = StoneFloor();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 9f, 8f));
        IReadOnlyList<Mob> mobs = manager.Mobs;
        var camera = new Camera(null, null);
        camera.TestTeleport(EyeAtFeet(8f, MobPlatforms.TopOf(jelly) + 0.5f, 8f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();
        for (var i = 0; i < 60 && !camera.IsOnPlatform; i++) camera.Update(Dt, keys, chunks, mobs);
        Assert.True(camera.IsOnPlatform);

        keys.Press([Key.Space]);
        camera.Update(Dt, keys, chunks, mobs);
        keys.ReleaseAll();
        Assert.False(camera.IsOnPlatform);
        Assert.True(camera.VerticalVelocity > 0f, "the jump did not leave the bell");

        for (var i = 0; i < 120 && !camera.IsOnPlatform; i++) camera.Update(Dt, keys, chunks, mobs);
        Assert.True(camera.IsOnPlatform, "the jump did not come back down onto the bell");

        jelly.TakeDamage(jelly.MaxHealth);
        Assert.False(jelly.IsPlatform);
        camera.Update(Dt, keys, chunks, mobs);
        Assert.False(camera.IsOnPlatform);
    }

    [Fact]
    public void TheServerTakesABodyOnTheBellAsStandingAndItsLandingAsCushioned()
    {
        var chunks = StoneFloor();
        var manager = NewManager();
        var jelly = Spawned(manager, new Vector3(8f, 9f, 8f));
        IReadOnlyList<Mob> mobs = manager.Mobs;
        var top = MobPlatforms.TopOf(jelly);
        var standing = EyeAtFeet(8f, top, 8f);

        // Standing still in mid-air is a hover the rules refuse, unless a platform holds the body
        static int FirstRejection(ChunkManager chunks, Vector3 eye, IReadOnlyList<Mob>? platforms)
        {
            var state = new MovementState();
            var steps = (int)(NetworkConfig.NetHoverGraceSeconds * 3 / NetworkConfig.NetPlayerStateSeconds);
            for (var i = 0; i < steps; i++)
                if (MovementRules.Judge(eye, eye, NetworkConfig.NetPlayerStateSeconds, false, chunks, state, out _,
                        platforms: platforms) == MoveVerdict.Rejected)
                    return i;
            return -1;
        }

        Assert.True(FirstRejection(chunks, standing, null) >= 0);
        Assert.Equal(-1, FirstRejection(chunks, standing, mobs));

        // The same long fall is billed on stone and free on the bell
        static int FallDamage(ChunkManager chunks, float from, float onto, float x, IReadOnlyList<Mob>? platforms)
        {
            var player = new ServerPlayer(1, "Faller", EyeAtFeet(x, from, 8f));
            for (var feet = from; feet > onto; feet -= 0.5f)
            {
                player.Position = EyeAtFeet(x, feet, 8f);
                player.ObserveAcceptedState(chunks, NetworkConfig.NetPlayerStateSeconds, platforms);
            }
            player.Position = EyeAtFeet(x, onto, 8f);
            player.ObserveAcceptedState(chunks, NetworkConfig.NetPlayerStateSeconds, platforms);
            return PlayerHealth.MaxHealth - player.Health;
        }

        Assert.True(FallDamage(chunks, 14f, 1f, 2f, mobs) > 0, "the fall was too short to hurt on stone");
        Assert.Equal(0, FallDamage(chunks, top + 13f, top, 8f, mobs));
    }

    [Fact]
    public void TheWildlifeSpawnerRaisesThemOverAnIslandOnlyAroundAPlayerInTheSkyBand()
    {
        var zone = SkyZoneFinder.Center(_ => true);
        const int islandTop = WorldGenerationConfig.SkyIslandBottomY + 36;
        var chunks = IslandSlab(zone, islandTop);
        var drops = new DropManager();

        SkyJellyfish[] RaisedAround(Vector3 eye)
        {
            var manager = NewManager();
            IMobTarget[] targets = [new StubTarget(eye) { IsFlying = true }];
            for (var i = 0; i < 1200; i++) manager.Update(0.25f, chunks, drops, targets);
            return manager.Mobs.OfType<SkyJellyfish>().ToArray();
        }

        var onIsland = new Vector3(zone.X + 0.5f, islandTop + 1 + Camera.EyeHeight, zone.Y + 0.5f);
        var raised = RaisedAround(onIsland);
        Assert.NotEmpty(raised);
        Assert.True(raised.Length <= WildlifeConfig.SkyJellyMaxNearby, $"{raised.Length} jellyfish crowd one island");
        Assert.All(raised, jelly => Assert.True(jelly.Home.Y - jelly.BodyHalfHeight > islandTop + 1,
            "a jellyfish was raised inside the island"));

        // Far below the band, over the same columns, the sky's turn never comes
        Assert.Empty(RaisedAround(onIsland with { Y = WorldGenerationConfig.SkyIslandBottomY - 60f }));
    }

    // A flat stone slab whose top is `floor`, filling the one chunk layer that holds it over 9x9 chunks around
    // `center`, with a chunk layer of air loaded above it; nothing else is loaded
    private static ChunkManager IslandSlab(Vector2 center, int floor)
    {
        var cy = floor >> Chunk.SizeShift;
        var chunks = new ChunkManager(null!);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var ccx = VoxelCoords.WorldToChunk(MathUtils.FloorToInt(center.X));
        var ccz = VoxelCoords.WorldToChunk(MathUtils.FloorToInt(center.Y));
        for (var cx = ccx - 4; cx <= ccx + 4; cx++)
        for (var cz = ccz - 4; cz <= ccz + 4; cz++)
        for (var layer = cy; layer <= cy + 1; layer++)
        {
            var pos = new Vector3(cx, layer, cz);
            var chunk = new Chunk(null!, pos, generateBlockData: false) { IsBlockDataReady = true };
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, y, z, layer * Chunk.Size + y <= floor ? stone : BlockType.Air, 0);
            chunks.Chunks[pos] = chunk;
        }
        return chunks;
    }
}
