using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Particles.Crumble;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;

namespace VoxelEngine.Simulation.Explosives;

/// <summary>
/// Owns everything with a lit fuse: the primed blocks (<see cref="PrimedBlock"/>, any block that explodes,
/// <see cref="ChargeAt"/>, once fire or a blast reached it) and the thrown sticks (<see cref="LitStick"/>). It burns
/// the fuses down and sets off the blasts, each with its charge's own radius and damage: a <see cref="BlastCrater"/> of
/// blocks, a shove for everything loose (<see cref="BlastImpulse"/>) and a short fuse for every other explosive in reach,
/// standing, burning or lying as a drop, so blasts chain. The world hurts and shoves the bodies in reach and shows each
/// blast (<see cref="Blasts"/>). Main thread only.
/// </summary>
/// <param name="random">Rolls which cleared blocks drop and how long a chained fuse is (the authoritative side's; a client
/// never sets anything off).</param>
public sealed class ExplosionManager(Random? random = null)
{
    private readonly Random _random = random ?? new Random();
    private readonly List<PrimedBlock> _primed = [];
    private readonly List<LitStick> _sticks = [];
    // Lit while a frame's blasts go off, added once they are done, so none ticks twice in it
    private readonly List<PrimedBlock> _primedNext = [];
    private readonly List<LitStick> _sticksNext = [];
    private readonly List<Blast> _blasts = [];

    /// <summary>The explosive blocks burning right now.</summary>
    public IReadOnlyList<PrimedBlock> Primed => _primed;

    /// <summary>The lit sticks flying and lying right now.</summary>
    public IReadOnlyList<LitStick> Sticks => _sticks;

    /// <summary>Every blast the last <see cref="Update"/> set off, in order; valid until the next one.</summary>
    public IReadOnlyList<Blast> Blasts => _blasts;

    /// <summary>Raised with the place whenever a fuse is lit, and the player (a server's id, 0 for nobody) whose own client
    /// already showed it: the world hisses there. Never raised for a client's mirrors, nor for a chain.</summary>
    public Action<Vector3, int>? Lit { get; set; }

    /// <summary>Raised where water put a stick out.</summary>
    public Action<Vector3>? Doused { get; set; }

    /// <summary>The bodies a stick flies into (<see cref="World.Mobs"/>); null for none.</summary>
    internal IReadOnlyList<Mob>? Bodies { get; set; }

    /// <summary>Shows the blocks a blast takes falling apart; null (a bare simulation) shows nothing.</summary>
    internal BlockCrumbles? Crumbles { get; set; }

    /// <summary>The barrels, which explode by the powder in them; null (a bare simulation) for none.</summary>
    internal BarrelManager? Barrels { get; set; }

    /// <summary>What the block <paramref name="blockId"/> in <paramref name="cell"/> goes off as when fire or a blast reaches
    /// it: its own charge (<see cref="BlockType.Explosive"/>) or that of the powder in a barrel. Null for what never does.</summary>
    internal ExplosiveProfile? ChargeAt(ushort blockId, Vector3 cell)
    {
        var type = BlockType.ById[blockId];
        return type?.Explosive ?? (type?.Barrel != null ? Barrels?.ChargeAt(cell) : null);
    }

    /// <summary>
    /// Lights the explosive block that stood in <paramref name="cell"/> (the caller has cleared it), which burns
    /// <paramref name="fuseSeconds"/>, or its charge's own fuse when null. <paramref name="charge"/> is what goes off, that of
    /// the block there (<see cref="ChargeAt"/>) when null; one that is no explosive at all lights nothing. A barrel's powder
    /// and fuse burn with it.
    /// </summary>
    public void Prime(Vector3 cell, ushort blockId, float? fuseSeconds = null, ExplosiveProfile? charge = null,
        PlayerHealth? owner = null)
    {
        charge ??= ChargeAt(blockId, cell);
        if (charge == null) return;
        Barrels?.Burn(cell);
        var at = cell + new Vector3(0.5f);
        var fuse = fuseSeconds ?? charge.FuseSeconds;
        _primed.Add(new PrimedBlock(at, blockId, charge, fuse, fuse, owner));
        if (fuse > 0f) Lit?.Invoke(at, 0);
    }

    /// <summary>Takes a stick that just left a hand, already lit.</summary>
    internal void Throw(LitStick stick)
    {
        _sticks.Add(stick);
        Lit?.Invoke(stick.Position, stick.ThrowerId);
    }

    /// <summary>Resumes a block a save held mid-fuse (<see cref="Saves.InFlightSaves"/>): it burns and blasts like any
    /// other.</summary>
    internal void AddRestored(PrimedBlock block) => _primed.Add(block);

    /// <summary>A client replaces what burns with the server's (<see cref="Networking.Client.ExplosiveMirrors"/>). Only a
    /// client calls this, and it never calls <see cref="Update"/>, so nothing goes off there.</summary>
    internal void ReplaceMirrors(IEnumerable<PrimedBlock> primed, IEnumerable<LitStick> sticks)
    {
        _primed.Clear();
        _primed.AddRange(primed);
        _sticks.Clear();
        _sticks.AddRange(sticks);
    }

    /// <summary>Burns every mirror's fuse down and moves it on between server snapshots, so the flash keeps its
    /// pace and a shoved block or a stick glides; no blast.</summary>
    internal void AnimateMirrors(float deltaTime, ChunkManager? chunks)
    {
        foreach (var block in _primed) block.AnimateMirror(deltaTime, chunks);
        foreach (var stick in _sticks) stick.AnimateMirror(deltaTime, chunks, Bodies);
    }

