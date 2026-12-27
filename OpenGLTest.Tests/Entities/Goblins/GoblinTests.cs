using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities.Goblins;

/// <summary>The goblin's own AI and physics, driven headless.</summary>
public sealed class GoblinTests
{
    public GoblinTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static EntityType Type => EntityRegistry.Require("goblin");

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // Body center of a goblin standing on the y = 0 floor.
    private static Vector3 GroundBody(float x, float z) => new(x, 1f + Goblin.Height * 0.5f, z);

    // A camera whose eye stands on the y = 0 floor at (x, z).
    private static Camera PlayerAt(float x, float z, float eyeY = 1f + Camera.EyeHeight)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(x, eyeY, z), yaw: 0f, pitch: 0f);
        return camera;
    }

    [Fact]
    public void ThrowReleasesOnceAndSpendsOneStone()
    {
        var chunks = StoneFloor();
        const int startAmmo = 5;
        var goblin = new Goblin(Type, GroundBody(2.5f, 8.5f), startAmmo);
        var band = (MobConfig.GoblinThrowMinRange + MobConfig.GoblinThrowMaxRange) * 0.5f;
        var player = PlayerAt(2.5f + band, 8.5f);

        var starts = 0;
        var releases = 0;
        var releasesThisThrow = 0;
        var wasThrowing = false;
        for (var i = 0; i < (int)(20f / Dt) && releases < 3; i++)
        {
            goblin.Update(Dt, chunks, player);
            var throwing = goblin.Animation.IsPlaying(Goblin.ThrowClip);
            if (throwing && !wasThrowing)
            {
                starts++;
                releasesThisThrow = 0;
            }
            wasThrowing = throwing;

            var ammoBefore = goblin.Ammo;
            if (!goblin.TryTakeThrowRelease(out _, out _)) continue;

            releases++;
            releasesThisThrow++;
            Assert.True(throwing, "the stone left the hand after the throw clip had ended");
            Assert.Equal(1, releasesThisThrow);
            Assert.Equal(ammoBefore - 1, goblin.Ammo);
        }

        Assert.Equal(3, releases);
        Assert.Equal(releases, starts);
        Assert.Equal(startAmmo - releases, goblin.Ammo);
    }
}
