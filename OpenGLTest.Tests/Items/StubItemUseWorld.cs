using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Maps;
using VoxelEngine.Simulation.Waystones;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// Headless <see cref="IItemUseWorld"/> for item <c>OnUse</c> tests: queries answer from plain
/// fields, effects only record that they were asked for. <see cref="World"/> drags in every
/// manager and its worker threads, so item behavior is pinned through this stub.
/// </summary>
internal sealed class StubItemUseWorld : IItemUseWorld
{
    public Dictionary<(int, int, int), (ushort Id, byte State)> Cells { get; } = new();

    public bool RaycastHits { get; set; }
    public Vector3 RaycastHit { get; set; }
    public Vector3 RaycastNormal { get; set; }


    public List<(int, int, int)> IgnitedKilns { get; } = new();
    public bool CanIgniteKilnResult { get; set; }

    public bool ToolReadyResult { get; set; } = true;
    public List<float> ToolUsedDelays { get; } = new();
    public int DamageCalls { get; set; }
    public int Consumed { get; set; }

    public double NowSeconds => 0.0;
    public bool IsCreative { get; set; }

    /// <summary>The mana pool <see cref="RestoreMana"/> fills.</summary>
    public PlayerMana Mana { get; } = new();

    public bool RestoreMana(float share) => Mana.TryRestore(share);

    /// <summary>What <see cref="Drink"/> answers.</summary>
    public bool Drinks { get; set; } = true;

    public bool Drink(DrinkProfile drink) => Drinks;

    /// <summary>The ml in the vessel in hand, of whatever is asked for.</summary>
    public int Vessel { get; set; }

    public int VesselMl(byte material) => Vessel;

    public void DrainVessel(byte material, int ml) => Vessel -= ml;

    /// <summary>What <see cref="DiscoverWaystone"/> answers.</summary>
    public bool DiscoversWaystone { get; set; }

    public bool DiscoverWaystone(in WaystoneScrollComponent target) => DiscoversWaystone;

    /// <summary>What <see cref="PutInHand"/> handed over.</summary>
    public List<ushort> Handed { get; } = [];

    public void PutInHand(ushort itemId) => Handed.Add(itemId);


    /// <summary>A fixed chance roll, or null for a real random one.</summary>
    public float? FixedRoll { get; set; }

    public float NextUseRoll() => FixedRoll ?? System.Random.Shared.NextSingle();

    public bool DefersChance { get; set; }

    public bool RaycastFluidSource(float maxDistance, out Vector3 hit)
    {
        hit = RaycastHit;
        return false;
    }

    public bool RaycastSolid(float maxDistance, out Vector3 hit, out Vector3 normal)
    {
        hit = RaycastHit;
        normal = RaycastNormal;
        return RaycastHits;
    }

    public bool TryGetCell(int x, int y, int z, out ushort id, out byte state)
    {
        if (Cells.TryGetValue((x, y, z), out var cell))
        {
            (id, state) = cell;
            return true;
        }
        id = 0;
        state = 0;
        return false;
    }

    public ushort GetBlockAt(Vector3 pos) =>
        Cells.TryGetValue(((int)pos.X, (int)pos.Y, (int)pos.Z), out var cell) ? cell.Id : BlockType.Air;

    public bool ScoopFluidCell(Vector3 pos) => false;

    public bool PourFluidCell(Vector3 pos, ushort fluidId) => false;

    public bool PlaceBlockAtFace(Vector3 hit, Vector3 normal, ushort blockId, byte state, out Vector3 placedCell)
    {
        placedCell = hit;
        return false;
    }

    public void AfterPlaced(Vector3 pos) { }

    /// <summary>What <see cref="PileCountFor"/> answers for every pile cell.</summary>
    public int PileCount { get; set; }

    public int PileCountFor(ushort blockId, int x, int y, int z, byte state) => PileCount;

    public int PileSecondaryFor(ushort blockId, int x, int y, int z, byte state) => 0;

    public bool SetPileCount(Vector3 pos, byte count) => false;

    /// <summary>The ingots laid on each ingot pile cell, in laying order.</summary>
    public Dictionary<(int, int, int), List<ushort>> Ingots { get; } = new();

    public int IngotCountAt(int x, int y, int z) => Ingots.TryGetValue((x, y, z), out var pile) ? pile.Count : 0;

    public bool AddIngotToPile(Vector3 cell, ushort itemId)
    {
        var key = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        if (!Ingots.TryGetValue(key, out var pile)) Ingots[key] = pile = [];
        if (pile.Count >= IngotPileConfig.Capacity) return false;
        pile.Add(itemId);
        return true;
    }

    public bool SetPileComposition(Vector3 pos, ushort blockId, int total, int secondary) => false;

    public void UnmarkPlayerPlaced(int x, int y, int z) { }

    public void SpawnLoot(ushort blockId, Vector3 pos) { }

    public bool IsCampfireLit(int x, int y, int z) => false;

    public bool IgniteCampfire(int x, int y, int z) => false;

    public bool BurnsBlock(ushort id) => BlockType.BurnById[id] != null;

