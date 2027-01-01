using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The sky jellyfish, driven headless.</summary>
public sealed class SkyJellyfishTests
{
    public SkyJellyfishTests() => TestContent.EnsureLoaded();

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static SkyJellyfish Spawned(WildlifeManager manager, Vector3 center) =>
        (SkyJellyfish)manager.Spawn(SkyJellyfish.EntityName, center, spawnIn: false)!;

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    private static Vector3 EyeAtFeet(float x, float feet, float z) => new(x, feet + Camera.EyeHeight, z);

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
}
