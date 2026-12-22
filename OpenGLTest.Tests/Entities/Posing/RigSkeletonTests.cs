using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities.Posing;

/// <summary>
/// The one-pass pose the renderer draws every mob from: it is the part-by-part composition exactly, and the reach a mob
/// is culled by before it is posed holds every corner of the rig whatever it plays, or a mob would vanish at the edge of
/// the screen.
/// </summary>
public sealed class RigSkeletonTests
{
    private const float Slack = 1e-3f;

    public RigSkeletonTests() => TestContent.EnsureLoaded();

    private static IEnumerable<EntityType> Rigged => EntityRegistry.ByName.Values.Where(t => t.Model.Animations.Count > 0);

    // The farthest any corner of the posed rig is from a point
    private static float Farthest(RigSkeleton skeleton, ReadOnlySpan<Matrix4x4> parts, Vector3 from, in Matrix4x4 effect)
    {
        var farthest = 0f;
        for (var i = 0; i < parts.Length; i++)
            foreach (var cube in skeleton.Rig.Parts[skeleton.Names[i]].Cubes)
            {
                var corners = cube.Polygons?.SelectMany(f => f.Positions).Select(p => p + cube.Offset)
                              ?? Enumerable.Range(0, 8).Select(c => new Vector3((c & 1) == 0 ? cube.Min.X : cube.Max.X,
                                  (c & 2) == 0 ? cube.Min.Y : cube.Max.Y, (c & 4) == 0 ? cube.Min.Z : cube.Max.Z));
                foreach (var corner in corners)
                    farthest = MathF.Max(farthest, Vector3.Distance(from, Vector3.Transform(corner, parts[i] * effect)));
            }

        return farthest;
    }

    [Fact]
    public void AWholePoseIsEveryPartsOwnMatrixAndStaysWithinTheRigsReach()
    {
        var rng = new Random(9);
        foreach (var type in Rigged)
        {
            var skeleton = new RigSkeleton(PlayerRig.FromBbmodel(type.Model));
            var clips = type.Model.Animations;
            var reach = skeleton.Reach(clips, _ => 0f);
            var animator = new EntityAnimator(clips);
            var parts = new Matrix4x4[skeleton.Names.Length];
            for (var step = 0; step < 60; step++)
            {
                if (rng.Next(4) == 0) animator.Play(clips[rng.Next(clips.Count)].Name);
                if (rng.Next(6) == 0) animator.PlayOverlay(clips[rng.Next(clips.Count)].Name);
                if (rng.Next(6) == 0) animator.SetGait(clips[rng.Next(clips.Count)].Name, clips[rng.Next(clips.Count)].Name, 2f);
                animator.Update(rng.NextSingle() * 0.2f, rng.NextSingle() * 4f);

                var feet = new Vector3(rng.Next(-50, 50), rng.Next(-50, 50), 7.25f);
                var yaw = rng.NextSingle() * 6f;
                skeleton.Pose(animator, Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(feet), parts);
                for (var i = 0; i < parts.Length; i++)
                    Assert.Equal(animator.GetPartMatrix(skeleton.Names[i], skeleton.Rig, feet, yaw), parts[i]);

                Assert.True(Farthest(skeleton, parts, feet, Matrix4x4.Identity) <= reach + Slack, $"{type.Name} reaches past its bound");
            }
        }
    }

    [Fact]
    public void ALivingMobNeverDrawsOutsideTheBallItIsCulledBy()
    {
        var at = new Vector3(3.5f, 20f, -8.5f);
        var mobs = WildlifeSpecies.Names.Select(RiggedMob (name) => WildlifeSpecies.Create(EntityRegistry.Require(name), at, spawnIn: true)!)
            .Append(new Goblin(EntityRegistry.Require("goblin"), at, ammo: 3, spawnIn: true))
            .Append(new Spider(EntityRegistry.Require(Spider.EntityName), at, tier: 0, SpiderKind.Regular, spawnIn: true))
            .Append(new Scorpion(EntityRegistry.Require(Scorpion.EntityName), at, tier: 0, spawnIn: true)).ToList();
        mobs.Add(new Goblin(EntityRegistry.Require("goblin"), at, ammo: 3, spawnIn: true));
        mobs[^1].MakeChampion(ChampionTrait.None);

        var rng = new Random(4);
        foreach (var mob in mobs)
        {
            var skeleton = new RigSkeleton(PlayerRig.FromBbmodel(mob.Type.Model));
            var clips = mob.Type.Model.Animations;
            var reach = skeleton.Reach(clips, _ => 0f);
            var parts = new Matrix4x4[skeleton.Names.Length];
            for (var frame = 0; frame < 150; frame++)
            {
                if (rng.Next(20) == 0) mob.Animation.Play(clips[rng.Next(clips.Count)].Name);
                if (rng.Next(20) == 0) (mob as SkyJellyfish)?.LandedOn(WildlifeConfig.SkyJellyBounceFullSpeed);
                if (frame == 90) mob.TakeDamage(1);
                if (frame == 110) mob.TakeDamage(mob.MaxHealth);
                mob.AnimateMirror(1f / 60f);
                mob.AnimateCosmetics(1f / 60f, null);

                mob.PoseParts(skeleton, parts);
                var radius = mob.DrawRadius(reach) + Slack;
                Assert.True(Farthest(skeleton, parts, mob.Position, Matrix4x4.Identity) <= radius, $"{mob.Type.Name} casts outside it");
                Assert.True(Farthest(skeleton, parts, mob.Position, mob.BodyEffect(mob.Feet)) <= radius,
                    $"{mob.Type.Name} draws outside it");
            }
        }
    }
}
