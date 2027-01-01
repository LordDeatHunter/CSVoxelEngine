using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Tests.Support;

/// <summary>A mob of any <paramref name="kind"/> that stands where it was put, for rules that only ask what its data says,
/// whether it lives and where.</summary>
internal sealed class StillMob(Vector3 position, string kind = "slime") : Mob(EntityRegistry.Require(kind), position)
{
    public override float BodyHalfExtent => 0.5f;
    public override float BodyHalfHeight => 0.5f;
    public override float HeadAboveCenter => 0.5f;
    public override Vector3 Velocity => Vector3.Zero;
    public override void Shove(Vector3 direction, float speed) { }
    protected override void SetVelocity(Vector3 velocity) { }
}