    /// <summary>Whether a strike finds a block to light where no station claims it; off, as before blocks burned.</summary>
    public bool CanStrikeFireResult { get; set; }

    public bool CanStrikeFire(int x, int y, int z) => CanStrikeFireResult;

    public List<(int X, int Y, int Z)> StruckFires { get; } = [];

    public bool StrikeFire(int x, int y, int z, Vector3 normal)
    {
        StruckFires.Add((x, y, z));
        return true;
    }

    public List<(int X, int Y, int Z)> Fizzles { get; } = [];

    public void StrikeFizzled(int x, int y, int z) => Fizzles.Add((x, y, z));

    public bool CanIgniteKiln(int x, int y, int z) => CanIgniteKilnResult;

    public bool IgniteKiln(int x, int y, int z)
    {
        if (!CanIgniteKilnResult) return false;
        IgnitedKilns.Add((x, y, z));
        return true;
    }

    /// <summary>The block id <see cref="IsPrimedTntBlock"/> answers for, 0 for none.</summary>
    public ushort TntBlock { get; set; }

    public bool Submerged { get; set; }

    public bool IsPrimedTntBlock(ushort id) => id != 0 && id == TntBlock;

    public bool IsCellSubmerged(int x, int y, int z) => Submerged;

    public bool RemoveCellForPrime(Vector3 cell) => false;

    public void SpawnPrimedTnt(Vector3 cell, ushort blockId) { }

    public void ScheduleFluidAround(Vector3 cell) { }

    public bool ToolReady() => ToolReadyResult;

    public void MarkToolUsed(float delaySeconds) => ToolUsedDelays.Add(delaySeconds);

    public bool DamageTool(int amount = 1)
    {
        DamageCalls++;
        return false;
    }

    /// <summary>Health the stub's player has left; <see cref="Heal"/> refuses at the full pool.</summary>
    public int Health { get; set; } = PlayerHealth.MaxHealth;

    public int HealCalls { get; private set; }

    public bool CanHeal => Health > 0 && Health < PlayerHealth.MaxHealth;

    public bool Heal(int amount)
    {
        HealCalls++;
        if (!CanHeal) return false;
        Health = System.Math.Min(PlayerHealth.MaxHealth, Health + amount);
        return true;
    }

    /// <summary>Cells whose use would grow a tree; <see cref="Grow"/> refuses every other cell.</summary>
    public HashSet<(int, int, int)> TreeCells { get; } = new();

    public List<(int, int, int)> GrowCalls { get; } = new();

    public bool Grow(Vector3 cell)
    {
        GrowCalls.Add(((int)cell.X, (int)cell.Y, (int)cell.Z));
        return TreeCells.Contains(((int)cell.X, (int)cell.Y, (int)cell.Z));
    }

    /// <summary>Species names <see cref="PlantTree"/> accepts, with the cells they may plant on.</summary>
    public Dictionary<string, HashSet<(int, int, int)>> Plantable { get; } = new();

    public List<(string Species, int X, int Y, int Z)> PlantTreeCalls { get; } = new();

    public bool PlantTree(string species, Vector3 hit, Vector3 normal)
    {
        var ground = normal.Y > 0.5f ? hit : hit + normal;
        var cell = ((int)ground.X, (int)ground.Y, (int)ground.Z);
        PlantTreeCalls.Add((species, cell.Item1, cell.Item2, cell.Item3));
        return Plantable.TryGetValue(species, out var cells) && cells.Contains(cell);
    }

    /// <summary>The cell the user stands in, which a summon aimed at nothing uses.</summary>
    public Vector3 StandingCell { get; set; }

    /// <summary>Cells <see cref="SummonBoss"/> accepts, and every call it got.</summary>
    public HashSet<(int, int, int)> Summonable { get; } = new();

    public List<(string Entity, int X, int Y, int Z)> SummonCalls { get; } = new();

    public bool PlaceEntity(string entity, Vector3 hit, Vector3 normal) => false;

    public bool SummonBoss(string entity, Vector3? cell)
    {
        var at = cell ?? StandingCell;
        var key = ((int)at.X, (int)at.Y, (int)at.Z);
        SummonCalls.Add((entity, key.Item1, key.Item2, key.Item3));
        return Summonable.Contains(key);
    }

    /// <summary>What <see cref="MarkPlace"/> answers (whether a read may start), and every read it was asked for.</summary>
    public bool ReadStarts { get; set; } = true;

    public List<(MapPlace Place, ushort MapItem)> MarkPlaceCalls { get; } = new();

    public bool MarkPlace(MapPlace place, ushort mapItem)
    {
        MarkPlaceCalls.Add((place, mapItem));
        return ReadStarts;
    }

    /// <summary>Cells <see cref="Till"/> accepts, and every call it got.</summary>
    public HashSet<(int, int, int)> Tillable { get; } = new();

    public List<(int X, int Y, int Z)> TillCalls { get; } = new();

    public bool Till(Vector3 cell)
    {
        var key = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        TillCalls.Add(key);
        return Tillable.Contains(key);
    }

    public void ConsumeSelected() => Consumed++;
}