    /// <summary>One frame of the authoritative side: every fuse burns, water puts sticks out (each is left there as a
    /// drop), and what is due goes off, at most <see cref="ExplosionConfig.BlastCellsPerFrame"/> of it a frame.</summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops,
        FluidManager fluids, FallingBlockManager falling, LeafParticleSystem? leaves = null,
        LeafDecayManager? leafDecay = null)
    {
        _blasts.Clear();
        foreach (var block in _primed) block.Update(deltaTime, chunks);
        for (var i = _sticks.Count - 1; i >= 0; i--)
        {
            var stick = _sticks[i];
            stick.Update(deltaTime, chunks, Bodies);
            if (!stick.IsDoused) continue;
            _sticks.RemoveAt(i);
            drops.SpawnAt(stick.ItemId, stick.Position, stick.Velocity * 0.25f, PlayerConfig.ThrownPickupDelaySeconds);
            Doused?.Invoke(stick.Position);
        }

        // Set off after every fuse has burned, so a chained one never burns twice in one frame
        var cells = 0f;
        while (cells < ExplosionConfig.BlastCellsPerFrame && TakeDue() is { } blast)
        {
            cells += 4f / 3f * MathF.PI * blast.Radius * blast.Radius * blast.Radius;
            SetOff(blast, chunks, drops, fluids, falling, leaves, leafDecay);
        }

        _primed.AddRange(_primedNext);
        _primedNext.Clear();
        _sticks.AddRange(_sticksNext);
        _sticksNext.Clear();
    }

    // The next charge whose fuse has run out, gone from its list
    private Blast? TakeDue()
    {
        var primed = _primed.FindIndex(static block => block.IsDue);
        if (primed >= 0)
        {
            var block = _primed[primed];
            _primed.RemoveAt(primed);
            return new Blast(block.Position, block.Charge.Radius, block.Charge.Damage, block.Owner);
        }
        var lit = _sticks.FindIndex(static stick => stick.IsDue);
        if (lit < 0) return null;
        var stick = _sticks[lit];
        _sticks.RemoveAt(lit);
        return new Blast(stick.Position, stick.Charge.Radius, stick.Charge.Damage, stick.Owner);
    }

    private void SetOff(Blast blast, ChunkManager chunks, DropManager drops, FluidManager fluids,
        FallingBlockManager falling, LeafParticleSystem? leaves, LeafDecayManager? leafDecay)
    {
        _blasts.Add(blast);
        var crater = new BlastCrater(blast, chunks, drops, _random);
        crater.Clear(ChargeAt, (at, id, charge) =>
        {
            Barrels?.Burn(at);
            Chain(blast, at, id, charge);
        });
        LightDrops(blast, chunks, drops);

        // Everything loose in range is flung away from the center: what already burns, on a short fuse now, the drops
        // (this blast's own loot included, so it flies out of the crater) and the falling cubes already in the air.
        // Before the crater settles, so sand this blast undermines falls straight and rebuilds instead of scattering.
        // The world shoves the players and mobs (Blasts).
        foreach (var block in _primed)
            if (Reaches(blast, block.Position)) block.Hurry(ChainFuse(), BlastImpulse.At(blast.Center, block.Position, blast.Radius));
        foreach (var stick in _sticks)
            if (Reaches(blast, stick.Position)) stick.Hurry(ChainFuse(), BlastImpulse.At(blast.Center, stick.Position, blast.Radius));
        drops.ApplyBlastImpulse(blast.Center, blast.Radius);
        foreach (var cube in falling.Falling)
            cube.Push(BlastImpulse.At(blast.Center, cube.Position, blast.Radius));

        crater.Settle(fluids, falling, leaves, leafDecay, Crumbles);
    }

    // An explosive block the blast lit, flung away by it on a short fuse, whatever its own is
    private void Chain(in Blast blast, Vector3 at, ushort id, ExplosiveProfile charge)
    {
        var fuse = ChainFuse();
        var chained = new PrimedBlock(at, id, charge, fuse, fuse, blast.Owner);
        chained.Push(BlastImpulse.At(blast.Center, at, blast.Radius));
        _primedNext.Add(chained);
    }

    // An explosive lying loose and dry in the blast is lit by it, a whole pile as one
    private void LightDrops(in Blast blast, ChunkManager chunks, DropManager drops)
    {
        for (var i = drops.Drops.Count - 1; i >= 0; i--)
        {
            var drop = drops.Drops[i];
            if (drop.IsCarried || !Reaches(blast, drop.Position)) continue;
            var item = ItemRegistry.TryGet(drop.BlockId)?.Explosive;
            var block = BlockType.ById[drop.BlockId]?.Explosive ?? BarrelManager.ChargeOf(drop.Instance);
            if (item == null && block == null) continue;
            var (x, y, z) = drop.Position.BlockCell();
            if (BlockType.IsFluid(chunks.GetBlockGlobal(x, y, z))) continue;
            // A wet block this very blast broke lies in its emptied cell, as wet as it stood
            if (block != null && BlastCrater.IsSubmerged(chunks, x, y, z)) continue;

            drops.Remove(drop);
            // Lifted so that the block it becomes stands where the drop lay, and not in the ground
            if (block != null) Chain(blast, drop.Position + new Vector3(0f, PrimedBlock.HalfExtent, 0f), drop.BlockId, block);
            else
                _sticksNext.Add(new LitStick(drop.BlockId, item!, drop.Position,
                    BlastImpulse.At(blast.Center, drop.Position, blast.Radius), ChainFuse()) { Owner = blast.Owner });
        }
    }

    private static bool Reaches(in Blast blast, Vector3 at) =>
        Vector3.DistanceSquared(blast.Center, at) < blast.Radius * blast.Radius;

    private float ChainFuse() =>
        MathUtils.Lerp(ExplosionConfig.ChainFuseMinSeconds, ExplosionConfig.ChainFuseMaxSeconds, _random.NextSingle());
}
