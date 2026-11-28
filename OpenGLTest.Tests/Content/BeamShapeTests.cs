using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// A timber beam grows a stub toward every neighbor beam that points at it (<see cref="BeamShape"/>), so a post with
/// a beam running into its side is a T and one with four of them a +; a beam never stubs along its own axis, toward
/// a beam running past it, or toward anything that is not a beam.
/// </summary>
public sealed class BeamShapeTests
{
    private const byte Upright = Placement.UprightHollow;
    private const byte AlongZ = 0;
    private const byte AlongX = 2;

    private readonly ushort _beam;
    private readonly ushort _stone;

    public BeamShapeTests()
    {
        TestContent.EnsureLoaded();
        _beam = ContentRegistry.RequireBlock("oak_support_beam").Id;
        _stone = ContentRegistry.RequireBlock("stone").Id;
    }

    private int Mask(byte own, params (int Dir, ushort Id, byte State)[] neighbors)
    {
        var ids = new ushort[BeamShape.Directions];
        var states = new byte[BeamShape.Directions];
        foreach (var (dir, id, state) in neighbors)
        {
            ids[dir] = id;
            states[dir] = state;
        }
        return BeamShape.ConnectionMask(own, ids, states);
    }

    [Fact]
    public void ABeamRunningIntoAPostsSideJoinsItInATAndAPlus()
    {
        // North is -Z (0), south +Z (1), west -X (2), east +X (3): beams along X to the west and east, along Z north and south
        Assert.Equal(1 << 3, Mask(Upright, (3, _beam, AlongX)));
        Assert.Equal(0b001111, Mask(Upright, (0, _beam, AlongZ), (1, _beam, AlongZ), (2, _beam, AlongX), (3, _beam, AlongX)));
    }

    [Fact]
    public void ABeamOnlyJoinsWhatPointsAtItAndNeverItsOwnAxis()
    {
        // A beam running past the side (its axis across the direction), a stone and an air cell give no stub
        Assert.Equal(0, Mask(Upright, (3, _beam, AlongZ), (2, _stone, 0), (0, 0, 0)));
        // A post over a post, and a beam in line with another, are flush already: no stub along the beam's axis
        Assert.Equal(0, Mask(Upright, (4, _beam, Upright), (5, _beam, Upright)));
        Assert.Equal(0, Mask(AlongX, (2, _beam, AlongX), (3, _beam, AlongX)));
        // A horizontal beam over a post grows a stub down toward it: the post points at the beam's cell
        Assert.Equal(1 << 5, Mask(AlongX, (5, _beam, Upright)));
    }

    [Fact]
    public void TheBoxesAreTheBodyPlusOneStubPerConnection()
    {
        var lone = BeamShape.Boxes(1, 0);
        var tee = BeamShape.Boxes(1, 1 << 3);
        Assert.Single(lone);
        Assert.Equal(2, tee.Length);
        // The stub starts where the body ends and reaches the cell edge
        Assert.Equal(BeamShape.Far, tee[1].Min.X);
        Assert.Equal(1f, tee[1].Max.X);
    }
}
