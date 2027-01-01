using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction.Upgrades;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// The authoritative world's side of a block fire (<see cref="IFireHost"/>). A burnt-through block leaves through the
/// break path (<c>BlockEditor.RemoveBlock</c> with <c>burnt</c>), so every hook of the edit-path checklist runs as for a
/// mined block: the raw write is saved and journaled to clients, the chunk remeshes, water, leaf decay, gravity and
/// needs-support react, a trunk fells what it held up, a door takes its other half, and a chest spills what it holds
/// (an unopened one rolls its loot first). The block's own loot is replaced by ash
/// (<see cref="BurnProfile.AshChance"/>), except what it carries: a crate's load (<see cref="BurnProfile.Spills"/>)
/// and a station with fitted upgrades drop whole, so nothing a player stored is lost to a fire.
/// </summary>
internal sealed class WorldFireHost : IFireHost
{
    private const string AshItem = "item/ash";

    private readonly World _world;
    private readonly ChunkManager _chunks;
    private readonly DropManager _drops;
    // Nobody: the fire breaks blocks for no player (no tool, no prediction, loot decided here)
    private readonly PlayerContext _nobody = new(Inventory.Empty());
    private readonly ushort _ash = ContentRegistry.Require(AshItem);

    internal WorldFireHost(World world, ChunkManager chunks, DropManager drops)
    {
        _world = world;
        _chunks = chunks;
        _drops = drops;
    }

    public bool Protects(int x, int y, int z) => _world.Stations.CharcoalPiles.PileOf((x, y, z)) != null;

    public void BurnAway(int x, int y, int z, ushort id, byte state, BurnProfile profile)
    {
        var cell = new Vector3(x, y, z);
        var type = BlockType.ById[id];
        var whole = profile.Spills || (type != null && StationUpgrades.AnySet(type.Upgrades, state));
        // What it held up tips away from a point beside it, any side
        var angle = Random.Shared.NextSingle() * MathF.Tau;
        _nobody.Eye = cell + new Vector3(0.5f + MathF.Cos(angle), 0.5f, 0.5f + MathF.Sin(angle));

        _world.Edits.RemoveBlock(cell, _nobody, predicted: false, burnt: true);
        if (!_chunks.TryGetCell(x, y, z, out var after, out _) || after == id) return;
        // Wood falls in on itself; a leaf goes without a sound
        if (profile.AshChance > 0f) _world.Sounds.PlayAt(SfxLibrary.FireCollapseGroup, cell + new Vector3(0.5f));
        if (whole) _drops.SpawnLoot(id, cell, state: state);
        else if (Random.Shared.NextSingle() < profile.AshChance) _drops.Spawn(_ash, cell);
    }

    public bool Explodes(int x, int y, int z, ushort id) => _world.Explosions.ChargeAt(id, new Vector3(x, y, z)) != null;

    public bool Prime(int x, int y, int z, ushort id) => _world.ItemUse.Prime(new Vector3(x, y, z));
}
