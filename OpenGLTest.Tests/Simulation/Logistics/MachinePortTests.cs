using System.Linq;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Logistics;

/// <summary>
/// Container-adjacent item movement (plans/TODO.md P-20): a machine pulls only inputs it has a recipe for from the chests
/// on its pulling sides and pushes what it makes into the chests on its pushing sides; a disabled side moves nothing, and
/// output no chest takes falls out on top. The side roles default hopper-like, forget a cell set back to its defaults and
/// survive a save.
/// </summary>
public sealed class MachinePortTests
{
    public MachinePortTests() => TestContent.EnsureLoaded();

    private const byte AlongX = 2;
    private static readonly (int X, int Y, int Z) Sawmill = (4, 2, 2);
    private static readonly (int X, int Y, int Z) Above = (4, 3, 2);
    private static readonly (int X, int Y, int Z) Beside = (4, 2, 3);
    private const int UpFace = SideRoles.Up;
    private const int SouthFace = 1;

    private sealed class Rig
    {
        public required ChunkManager Chunks;
        public readonly PowerManager Power = new();
        public readonly MachineManager Machines = new();
        public readonly DropManager Drops = new();
        public readonly ChestManager Chests = new();
        public readonly PipeManager Pipes = new();

        // Runs the sawmill with its two cranks kept turning for up to the given seconds, or until done says so
        public void Run(float seconds, System.Func<bool>? done = null)
        {
            for (var t = 0f; t < seconds && !(done?.Invoke() ?? false); t += 0.1f)
            {
                if (t % 1f < 0.1f)
                {
                    Power.Crank(Chunks, (2, 2, 2));
                    Power.Crank(Chunks, (5, 2, 2));
                }
                Power.Update(0.1f, Chunks, authoritative: true);
                Machines.Update(0.1f, Chunks, Power, Drops, Chests, Pipes, (_, _) => false);
            }
        }

        public ChestState Chest((int X, int Y, int Z) cell) => Chests.Open(Chunks, cell.X, cell.Y, cell.Z)!;
    }

    private static Rig SawmillWithChests()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        chunk.SetBlockRaw(2, 2, 2, ContentRegistry.RequireBlock("hand_crank").Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, ContentRegistry.RequireBlock("shaft").Id, AlongX);
        // A sawmill draws two cranks' worth: a second crank on its far end
        chunk.SetBlockRaw(5, 2, 2, ContentRegistry.RequireBlock("hand_crank").Id, AlongX);
        chunk.SetBlockRaw(Sawmill.X, Sawmill.Y, Sawmill.Z, ContentRegistry.RequireBlock("sawmill").Id, AlongX);
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        chunk.SetBlockRaw(Above.X, Above.Y, Above.Z, chest, 0);
        chunk.SetBlockRaw(Beside.X, Beside.Y, Beside.Z, chest, 0);
        return new Rig { Chunks = manager };
    }

    private static ushort Log => ContentRegistry.SawRecipes[0].InputId;

    // Something no sawmill takes
    private static ushort NotSawable => ContentRegistry.RequireItem("flint").Id;

    [Fact]
    public void ASawmillPullsItsInputFromTheChestAboveAndPushesWhatItMakesIntoTheChestBeside()
    {
        var rig = SawmillWithChests();
        var recipe = ContentRegistry.SawRecipes[0];
        ChestTransfer.Place(rig.Chest(Above), NotSawable, 5);
        ChestTransfer.Place(rig.Chest(Above), Log, 2);

        rig.Run(60f, () => rig.Chest(Beside).CountOf(recipe.ResultId) >= 2 * recipe.ResultCount);

        Assert.Equal(0, rig.Chest(Above).CountOf(Log));
        Assert.Equal(5, rig.Chest(Above).CountOf(NotSawable));
        Assert.Equal(2 * recipe.ResultCount, rig.Chest(Beside).CountOf(recipe.ResultId));
        Assert.Empty(rig.Drops.Drops);
    }

    [Fact]
    public void ADisabledSideMovesNothingAndOutputNoChestTakesFallsOutOnTop()
    {
        var rig = SawmillWithChests();
        var recipe = ContentRegistry.SawRecipes[0];
        rig.Machines.Ports.Set(Sawmill, UpFace, SideRole.Disabled);
        rig.Machines.Ports.Set(Sawmill, SouthFace, SideRole.Disabled);
        ChestTransfer.Place(rig.Chest(Above), Log, 2);
        rig.Machines.TryInsert(Sawmill, MachineKind.Saw, Log, 1);

        rig.Run(30f, () => rig.Drops.Drops.Any(d => d.BlockId == recipe.ResultId));

        Assert.Equal(2, rig.Chest(Above).CountOf(Log));
        Assert.Equal(0, rig.Chest(Beside).CountOf(recipe.ResultId));
        Assert.Contains(rig.Drops.Drops, d => d.BlockId == recipe.ResultId && d.Position.Y >= Sawmill.Y + 1);
    }

    [Fact]
    public void SideRolesDefaultLikeAHopperForgetACellSetBackAndSurviveASave()
    {
        var roles = new SideRoles(SideRoles.MachineDefault);
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            Assert.Equal(face == UpFace, roles.Pulls(Sawmill, face));
            Assert.Equal(face != UpFace, roles.Pushes(Sawmill, face));
        }

        roles.Set(Sawmill, SouthFace, SideRole.Both);
        Assert.True(roles.Pulls(Sawmill, SouthFace) && roles.Pushes(Sawmill, SouthFace));
        var restored = new SideRoles(SideRoles.MachineDefault);
        Assert.Equal(0, restored.Restore(roles.Capture()));
        Assert.Equal(SideRole.Both, restored.RoleOf(Sawmill, SouthFace));

        roles.Set(Sawmill, SouthFace, roles.DefaultRole(SouthFace));
        Assert.Empty(roles.Cells);
    }
}
