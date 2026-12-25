using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Tests.Support;

/// <summary>A mob that stands where it was put, for rules that only ask whether one lives and where.</summary>
internal sealed class StillMob(Vector3 position) : Mob(EntityRegistry.Require("slime"), position)
{
    public override float BodyHalfExtent => 0.5f;
    public override float BodyHalfHeight => 0.5f;
    public override float HeadAboveCenter => 0.5f;
    public override Vector3 Velocity => Vector3.Zero;
    public override void Shove(Vector3 direction, float speed) { }
    protected override void SetVelocity(Vector3 velocity) { }
}
