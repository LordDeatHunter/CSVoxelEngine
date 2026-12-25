using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Scenes;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// One fight for a pyramid's burial chamber, from the step in to its end, on the authoritative side. It begins with whoever
/// is inside the pyramid (<see cref="TryStart"/>): they are brought to the one who entered, the slab shuts the doorway
/// (<see cref="ChamberSeal"/>) and all of them watch the pharaoh light its eyes and rise (<see cref="PharaohSceneShots"/>).
/// Until nobody watches any more it does nothing and takes nothing (<see cref="Pharaoh.IsHeld"/>); once everybody skipped,
/// what is left of its rise happens at once. While it runs, its fighters stay in and everybody else stays out, whatever
/// moved them. A fighter who dies or leaves is one no longer, and with none left the fight is lost. A player in flight,
/// who passes through walls, is neither taken in nor held. Nothing of it is saved. Main thread only.
/// </summary>
internal sealed class PharaohFight
{
    private readonly PyramidRecord _record;
    private readonly BurialChamber _chamber;
    private readonly ChamberSeal _seal;
    private readonly Pharaoh _pharaoh;
    private readonly PharaohFightHooks _hooks;
    private readonly Scene? _scene;
    private readonly List<IMobTarget> _fighters = [];
    private readonly List<Vector3> _taken = [];
    // Who entered: the others are brought beside them
    private readonly Vector3 _anchor;
    private float _time;
    private float _shutTime = -1f;
    private bool _landed;
    private float _empty;

    private PharaohFight(PyramidRecord record, ChamberSeal seal, Pharaoh pharaoh, IMobTarget entrant,
        IReadOnlyList<IMobTarget> targets, PharaohFightHooks hooks)
    {
        _record = record;
        _chamber = record.Chamber;
        _seal = seal;
        _pharaoh = pharaoh;
        _hooks = hooks;
        _anchor = _chamber.IsWellInside(entrant.Eye) ? entrant.Eye : _chamber.PointAt(1.5f, 0f, 0f);
        for (var i = 0; i < targets.Count; i++)
            if (CanFight(targets[i]) && _chamber.IsIndoors(targets[i].Eye)) _fighters.Add(targets[i]);
        _scene = hooks.Stage?.Play(PharaohSceneShots.Of(_chamber, record.Site.Features.ThroneFeet), targets, _fighters.Contains);
        _pharaoh.IsHeld = true;
    }

