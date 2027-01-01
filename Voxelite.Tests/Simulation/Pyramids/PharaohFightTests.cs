using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Pyramids;

/// <summary>The fight for a burial chamber.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PharaohFightTests
{
    private const float Step = 0.05f;

    private readonly ChunkManager _chunks = new(null!);
    private readonly SceneStage _stage = new();
    private readonly PyramidManager _pyramids;
    private readonly PyramidRecord _record;
    private readonly List<IMobTarget> _players = [];

    public PharaohFightTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var site = BurialChambers.SiteAt(8, 0, 8);
        LayFloor(new Vector3(8f, 0f, 8f));

        var mobs = new CaveMobManager(null, null, null, mummyType: EntityRegistry.Require(Mummy.EntityName),
            pharaohType: EntityRegistry.Require(Pharaoh.EntityName));
        var writer = new TowerBlockWriter(_chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null);
        _pyramids = new PyramidManager(writer, mobs)
        {
            FightHooks = new PharaohFightHooks(_stage, (player, eye, _) => ((StubTarget)player).Eye = eye),
        };
        _record = _pyramids.Track(site);
        BurialChambers.Quiet(_record);
    }

    // Enough stone round the doorway for the whole hall and the one before it
    private void LayFloor(Vector3 around)
    {
        const int reach = 3;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var middle = VoxelCoords.ChunkPosOf(around);
        for (var cx = -reach; cx <= reach; cx++)
        for (var cz = -reach; cz <= reach; cz++)
        {
            var pos = middle + new Vector3(cx, 0f, cz);
            var chunk = new Chunk(null!, pos, generateBlockData: false) { IsBlockDataReady = true };
            _chunks.Chunks[pos] = chunk;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, 0, z, stone, 0);
        }
    }

    private StubTarget Player(float along, float across = 0f)
    {
        var player = new StubTarget(BurialChambers.EyeAt(_record, along, across));
        _players.Add(player);
        return player;
    }

    private void Run(float seconds)
    {
        for (var t = 0f; t < seconds; t += Step)
        {
            _stage.Update(Step, _players);
            _pyramids.Update(Step, _chunks, _players, []);
        }
    }

    // One waits in the hall outside until the pharaoh sits, then steps in, and the slab comes down behind them
    private StubTarget EnterAndSeal()
    {
        var entrant = Player(-8f);
        Run(Step * 2f);
        Assert.True(_record.Pharaoh is { IsSeated: true });
        Assert.Null(_record.Fight);
        entrant.Eye = BurialChambers.EyeAt(_record, 2.5f);
        Run(PharaohFightConfig.SealSeconds + Step * 2f);
        Assert.Equal(_record.Chamber.SlabCells.Count, Slab);
        return entrant;
    }

    private void WatchToTheEnd()
    {
        for (var i = 0; i < 1000 && _players.Any(p => p.InScene); i++) Run(Step);
        Assert.DoesNotContain(_players, p => p.InScene);
        Run(Step);
    }

    private void AwaitOpen()
    {
        for (var i = 0; i < 1000 && (Slab > 0 || !_record.Seal!.IsOpen); i++) Run(Step);
        Assert.Equal(0, Slab);
        Assert.True(_record.Seal!.IsOpen);
    }

    private int Slab => BurialChambers.SlabCells(_record, _chunks);

    [Fact]
    public void Its_death_opens_the_doorway_for_good()
    {
        EnterAndSeal();
        WatchToTheEnd();
        _record.Pharaoh!.TakeDamage(int.MaxValue);
        AwaitOpen();
        Assert.True(_record.Conquered);
        Run(1f);
        Assert.Null(_record.Fight);
        Assert.Equal(0, Slab);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void With_nobody_living_left_it_opens_and_the_next_step_in_starts_all_over(bool died)
    {
        var fighter = EnterAndSeal();
        WatchToTheEnd();
        var pharaoh = _record.Pharaoh!;
        pharaoh.TakeDamage(20);
        if (died) fighter.IsDead = true;
        else _players.Clear();
        AwaitOpen();
        Assert.False(_record.Conquered);

        _players.Clear();
        EnterAndSeal();
        Assert.NotSame(pharaoh, _record.Pharaoh);
        Assert.Equal(_record.Pharaoh!.MaxHealth, _record.Pharaoh.Health);
        Assert.All(_players, p => Assert.True(p.InScene));
    }

    [Fact]
    public void A_save_in_the_middle_holds_no_slab_and_a_reload_finds_the_chamber_open()
    {
        EnterAndSeal();
        var brick = ContentRegistry.RequireBlock("pyramid_bricks").Id;
        var (x, y, z) = (_record.Chamber.SlabCells[0].X, _record.Chamber.SlabCells[0].Y + 3, _record.Chamber.SlabCells[0].Z);
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        _chunks.ChunkAt(x, y, z)!.SetBlockRaw(lx, ly, lz, brick, 0);

        var reloaded = new ChunkManager(null!);
        foreach (var chunk in _chunks.Chunks.Values)
        {
            var copy = new Chunk(null!, chunk.Position, generateBlockData: false);
            copy.RestoreFrom(chunk.TakeSnapshot(null), streamedColumns: true);
            copy.IsBlockDataReady = true;
            reloaded.Chunks[chunk.Position] = copy;
        }
        Assert.Equal(0, BurialChambers.SlabCells(_record, reloaded));
        // Only the slab is left out, and the world that was saved keeps its own
        Assert.Equal(brick, reloaded.GetBlockGlobal(x, y, z));
        Assert.Equal(_record.Chamber.SlabCells.Count, Slab);

        var writer = new TowerBlockWriter(reloaded, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null);
        var after = new PyramidManager(writer, null);
        after.Restore(_pyramids.Capture());
        var record = after.Track(_record.Site);
        Assert.True(record.Seal!.IsOpen);
        Assert.False(after.IsSealedIn(BurialChambers.EyeAt(record, 5f)));
    }
}
