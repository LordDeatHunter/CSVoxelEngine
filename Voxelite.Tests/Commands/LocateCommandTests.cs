using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Commands;
using VoxelEngine.Commands.Definitions;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.Hud;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Commands;

/// <summary>
/// The <c>/locate tower</c> answer (<see cref="LocateCommand.Tower"/>): the coordinates it shows are the linked span
/// and name the tower the locator finds, the link is a <c>/tp</c> that, run, stands the player on the landing beside
/// it, a conquered tower is skipped, <c>/locate pyramid</c> names the nearest pyramid's entrance (none in a world that
/// raises no pyramids), and a suggested teleport runs back to its feet under any culture.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LocateCommandTests
{
    private readonly RecordingCommandHost _host = new();

    public LocateCommandTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void ALocateReplyLinksTheCoordinatesItShowsToATeleportOntoTheLanding()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var location),
            "no tower within the locate rings of the origin");

        var (text, link) = LocateCommand.Tower(new Vector3(0.5f, 80f, 0.5f), null);

        Assert.NotNull(link);
        Assert.True(link!.Value.FitsIn(text));
        var shown = text.Substring(link.Value.Start, link.Value.Length);
        var numbers = Regex.Matches(shown, @"-?\d+").Select(m => int.Parse(m.Value)).ToArray();
        Assert.Equal([location.X, location.Y, location.Z], numbers);

        var player = _host.Add("Self", new Vector3(0.5f, 80f, 0.5f));
        GameCommands.Create().Execute(link.Value.Command, _host.SourceFor(player));
        Assert.Equal(location.LandX, (int)MathF.Floor(player.Feet.X));
        Assert.Equal(location.LandZ, (int)MathF.Floor(player.Feet.Z));
        Assert.InRange(MathF.Abs(player.Feet.Y - location.LandFeetY), 0f, 0.01f);
    }

    /// <summary>Worldgen everywhere, except the chunk columns <paramref name="supplied"/> names, which an imported map
    /// would hold.</summary>
    private sealed class MapCovering(Func<int, int, bool> supplied) : IWorldSource
    {
        public ColumnData GetColumn(int chunkX, int chunkZ) => GeneratedWorldSource.Instance.GetColumn(chunkX, chunkZ);
        public bool Supplies(int chunkX, int chunkZ) => supplied(chunkX, chunkZ);
        public void Fill(Chunk chunk) => GeneratedWorldSource.Instance.Fill(chunk);
        public bool IsReady(int chunkX, int chunkZ) => true;
        public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain) =>
            GeneratedWorldSource.Instance.TryGet(chunkX, chunkZ, out terrain);
    }

    [Fact]
    public void ALocateSkipsATowerAnImportedMapCovers()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var nearest));
        // A map over the nearest tower's center column: the answer is another tower, none of whose footprint it covers
        var (mapX, mapZ) = (nearest.X >> Chunk.SizeShift, nearest.Z >> Chunk.SizeShift);
        var map = new MapCovering((cx, cz) => cx == mapX && cz == mapZ);
        var (text, link) = LocateCommand.Tower(new Vector3(0.5f, 80f, 0.5f), null, map);
        Assert.NotNull(link);
        var shown = text.Substring(link!.Value.Start, link.Value.Length);
        var numbers = Regex.Matches(shown, @"-?\d+").Select(m => int.Parse(m.Value)).ToArray();
        Assert.False(numbers[0] == nearest.X && numbers[2] == nearest.Z, "the covered tower was still located");
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var other, source: map));
        Assert.Equal([other.X, other.Y, other.Z], numbers);
    }

    [Fact]
    public void ALocateSkipsATowerWhoseKingHasFallen()
    {
        Assert.True(StructureLocator.TryFindTower(0, 0, WorldGenerationConfig.TowerLocateRings, out var nearest));
        var towers = new TowerManager(null, (_, _) => null);
        var record = towers.Track(TowerRecord.Build((0, 0), nearest.X, nearest.Z, 9,
            [(nearest.Y, nearest.Y + 8, new[] { (nearest.X, nearest.Y, nearest.Z) }, new[] { (nearest.X, nearest.Y + 2, nearest.Z) })],
            hasSite: false));
        record.AltarState = TowerAltarState.Defeated;

        var (text, _) = LocateCommand.Tower(new Vector3(0.5f, 80f, 0.5f), towers);

        Assert.DoesNotContain($"[{nearest.X}, {nearest.Y}, {nearest.Z}]", text);
    }

    // The numbers a locate reply shows in its linked span
    private static int[] Shown(string text, ChatLink? link)
    {
        Assert.NotNull(link);
        Assert.True(link!.Value.FitsIn(text));
        var shown = text.Substring(link.Value.Start, link.Value.Length);
        return Regex.Matches(shown, @"-?\d+").Select(m => int.Parse(m.Value)).ToArray();
    }

    [Fact]
    public void ALocatePyramidNamesTheNearestPyramidsEntranceAndSkipsOneAnImportedMapCovers()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            // Every pyramid in range, judged cell by cell: the nearest center wins
            var home = PyramidPlacement.CellOf(0);
            PyramidSite? nearest = null;
            for (var cx = home - PyramidConfig.LocateRings; cx <= home + PyramidConfig.LocateRings; cx++)
            for (var cz = home - PyramidConfig.LocateRings; cz <= home + PyramidConfig.LocateRings; cz++)
            {
                if (!PyramidPlacement.TryGetSite(cx, cz, out var site)) continue;
                if (nearest == null || Far(site) < Far(nearest)) nearest = site;
            }
            Assert.NotNull(nearest);

            var feet = new Vector3(0.5f, 80f, 0.5f);
            var numbers = Shown(LocateCommand.Pyramid(feet).Text, LocateCommand.Pyramid(feet).Link);
            Assert.Equal([nearest!.EntranceMouth.X, nearest.BaseY, nearest.EntranceMouth.Z], numbers);

            // A map over a corner of its reach: the answer is another pyramid
            var map = new MapCovering((cx, cz) => cx == nearest.MinX >> Chunk.SizeShift && cz == nearest.MinZ >> Chunk.SizeShift);
            var (text, link) = LocateCommand.Pyramid(feet, map);
            if (link == null) return;
            var other = Shown(text, link);
            Assert.False(other[0] == nearest.EntranceMouth.X && other[2] == nearest.EntranceMouth.Z,
                "the covered pyramid was still located");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        static double Far(PyramidSite s) => (double)s.CenterX * s.CenterX + (double)s.CenterZ * s.CenterZ;
    }

    [Fact]
    public void ALocateLostGardenNamesTheMouthOfTheOneAMapWouldMarkAndSkipsOneAnImportedMapCovers()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var feet = new Vector3(0.5f, 80f, 0.5f);
            Assert.True(GardenPlacement.TryFindNearest(0, 0, GardenConfig.LocateRings, out var nearest));
            var (text, link) = LocateCommand.Garden(feet);
            var numbers = Shown(text, link);
            Assert.Equal((nearest.Mouth.X, nearest.Mouth.Z), (numbers[0], numbers[2]));
            Assert.True(PlaceMarking.TryFindNearest(MapPlace.LostGarden, feet.X, feet.Z, (_, _) => false, null, out var marked));
            Assert.Equal((marked.X, marked.Z), (numbers[0], numbers[2]));

            var map = new MapCovering((cx, cz) => cx == nearest.MinX >> Chunk.SizeShift && cz == nearest.MinZ >> Chunk.SizeShift);
            (text, link) = LocateCommand.Garden(feet, map);
            if (link == null) return;
            var other = Shown(text, link);
            Assert.NotEqual((nearest.Mouth.X, nearest.Mouth.Z), (other[0], other[2]));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ALocateSkyHomeAndHamletLinkToAWalkableSpotAndSkipOneAnImportedMapCovers()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        try
        {
            var feet = new Vector3(0.5f, 80f, 0.5f);
            foreach (var (kind, rings, ask) in new (SkyHomeSiteKind, int, Func<IWorldSource?, (string Text, ChatLink? Link)>)[]
                     {
                         (SkyHomeSiteKind.Home, SkyHomeConfig.HomeLocateRings, map => LocateCommand.SkyHome(feet, map)),
                         (SkyHomeSiteKind.Hamlet, SkyHomeConfig.HamletLocateRings, map => LocateCommand.SkyHamlet(feet, map))
                     })
            {
                Assert.True(SkyHomes.TryFindNearest(kind, 0, 0, rings, out var nearest));
                var (text, link) = ask(null);
                var numbers = Shown(text, link);
                Assert.Equal((nearest.X, nearest.Z), (numbers[0], numbers[2]));

                var player = _host.Add($"Self{kind}", feet);
                GameCommands.Create().Execute(link!.Value.Command, _host.SourceFor(player));
                var stood = ((int)MathF.Floor(player.Feet.X), (int)MathF.Floor(player.Feet.Y), (int)MathF.Floor(player.Feet.Z));
                Assert.True(SkyHomes.CellAt(stood.Item1, stood.Item2, stood.Item3) <= 0, "the teleport ends inside a building");

                var map = new MapCovering((cx, cz) => cx == nearest.MinX >> Chunk.SizeShift && cz == nearest.MinZ >> Chunk.SizeShift);
                (text, link) = ask(map);
                if (link == null) continue;
                var other = Shown(text, link);
                Assert.NotEqual((nearest.X, nearest.Z), (other[0], other[2]));
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void ALocateOfEachStrangeSkyIslandLinksToGroundWithRoomAndSkipsOneAnImportedMapCovers()
    {
        var feet = new Vector3(0.5f, 500f, 0.5f);
        foreach (var ask in new Func<IWorldSource?, (string Text, ChatLink? Link)>[]
                 {
                     map => LocateCommand.HollowIsland(feet, map), map => LocateCommand.HangingGrove(feet, map), map => LocateCommand.SkyWaterfall(feet, map),
                     map => LocateCommand.HangingPlatform(feet, map), map => LocateCommand.WaystoneTerrace(feet, map)
                 })
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            try
            {
                var (text, link) = ask(null);
                var at = Shown(text, link);
                Assert.True(BlockType.IsSolid(Generated(at[0], at[1] - 1, at[2])), $"nothing underfoot: {text}");
                Assert.False(BlockType.IsSolid(Generated(at[0], at[1], at[2])) || BlockType.IsSolid(Generated(at[0], at[1] + 1, at[2])), $"no room: {text}");

                var (otherText, other) = ask(new MapCovering((cx, cz) => cx == at[0] >> Chunk.SizeShift && cz == at[2] >> Chunk.SizeShift));
                Assert.NotEqual(at, Shown(otherText, other));
            }
            finally
            {
                WorldSeed.Apply(WorldSeed.Default);
            }

            Assert.Null(ask(null).Link);
        }

        static ushort Generated(int x, int y, int z) =>
            new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift), generateBlockData: true)
                .GetLocalBlock(x & (Chunk.Size - 1), y & (Chunk.Size - 1), z & (Chunk.Size - 1));
    }

    [Fact]
    public void AWorldWithoutPyramidsSaysSoInsteadOfLocatingOne()
    {
        var (text, link) = LocateCommand.Pyramid(new Vector3(0.5f, 80f, 0.5f));
        Assert.Null(link);
        Assert.Equal(MapPlaces.RefusalText(MapPlace.Pyramid), text);
    }

    [Fact]
    public void ASuggestedTeleportRunsBackToItsFeetUnderAnyCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            // A culture whose decimal separator is a comma must not leak into the command
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var commands = GameCommands.Create();
            var player = _host.Add("Self");
            Vector3[] spots = [new(2875.5f, 12.62f, -1410.5f), new(-0.25f, 300f, 7.75f), new(0.5f, -401.38f, -9999.5f)];
            foreach (var feet in spots)
            {
                commands.Execute(TeleportCommand.LineTo(feet), _host.SourceFor(player, CommandPermission.Operator));
                Assert.InRange(Vector3.Distance(player.Feet, feet), 0f, 0.01f);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
