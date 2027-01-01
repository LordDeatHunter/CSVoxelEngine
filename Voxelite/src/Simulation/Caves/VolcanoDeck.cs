using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.RandomTicks;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The cells of the volcano arena's breakable deck (<see cref="VolcanoArena.PieceCells"/>), on the authoritative side
/// only: it writes what a fight's <see cref="MagmaBreaks"/> decides and grows the deck back when no fight is on.
/// A cracked piece turns into <c>cracking_basalt</c>, then <c>breaking_basalt</c> (its cracks glowing), the ribs on it
/// into the same blocks' slabs (so nobody standing on one is lifted), then falls:
/// its cells become air and drop nothing, except a block a player put in one, which drops as its item. With no awake
/// boss in a chamber somebody stands in, every missing or cracked cell of its deck is written back as generated
/// (<see cref="VolcanoStamp.OriginalAt"/>), a few at a time so it is seen to grow, never over a block a player placed
/// and never into a cell a body stands in; a rib only once the cell it hangs on is back. It keeps no
/// record of what broke: the world's cells are the record, so a
/// save, a quit or an unloaded chunk in mid-fight loses nothing (an unloaded cell is left for a later pass, and a fight
/// that begins or comes back from a save takes the deck as it finds it, <see cref="MagmaBreaks.Adopt"/>). Every write
/// is <see cref="RandomTickCells.Replace"/>, the full edit path: saved, journaled to clients, remeshed, with the fluid,
/// gravity and support hooks. Main thread only.
/// </summary>
internal sealed class VolcanoDeck(CaveMobManager caveMobs, RandomTickCells cells, DropManager drops)
{
    private static readonly ushort Cracking = ContentRegistry.RequireBlock("cracking_basalt").Id;
    private static readonly ushort Breaking = ContentRegistry.RequireBlock("breaking_basalt").Id;
    private static readonly ushort CrackingRib = ContentRegistry.RequireBlock("cracking_basalt_slab").Id;
    private static readonly ushort BreakingRib = ContentRegistry.RequireBlock("breaking_basalt_slab").Id;

    // Half a standing body's width and its height: a cell one of them reaches into is not grown back yet
    private const float BodyHalfWidth = 0.3f;
    private const float BodyHeight = 1.8f;

    private readonly Dictionary<VolcanoDeep, List<(int X, int Y, int Z)>[]> _pieces = [];
    private readonly List<VolcanoDeep> _fought = [];
    private readonly List<VolcanoDeep> _mended = [];
    private float _mendTimer;
    private int _mendCursor;

