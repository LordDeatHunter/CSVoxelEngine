using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using VoxelEngine.Tests.Entities.Crawlers;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The jungle's animals, driven headless.</summary>
public sealed class JungleWildlifeTests
{
    public JungleWildlifeTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static StubTarget PlayerAt(float x, float z) =>
        new(StubTarget.EyeAt(new Vector3(x, 1f, z))) { Effects = new StatusEffectSet() };

    private static WildlifeManager NewManager() =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static T Standing<T>(WildlifeManager manager, string name, float x, float z) where T : Animal =>
        Assert.IsType<T>(manager.Spawn(name, new Vector3(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z), spawnIn: false));

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, System.Func<bool> done)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            if (done()) return true;
        }
        return false;
    }

    [Fact]
    public void ACentipedesStanceOnAWallSurvivesTheWire()
    {
        var chunks = SpiderTests.Cliff();
        var manager = NewManager();
        var centipede = Standing<Centipede>(manager, Centipede.EntityName, 5.5f, 8.5f);
        // At the edge, in the centipede's sight
        var player = PlayerAt(SpiderTests.PlateauX + 0.5f, 8.5f);
        player.Eye = StubTarget.EyeAt(new Vector3(SpiderTests.PlateauX + 0.5f, SpiderTests.PlateauTop + 1f, 8.5f));
        Assert.True(RunUntil(manager, chunks, [player], 20f, () => MathF.Abs(centipede.SurfaceNormal.Y) < 0.5f),
            "the centipede never took to the cliff face");

        var mirror = new Centipede(centipede.Type, centipede.Position, spawnIn: false);
        mirror.NetworkSetState(centipede.Position, centipede.Facing, centipede.Health, centipede.Velocity);
        mirror.MirrorPosture(centipede.Posture);
        mirror.AnimateMirror(Dt);

        Assert.Equal(centipede.SurfaceNormal, mirror.SurfaceNormal);
        Assert.Equal(centipede.Spine.UpAt(0), mirror.Spine.UpAt(0));
        Assert.True(Vector3.Distance(mirror.Spine[1], mirror.Spine[0] - Vector3.UnitY * CentipedeRig.For(mirror.Type).Links[1]) < 1e-3f,
            "the mirror's body does not lie down the wall behind its head");
    }
}