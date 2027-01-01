using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Restoration;

/// <summary>
/// Turns petrified things back into what they were (<see cref="Item.Petrified"/>) where they lie in restoring water
/// (<see cref="BlockType.Restores"/>), on the authoritative side only. A thing soaks for a moment, in which nobody can
/// collect it, then one of its pile is used up: an item leaps out toward dry ground, a mob stands on it, a flyer comes up
/// out of the water where its stone broke, a key goes to its waterfall room. The drop is only taken once its result is
/// there, so a mob the world has no room for keeps soaking and a save in the middle loses nothing. Every client sees the drop shake and vanish by itself
/// (<c>Particles/Garden/PetrifiedEffects</c>). Main thread only.
/// </summary>
/// <param name="spawnMob">Puts a mob of the named kind down with its feet at a point; false when it cannot.</param>
internal sealed class PetrifiedRestorer(ChunkManager chunks, DropManager drops, Func<string, Vector3, bool> spawnMob)
{
    // How long each drop has soaked; rebuilt every frame, so one that left the water starts over
    private Dictionary<ItemDrop, float> _soaked = [];
    private Dictionary<ItemDrop, float> _next = [];
    private readonly List<(ItemDrop Drop, PetrifiedForm Form, (int X, int Y, int Z) Cell)> _done = [];

    internal void Update(float deltaTime, GardenPuzzles puzzles, WorldSounds sounds)
    {
        _next.Clear();
        _done.Clear();
        foreach (var drop in drops.Drops)
        {
            if (!PetrifiedSoak.TryFind(drop, chunks, puzzles, out var form, out var cell)) continue;
            if (!_soaked.TryGetValue(drop, out var seconds)) sounds.PlayAt("garden_petrified_crack", drop.Position);
            seconds += deltaTime;
            drop.HoldBack(GardenPlayConfig.RestoreSeconds);
            if (seconds >= GardenPlayConfig.RestoreSeconds)
            {
                _done.Add((drop, form, cell));
                seconds = 0f;
            }
            _next[drop] = seconds;
        }
        (_soaked, _next) = (_next, _soaked);

        // After the walk: a result is a drop itself
        foreach (var (drop, form, cell) in _done)
        {
            // Two keys may be done in one frame, and the room takes one
            if (form.IsKey && !puzzles.WantsKey(cell)) continue;
            if (!TryRestore(drop, form, cell, puzzles)) continue;
            sounds.PlayAt("garden_petrified_restored", drop.Position);
            drops.TakeOne(drop);
        }
    }

    private bool TryRestore(ItemDrop drop, PetrifiedForm form, (int X, int Y, int Z) cell, GardenPuzzles puzzles)
    {
        if (form.IsKey)
        {
            puzzles.TakeKey(cell);
            return true;
        }
        if (form.EntityName is { } flyer && WildlifeSpecies.Flies(flyer) && DryGround.IsClearOver(chunks, cell))
            return spawnMob(flyer, new Vector3(cell.X + 0.5f, cell.Y + 1f, cell.Z + 0.5f));
        var dry = DryGround.TryFind(chunks, cell, out var feet);
        if (form.EntityName is { } entity) return dry && spawnMob(entity, feet);
        drops.SpawnAt(form.ItemId, drop.Position + new Vector3(0f, 0.5f, 0f), dry ? TossTo(drop.Position, feet) : null);
        return true;
    }

    // Up and over toward the ground: about as fast sideways as the way is long, for a leap of about a second
    private static Vector3 TossTo(Vector3 from, Vector3 to)
    {
        var way = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
        var length = way.Length();
        if (length > GardenPlayConfig.RestoredToss) way *= GardenPlayConfig.RestoredToss / length;
        return way with { Y = GardenPlayConfig.RestoredLeap };
    }
}