    /// <summary>One frame: writes the stage changes of every fight in a volcano, then grows back the deck of every
    /// chamber one of <paramref name="targets"/> stands in that no awake boss is fighting in.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        cells.BeginFrame(chunks);
        _fought.Clear();
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaElemental { Health: > 0, Dormant: false, Fight: { } fight } boss) continue;
            if (boss.Arena?.TryGetSite(out var site) != true) continue;
            _fought.Add(site.Deep);
            if (!fight.Breaks.Surveyed) Survey(site, fight.Breaks);
            foreach (var (piece, stage) in fight.Breaks.Changed) Write(site, piece, stage);
            fight.Breaks.Changed.Clear();
        }

        _mendTimer -= deltaTime;
        if (_mendTimer <= 0f)
        {
            _mendTimer = MagmaElementalConfig.DeckMendSeconds;
            _mended.Clear();
            foreach (var target in targets)
            {
                var site = VolcanoSites.At(target.Eye.X, target.Eye.Z);
                if (!site.Exists || !site.Deep.Exists || _fought.Contains(site.Deep) || _mended.Contains(site.Deep)) continue;
                if (!VolcanoArena.InArena(site, MathUtils.FloorToInt(target.Eye.X), VolcanoArena.DeckLevel,
                        MathUtils.FloorToInt(target.Eye.Z))) continue;
                _mended.Add(site.Deep);
                Mend(site, targets);
            }
        }
        cells.FlushDirty();
    }

    private List<(int X, int Y, int Z)>[] PiecesOf(VolcanoSite site)
    {
        if (_pieces.TryGetValue(site.Deep, out var pieces)) return pieces;
        pieces = new List<(int X, int Y, int Z)>[VolcanoArena.BreakablePieces];
        for (var piece = 0; piece < pieces.Length; piece++) pieces[piece] = VolcanoArena.PieceCells(site, piece);
        _pieces[site.Deep] = pieces;
        return pieces;
    }

    private static bool IsDeck(VolcanoSite site, int x, int y, int z, ushort id) =>
        IsCracked(id) || id == VolcanoStamp.OriginalAt(site, x, y, z).Block;

    private static bool IsCracked(ushort id) => id == Cracking || id == Breaking || id == CrackingRib || id == BreakingRib;

    // A fight that begins takes the deck as the world holds it: a piece mostly missing is gone (and counts under the
    // cap), any other is whole, and a crack a save froze half way is closed
    private void Survey(VolcanoSite site, MagmaBreaks breaks)
    {
        var pieces = PiecesOf(site);
        for (var piece = 0; piece < pieces.Length; piece++)
        {
            var missing = 0;
            var known = 0;
            foreach (var (x, y, z) in pieces[piece])
            {
                if (!cells.TryGetCell(x, y, z, out var id, out _)) continue;
                known++;
                if (id == 0) missing++;
                else if (IsCracked(id)) Restore(site, x, y, z);
            }
            // Its chunks not loaded yet: ask again next frame
            if (known == 0 && pieces[piece].Count > 0) return;
            breaks.Adopt(piece, missing > known * MagmaElementalConfig.DeckGoneShare);
        }
        breaks.Surveyed = true;
    }

    private void Write(VolcanoSite site, int piece, MagmaBreakStage stage)
    {
        // A mended piece is grown back by Mend once no fight is on
        if (stage == MagmaBreakStage.Whole) return;
        foreach (var (x, y, z) in PiecesOf(site)[piece])
        {
            if (!cells.TryGetCell(x, y, z, out var id, out var state) || id == 0) continue;
            var own = !cells.Chunks.IsPlayerPlaced(x, y, z) && IsDeck(site, x, y, z, id);
            var rib = VolcanoArena.TryRibRoot(site, x, z, out _);
            switch (stage)
            {
                case MagmaBreakStage.Cracked when own:
                    cells.Replace(x, y, z, rib ? CrackingRib : Cracking, 0);
                    break;
                case MagmaBreakStage.Glowing when own:
                    cells.Replace(x, y, z, rib ? BreakingRib : Breaking, 0);
                    break;
                case MagmaBreakStage.Gone:
                    // The arena's own block falls into the lava; a player's block comes down as its item
                    if (!own && !BlockType.IsFluid(id)) drops.SpawnLoot(id, new Vector3(x, y, z), state: state);
                    cells.Replace(x, y, z, 0, 0);
                    break;
            }
        }
    }

    // The next few cells of this chamber's deck that are missing or cracked, written back as generated
    private void Mend(VolcanoSite site, IReadOnlyList<IMobTarget> targets)
    {
        var pieces = PiecesOf(site);
        var written = 0;
        for (var step = 0; step < pieces.Length && written < MagmaElementalConfig.DeckMendCells; step++)
        {
            var piece = (_mendCursor + step) % pieces.Length;
            foreach (var (x, y, z) in pieces[piece])
            {
                if (!cells.TryGetCell(x, y, z, out var id, out _)) continue;
                var broken = IsCracked(id) || (id == 0 && !Occupied(x, y, z, targets) && Holds(site, x, y, z));
                if (!broken || !Restore(site, x, y, z)) continue;
                if (++written >= MagmaElementalConfig.DeckMendCells) return;
            }
            // This piece is whole (or waits on a body or a chunk): the next pass starts on the one after it
            if (written == 0) _mendCursor = (piece + 1) % pieces.Length;
        }
    }

    // Whether a cell of the deck has what it hangs on: a rib's grows back only from the cell before it, never alone
    private bool Holds(VolcanoSite site, int x, int y, int z) =>
        !VolcanoArena.TryRibRoot(site, x, z, out var root)
        || (cells.TryGetCell(root.X, y, root.Z, out var id, out _) && id != 0 && !BlockType.IsFluid(id));

    private bool Restore(VolcanoSite site, int x, int y, int z)
    {
        var (block, state) = VolcanoStamp.OriginalAt(site, x, y, z);
        return block != 0 && cells.Replace(x, y, z, block, state);
    }

    private static bool Occupied(int x, int y, int z, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var target in targets)
        {
            var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
            if (feet.X + BodyHalfWidth > x && feet.X - BodyHalfWidth < x + 1 && feet.Z + BodyHalfWidth > z
                && feet.Z - BodyHalfWidth < z + 1 && feet.Y + BodyHeight > y && feet.Y < y + 1) return true;
        }
        return false;
    }
}