    /// <summary>
    /// The fight of a record whose pharaoh sits on its throne, begun when a living player stands in the chamber, clear of
    /// its doorway, or somebody inside the pyramid struck it from outside; null while neither happened, the slab of the last
    /// fight is still on its way up or the doorway is not loaded.
    /// </summary>
    internal static PharaohFight? TryStart(PyramidRecord record, IReadOnlyList<IMobTarget> targets, PharaohFightHooks hooks)
    {
        if (record.Seal is not { IsOpen: true } seal || record.Pharaoh is not { IsSeated: true } pharaoh) return null;
        IMobTarget? entrant = null;
        var nearest = float.MaxValue;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!CanFight(target)) continue;
            var starts = record.Chamber.IsWellInside(target.Eye) || (pharaoh.HitsTaken > 0 && record.Chamber.IsIndoors(target.Eye));
            var distance = Vector3.DistanceSquared(target.Eye, pharaoh.Position);
            if (!starts || distance >= nearest) continue;
            nearest = distance;
            entrant = target;
        }
        return entrant == null || !seal.IsLoaded ? null : new PharaohFight(record, seal, pharaoh, entrant, targets, hooks);
    }

    /// <summary>Whether the doorway is shut to everybody.</summary>
    internal bool IsSealed => _shutTime >= 0f;

    /// <summary>The living players who fight it.</summary>
    internal IReadOnlyList<IMobTarget> Fighters => _fighters;

    internal PharaohFightState Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        _time += deltaTime;
        var watched = _scene is { IsOver: false, Viewers.Count: > 0 };
        for (var i = _fighters.Count - 1; i >= 0; i--)
            if (!StillFights(_fighters[i], targets)) _fighters.RemoveAt(i);

        if (!IsSealed && IsDue(PharaohFightConfig.SealSeconds, watched)) Shut(chunks, mobs);
        if (IsSealed && !_landed && _time - _shutTime >= PharaohFightConfig.SlabFallSeconds)
        {
            _landed = true;
            _hooks.PlaySound?.Invoke(SfxLibrary.PyramidSlabLandGroup, _chamber.Doorway);
        }
        if (!_pharaoh.EyesLit && IsDue(PharaohFightConfig.StirSeconds, watched))
        {
            _pharaoh.Stir();
            _hooks.PlaySound?.Invoke(SfxLibrary.PharaohStirGroup, _pharaoh.EyePoint);
        }
        if (_pharaoh.IsSeated && IsDue(PharaohFightConfig.RiseSeconds, watched))
        {
            _pharaoh.Wake(Math.Max(1, _fighters.Count));
            _hooks.PlaySound?.Invoke(SfxLibrary.PharaohRiseGroup, _pharaoh.EyePoint);
        }
        _pharaoh.IsHeld = watched;

        if (IsSealed) KeepApart(chunks, targets);
        _empty = _fighters.Count > 0 ? 0f : _empty + deltaTime;
        return _empty > PharaohFightConfig.EmptySeconds ? PharaohFightState.Lost : PharaohFightState.Running;
    }

    // Nothing waits for a scene nobody watches
    private bool IsDue(float seconds, bool watched) => !watched || _time >= seconds;

    // Everybody in, whatever stands in the doorway out of it, and the slab down
    private void Shut(ChunkManager chunks, IReadOnlyList<Mob> mobs)
    {
        _shutTime = _time;
        foreach (var fighter in _fighters)
            if (!_chamber.IsWellInside(fighter.Eye)) BringIn(fighter, _anchor, chunks);
        foreach (var mob in mobs)
            if (!mob.IsDying && StandsInDoorway(mob) && _chamber.FindInside(_anchor, TakenBut(null), chunks) is { } spot)
                mob.StandAt(spot - new Vector3(0f, Camera.EyeHeight, 0f));
        _seal.Shut();
        _hooks.PlaySound?.Invoke(SfxLibrary.PyramidSlabGroup, _chamber.Doorway);
    }

    private bool StandsInDoorway(Mob mob)
    {
        foreach (var cell in _chamber.SlabCells)
            if (mob.OverlapsBox(cell.Center, 0.5f)) return true;
        return false;
    }

    // The slab is no wall to a waystone, a respawn or a player who joins where they left: whoever came past it goes back
    private void KeepApart(ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!CanFight(target)) continue;
            var inside = _chamber.Holds(target.Eye);
            if (_fighters.Contains(target) == inside) continue;
            if (!inside) BringIn(target, _anchor, chunks);
            else if (_chamber.FindOutside([], chunks) is { } spot)
                _hooks.Carry?.Invoke(target, spot, _record.Site.Features.ThroneFeet);
        }
    }

    private void BringIn(IMobTarget fighter, Vector3 anchor, ChunkManager chunks) =>
        _hooks.Carry?.Invoke(fighter, _chamber.FindInside(anchor, TakenBut(fighter), chunks) ?? anchor,
            _record.Site.Features.ThroneFeet);

    private List<Vector3> TakenBut(IMobTarget? newcomer)
    {
        _taken.Clear();
        foreach (var fighter in _fighters)
            if (fighter != newcomer && _chamber.Holds(fighter.Eye)) _taken.Add(fighter.Eye);
        return _taken;
    }

    private static bool CanFight(IMobTarget target) => !target.IsDead && !target.IsFlying;

    // A fighter in flight stays one while in the chamber
    private bool StillFights(IMobTarget fighter, IReadOnlyList<IMobTarget> targets)
    {
        if (fighter.IsDead || (fighter.IsFlying && !_chamber.Holds(fighter.Eye))) return false;
        for (var i = 0; i < targets.Count; i++)
            if (ReferenceEquals(targets[i], fighter)) return true;
        return false;
    }
}
