using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Entities.Ents;

/// <summary>The forest ent's rules, fought headless (<see cref="EntFightRig"/>).</summary>
public sealed class EntFightTests
{
    [Fact]
    public void OnceEverybodyLeftItIsTheSameTreeInTheSamePlaceWholeAndCanBeWokenAgain()
    {
        var far = EntFightRig.FighterAt(14f, 4f);
        var rig = new EntFightRig(10, far);
        var (at, facing) = (rig.Ent.Position, rig.Ent.Facing);
        rig.Wake();
        Assert.True(rig.RunUntil(() => Vector3.Distance(rig.Ent.Position, at) > 4f, 60f), "it never followed anybody");
        rig.Strike(rig.Ent.MaxHealth * 3 / 4, rig.Ent.Position);
        Assert.True(rig.RunUntil(() => rig.Ent.Raging, 10f));

        rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => rig.Ent.Dormant, ForestEntConfig.ResetSeconds + ForestEntConfig.ReturnSeconds + 20f));
        Assert.Equal(at, rig.Ent.Position);
        Assert.Equal(facing, rig.Ent.Facing);
        Assert.Equal(rig.Ent.MaxHealth, rig.Ent.Health);
        Assert.False(rig.Ent.Raging);
        Assert.Empty(rig.Ent.Marks);

        rig.Fighters.Add(far);
        rig.Wake();
    }
}
