using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Structures.Dungeons;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dungeons.Readouts;

/// <summary>
/// What the dungeon strip is told (the readers behind <see cref="DungeonReadouts"/>): the floor a player stands on and what
/// is left on it, only what they may know of (no hidden mummy before it rises), nothing outside, and nothing to somebody
/// who comes back to a place that is done, while whoever finished it still sees it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DungeonReadersTests
{
    public DungeonReadersTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ARowNeverHasMoreLeftThanThereAre()
    {
        Assert.False(DungeonRow.WithLeft(DungeonPiece.Chest, 0, 0).IsShown);
        Assert.Equal(0, DungeonRow.WithLeft(DungeonPiece.Chest, 9, 4).Done);
        Assert.True(DungeonRow.WithLeft(DungeonPiece.Chest, -1, 4).IsCleared);
        Assert.InRange(DungeonRow.WithLeft(DungeonPiece.Chest, 5, 100_000).Total, 1, DungeonRow.MaxTotal);
    }

    // ---- the battle tower

    private static TowerRecord Tower() => TowerRecord.Build((900, 900), 100, 200, 14,
    [
        (10, 16, new[] { (104, 11, 204), (96, 11, 196) }, new[] { (100, 14, 206) }),
        (16, 22, new[] { (104, 17, 204) }, new[] { (100, 20, 206) }),
    ], hasSite: false);

    private static Vector3 InTower(int feetY, float away = 0f) => StubTarget.EyeAt(new Vector3(100.5f + away, feetY, 200.5f));

    [Fact]
    public void ATowerTellsOfTheFloorOfItsPlayerAndTheSkeletonsLeftOnIt()
    {
        var record = Tower();
        var ground = Assert.NotNull(TowerReader.Of(record, InTower(11), null));
        Assert.Equal(new DungeonRow(DungeonPiece.Skeleton, 0, record.Floors[0].Piles.Length), ground.Main);
        Assert.Equal(DungeonDoor.Locked, ground.Door);
        var upper = Assert.NotNull(TowerReader.Of(record, InTower(17), null));
        Assert.NotEqual(ground.Place, upper.Place);

        // One that rose is still to be killed
        record.Floors[0].PilesLeft--;
        record.Floors[0].Alive++;
        Assert.Equal(ground, TowerReader.Of(record, InTower(11), null));
        record.Floors[0].Alive--;
        Assert.Equal(1, TowerReader.Of(record, InTower(11), null)!.Value.Main.Done);

        record.Floors[0].DoorOpen = true;
        Assert.Equal(DungeonDoor.Open, TowerReader.Of(record, InTower(11), null)!.Value.Door);
    }

    [Fact]
    public void ATowersRoofTellsOfItsKingAndOutsideThereIsNothing()
    {
        var record = Tower();
        Assert.Equal(DungeonBoss.Sleeping, TowerReader.Of(record, InTower(23), null)!.Value.Boss);
        record.AltarState = TowerAltarState.Awake;
        Assert.Equal(DungeonBoss.Awake, TowerReader.Of(record, InTower(23), null)!.Value.Boss);

        Assert.Null(TowerReader.Of(record, InTower(11, away: record.OuterRadius), null));
        Assert.Null(TowerReader.Of(record, InTower(3), null));
    }

    // ---- a room-set dungeon

    private static DungeonSite HideoutWithBeds()
    {
        var spec = DungeonRegistry.All.Single(s => s.Name == "goblin_hideout");
        return Enumerable.Range(-8, 17).SelectMany(cx => Enumerable.Range(-8, 17).Select(cz => (cx, cz)))
                   .Select(c => DungeonPlacement.SiteOf(spec, c.cx, c.cz))
                   .FirstOrDefault(s => s != null && SleeperCells.Of(s).Count >= 3)
               ?? throw new Xunit.Sdk.XunitException("no hideout with beds near the origin");
    }

    [Fact]
    public void AHideoutCountsItsSleepersUntilTheirBedsAreVacated() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = HideoutWithBeds();
        var beds = SleeperCells.Of(site);
        var chunks = new ChunkManager(null!);
        var reader = new RoomDungeonReader(new DungeonCells(chunks, new ChestManager()));
        var first = beds[0];
        var eye = StubTarget.EyeAt(new Vector3(first.X + 0.5f, first.Y + 0.01f, first.Z + 0.5f));

        // Nothing of it is loaded yet, so all of it still stands
        var whole = Assert.NotNull(reader.Read(eye, null));
        Assert.Equal(site.Spec.Name, whole.Theme);
        Assert.Equal(new DungeonRow(DungeonPiece.Sleeper, 0, beds.Count), whole.Main);

        foreach (var (x, y, z, entity) in beds)
        {
            var at = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!chunks.Chunks.TryGetValue(at, out var chunk))
                chunks.Chunks[at] = chunk = new Chunk(null!, at, generateBlockData: false) { IsBlockDataReady = true };
            chunk.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask,
                BlockType.ById.First(t => t?.SleeperEntity == entity)!.Id, 0);
        }
        Assert.Equal(whole.Main, reader.Read(eye, null)!.Value.Main);

        chunks.ChunkAt(first.X, first.Y, first.Z)!.SetBlockRaw(first.X & Chunk.SizeMask, first.Y & Chunk.SizeMask,
            first.Z & Chunk.SizeMask, chunks.GetBlockGlobal(first.X, first.Y, first.Z), SleeperBed.VacatedBit);
        Assert.Equal(1, reader.Read(eye, null)!.Value.Main.Done);

        Assert.Null(reader.Read(eye + new Vector3(0f, site.Layout.Height + 40f, 0f), null));
    });

    // ---- the desert pyramid

    [Fact]
    public void APyramidsHiddenMummiesCountOnlyOnceTheyRose()
    {
        var record = new PyramidManager(null, null).Track(BurialChambers.SiteAt(8, 0, 8));
        var layout = record.Site.Layout;
        var sarcophagi = record.Site.Features.Sarcophagi;
        var hidden = Enumerable.Range(0, sarcophagi.Count).First(i => sarcophagi[i].InChamber);
        var level = layout.Rooms[sarcophagi[hidden].Room].Level;

        var before = PyramidReader.MummiesOn(record, level, []);
        Assert.True(before.Total < sarcophagi.Count(s => layout.Rooms[s.Room].Level == level));

        var mummy = new CaveMobManager(null, null, null, mummyType: EntityRegistry.Require(Mummy.EntityName))
            .SpawnMummy(sarcophagi[hidden].Feet + Vector3.UnitY, MummyEntrance.Rise)!;
        record.Risen.Add(hidden);
        record.Mummies[mummy] = hidden;
        var risen = PyramidReader.MummiesOn(record, level, [mummy]);
        Assert.Equal((before.Total + 1, before.Done), (risen.Total, risen.Done));

        var slain = PyramidReader.MummiesOn(record, level, []);
        Assert.Equal((risen.Total, risen.Done + 1), (slain.Total, slain.Done));
    }

    [Fact]
    public void AConqueredPyramidIsSilentToWhoeverComesBackButNotToItsConqueror()
    {
        var record = new PyramidManager(null, null).Track(BurialChambers.SiteAt(8, 0, 8));
        var eye = BurialChambers.EyeAt(record, 2f);
        var sealedIn = Assert.NotNull(PyramidReader.Of(record, eye, [], null));
        Assert.Equal(DungeonDoor.Locked, sealedIn.Door);

        record.Conquered = true;
        Assert.Null(PyramidReader.Of(record, eye, [], null));
        var won = Assert.NotNull(PyramidReader.Of(record, eye, [], sealedIn));
        Assert.Equal((DungeonDoor.Open, DungeonBoss.Slain), (won.Door, won.Boss));
    }

    // ---- the Lost Garden

    [Fact]
    public void AGardenTellsOfItsFloorsRoomsAndKeysAndOnTheLowestOfItsBossAlone() => TestGardens.WithFirst(site =>
    {
        var record = new GardenRecord(site);
        var start = GardenReader.Of(record, 1, []);
        Assert.Equal(DungeonPiece.Room, start.Main.Piece);
        Assert.False(start.Main.IsCleared);
        Assert.Equal(DungeonDoor.Locked, start.Door);

        record.Progress.FinishFloor(1);
        var done = GardenReader.Of(record, 1, []);
        Assert.True(done.Main.IsCleared);
        Assert.Equal(DungeonDoor.Open, done.Door);
        Assert.Equal(record.Progress.KeysOn(1), done.Keys);
        Assert.False(GardenReader.Of(record, 2, []).Main.IsCleared);

        var last = GardenReader.Of(record, GardenLayout.UpperFloors + 1, []);
        Assert.False(last.Main.IsShown);
        Assert.Null(last.Keys);
        record.Conquered = true;
        Assert.Equal(DungeonBoss.Slain, GardenReader.Of(record, GardenLayout.UpperFloors + 1, []).Boss);
    });

    [Fact]
    public void AGardensDoorwayBelongsToTheFloorOfTheRoomsRoundIt() => TestGardens.WithFirst(site =>
    {
        foreach (var space in site.Layout.Spaces.Where(s => s.Kind != GardenSpaceKind.Stair))
            Assert.Equal(space.Floor, GardenReader.FloorAt(site.Layout, space.FloorY + 1));
    });

    // ---- the volcano dungeon

    [Fact]
    public void AVolcanoHallCountsItsGarrisonByThePostsItCameFrom() => TestGardens.InDynamicWorld(1337, () =>
    {
        var site = VolcanoSites.SiteAt(-8, -4);
        var posts = VolcanoShaftSpawns.Posts(site, 1);
        // Before anybody rouses it the whole garrison is still to come; after, only who lives
        Assert.Equal(0, VolcanoReader.Guards(site, 1, [], roused: false).Done);
        Assert.True(VolcanoReader.Guards(site, 1, [], roused: true).IsCleared);

        var (x, groundY, z, caster) = posts[0];
        var post = new Vector3(x + 0.5f, groundY + 2f, z + 0.5f);
        var mobs = new CaveMobManager(null, null, null, cinderKnightType: EntityRegistry.Require(CinderKnight.EntityName),
            ashcallerType: EntityRegistry.Require(Ashcaller.EntityName));
        // It followed somebody far up and still counts for the hall it was stood in
        var guard = mobs.Spawn(VolcanoShaftSpawns.KindFor(caster), post + new Vector3(0f, 40f, 0f), VolcanoShaftSpawns.TierOf(1))!;
        guard.Post = post;
        Assert.Equal(posts.Count - 1, VolcanoReader.Guards(site, 1, [guard], roused: true).Done);
        Assert.True(VolcanoReader.Guards(site, 0, [guard], roused: true).IsCleared);
    });
}
