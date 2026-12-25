using System;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>
/// The uneven surface inside a garden (<see cref="GardenRelief"/>) over made-up sites of every facing: where a puzzle or a
/// boss needs level ground there is none of it, it never closes a doorway or covers furniture, and a spot it calls fit to
/// stand on has turf under it and room over it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenReliefTests
{
    private const int Sites = 8;
    private const int BodyRows = 2;

    private static void ForSpaces(Action<GardenSite, GardenSpace> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(Sites))
        foreach (var space in site.Layout.Spaces) test(site, space);
    });

    private static bool IsOpen(GardenSite site, GardenSpace space, int u, int y, int v) =>
        GardenRelief.CellAt(site, space, u, y, v) == StructureCell.None;

    [Fact]
    public void Puzzle_rooms_and_the_boss_hall_keep_a_level_open_floor() => ForSpaces((site, space) =>
    {
        if (space.Purpose != GardenRoomPurpose.Puzzle && space.Kind != GardenSpaceKind.BossHall) return;
        var area = space.FreeArea;
        for (var u = area.U0; u <= area.U1; u++)
        for (var v = area.V0; v <= area.V1; v++)
        for (var h = 1; h <= GardenConfig.GateRows; h++)
            Assert.True(IsOpen(site, space, u, space.FloorY + h, v), $"relief on the floor of {space.Kind} {space.Index}");
    });

    [Fact]
    public void Doorways_and_furniture_stay_free_of_it() => ForSpaces((site, space) =>
    {
        var box = space.Box;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
        for (var h = 1; h <= GardenConfig.GateRows; h++)
        {
            var y = space.FloorY + h;
            if (GardenDressing.IsDoorLane(site.Layout, space, u, v, margin: 0) || site.Furniture.TryGetCell(u, y, v, out _)
                || site.Statues.TryCell(u, y, v, out _))
                Assert.True(IsOpen(site, space, u, y, v), $"relief in the way at ({u}, {y}, {v}) of {space.Kind} {space.Index}");
        }
    });

    [Fact]
    public void Where_it_lets_a_body_be_set_down_there_is_turf_to_stand_on_and_room() => ForSpaces((site, space) =>
    {
        if (space.Kind == GardenSpaceKind.Stair) return;
        var area = space.FreeArea;
        for (var u = area.U0; u <= area.U1; u++)
        for (var v = area.V0; v <= area.V1; v++)
        {
            var rise = GardenRelief.RiseAt(site, space, u, v);
            if (rise < 0) continue;
            if (rise > 0)
                Assert.Equal(GardenPalette.Turf, StructureCell.BlockOf(GardenRelief.CellAt(site, space, u, space.FloorY + rise, v)));
            for (var h = 1; h <= BodyRows; h++) Assert.True(IsOpen(site, space, u, space.FloorY + rise + h, v));
        }
    });
}
