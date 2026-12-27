using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife.Sky;

/// <summary>
/// The sky's animals go where their nose points: over a flight with turns, a scare and an island in the way, and over a
/// chase on the ground, the way the body really moves stays along its facing, where it is simulated and on a client's
/// mirror fed ten snapshots a second.
/// </summary>
public sealed class NoseFirstTests
{
    public NoseFirstTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private const int FramesPerSnapshot = 6;

    /// <summary>The angle in degrees between where a body moved over a stretch of frames and where it points.</summary>
    private sealed class Slip(Mob mob, float minSpeed, int frames)
    {
        private int _frame;

        private readonly Queue<Vector3> _trail = new();
        private readonly Queue<Vector3> _noses = new();

        public float Worst { get; private set; }
        public int Judged { get; private set; }
        public string Report { get; private set; } = "";

        public void Watch()
        {
            _frame++;
            _trail.Enqueue(mob.Position);
            _noses.Enqueue(mob.FacingDirection);
            if (_trail.Count <= frames) return;
            var moved = mob.Position - _trail.Dequeue();
            _noses.Dequeue();
            moved.Y = 0f;
            if (moved.Length() < minSpeed * frames * Dt) return;
            // Against the nose over the same stretch, so a turn is not held against it
            var nose = Vector3.Normalize(_noses.Aggregate(Vector3.Zero, (a, b) => a + b));
            Judged++;
            var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(moved), nose), -1f, 1f)) * 180f / MathF.PI;
            if (angle <= Worst) return;
            Worst = angle;
            Report = $"{angle:F1} degrees off its nose in frame {_frame} at {mob.Position}, velocity {mob.Velocity}";
        }
    }

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static void Mirror(Mob server, Mob mirror) =>
        mirror.NetworkSetState(server.Position, server.Facing, server.Health, server.Velocity);

    [Fact]
    public void AMantaNeverSlidesNeitherCirclingNorScaredNorRoundAnIsland()
    {
        // A tall rock stands on its circle
        var isle = new SkyIsle();
        for (var x = -4; x <= 4; x++)
        for (var z = 18; z <= 26; z++)
        for (var y = 0; y < 60; y++)
            isle.Set(x, y, z, SkyIsle.Turf);
        var manager = NewManager();
        var drops = new DropManager();
        var circle = new MantaCircle(new Vector3(0f, 30f, 0f), 22f);
        var manta = (SkyManta)manager.Spawn(SkyManta.EntityName, circle.At(-1f), spawnIn: false)!;
        manta.Join(circle);
        var mirror = new SkyManta(EntityRegistry.Require(SkyManta.EntityName), manta.Position, spawnIn: false);
        var hunter = new StubTarget(new Vector3(-20f, 30f, -20f));
        var flown = new Slip(manta, 1f, 6);
        var shown = new Slip(mirror, 1f, 12);
        var turnedMost = 0f;
        var facing = manta.Facing;

        for (var frame = 0; frame < 60 * 60; frame++)
        {
            if (frame is 60 * 25 or 60 * 45)
            {
                // Struck from right in front, and thrown: it has to come all the way round
                hunter.Eye = manta.Position + manta.FacingDirection * 5f;
                manta.TakeDamage(1);
                manta.Shove(Vector3.Cross(manta.FacingDirection, Vector3.UnitY), 9f);
            }
            manager.Update(Dt, isle.Chunks, drops, [hunter]);
            flown.Watch();
            if (frame % FramesPerSnapshot == 0) Mirror(manta, mirror);
            mirror.AnimateMirror(Dt);
            if (frame > 60) shown.Watch();
            turnedMost = MathF.Max(turnedMost, MathF.Abs(MathF.IEEERemainder(manta.Facing - facing, MathF.Tau)) / Dt);
            facing = manta.Facing;
        }

        Assert.True(flown.Judged > 60 * 45, "it hardly flew");
        Assert.True(flown.Worst < 5f, $"it slid {flown.Report}");
        Assert.True(shown.Worst < 12f, $"its mirror slid {shown.Report}");
        Assert.True(turnedMost <= SkyMantaConfig.MaxTurnRate * 1.05f, $"it turned at {turnedMost} radians a second");
    }

    [Theory]
    [InlineData(CloudSheep.EntityName)]
    [InlineData(ShrineFox.EntityName)]
    public void OnTheGroundTheyRunAlongTheirNoseThroughEveryTurnAndBound(string name)
    {
        var isle = new SkyIsle().Lay(-40, -40, 40, 40);
        var manager = NewManager();
        var drops = new DropManager();
        var walker = manager.Spawn(name, SkyIsle.Standing(0.5f, 2.5f, 1.3f), spawnIn: false)!;
        var visitor = new StubTarget(walker.Position + new Vector3(6f, 0f, 0f));
        var slip = new Slip(walker, 1.5f, 8);

        for (var frame = 0; frame < 60 * 40 && manager.Mobs.Count > 0; frame++)
        {
            switch (walker)
            {
                case CloudSheep sheep when frame % 100 == 0:
                    // A new scare from another side every time, in mid-bound too
                    var angle = frame * 0.024f;
                    sheep.Startle(sheep.Position + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * 4f);
                    break;
                case ShrineFox fox:
                    var to = fox.Position - visitor.Eye;
                    if (to.Length() > 5f) visitor.Eye += Vector3.Normalize(to) * 4.3f * Dt;
                    break;
            }
            manager.Update(Dt, isle.Chunks, drops, [visitor]);
            slip.Watch();
        }

        Assert.True(slip.Judged > 60 * 3, $"it hardly ran: {slip.Judged} frames");
        Assert.True(slip.Worst < 40f, $"it slid {slip.Report}");
    }
}
