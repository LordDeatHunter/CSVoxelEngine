using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Heave;
using VoxelEngine.Simulation.Dinosaurs;

namespace VoxelEngine.Particles;

/// <summary>
/// What is seen, heard and felt of a T-rex, played from what the body itself reports (<see cref="TRex.TakeShows"/>), so the
/// authoritative world and a client's mirror show the same with no wire of its own: the ground shakes a little under each of
/// its steps and heaves under its stomp, its roar and its raging breath steam, its fall thuds, and the stones it shook loose
/// crumble where they land. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class TRexEffects(World world, BlockDebrisSystem debris, ChunkManager chunks, GroundHeave heave,
    IReadOnlyList<ThrownProjectile> projectiles)
{
    private readonly ProjectileEnds _rocks = new(ContentRegistry.RequireItem(TRexAttacks.RockItem).Id, projectiles);
    private readonly ushort _rockBlock = ContentRegistry.RequireItem(TRexAttacks.RockItem).ThrowBlockId;
    private float _breathIn;

    /// <summary>One frame of the show, seen from <paramref name="eye"/>.</summary>
    internal void Update(float deltaTime, Vector3 eye)
    {
        _breathIn -= deltaTime;
        var animals = world.Wildlife;
        for (var i = 0; i < animals.Count; i++)
        {
            if (animals[i] is not TRex rex) continue;
            var shows = rex.TakeShows();
            if (Vector3.Distance(rex.Position, eye) > TRexConfig.EffectRangeBlocks) continue;
            if (shows != TRexShows.None) Show(rex, shows, eye);
            if (!rex.IsRaging || rex.IsDying || _breathIn > 0f) continue;
            _breathIn = TRexConfig.RageBreathEverySeconds;
            Breathe(rex, TRexConfig.BreathCount / 2);
        }

        foreach (var rock in _rocks.Take())
        {
            debris.Puff(rock.Position, rock.Position, _rockBlock, TRexConfig.StepDustCount * 2, 3f, 0.13f);
            world.Sounds.PlayAt(SfxLibrary.BoulderBurstGroup, rock.Position);
        }
    }

    private void Show(TRex rex, TRexShows shows, Vector3 eye)
    {
        if (shows.HasFlag(TRexShows.Step))
        {
            Dust(rex.Feet, TRexConfig.StepDustCount, 1.2f);
            Shake(rex.Feet, eye, rex.IsRunning ? TRexConfig.RunStepShake : TRexConfig.StepShake);
            world.Sounds.PlayAt(SfxLibrary.TRexStepGroup, rex.Feet);
        }
        if (shows.HasFlag(TRexShows.Bite))
        {
            Dust(rex.SnoutPoint, TRexConfig.StepDustCount, 1f);
            Shake(rex.SnoutPoint, eye, TRexConfig.BlowShake);
            world.Sounds.PlayAt(SfxLibrary.TRexBiteGroup, rex.SnoutPoint);
        }
        if (shows.HasFlag(TRexShows.Tail)) world.Sounds.PlayAt(SfxLibrary.AntlerSweepGroup, rex.Position);
        if (shows.HasFlag(TRexShows.Stomp))
        {
            heave.Raise(chunks, rex.StompPoint);
            Slam(rex.StompPoint, eye, TRexConfig.StompDustCount, TRexConfig.StompShake);
        }
        if (shows.HasFlag(TRexShows.Ram)) Slam(rex.SnoutPoint, eye, TRexConfig.StompDustCount, TRexConfig.StompShake);
        if (shows.HasFlag(TRexShows.Thud)) Slam(rex.Feet, eye, TRexConfig.ThudDustCount, TRexConfig.ThudShake);
        if (shows.HasFlag(TRexShows.Roar))
        {
            Breathe(rex, TRexConfig.BreathCount);
            Shake(rex.Position, eye, TRexConfig.RoarShake);
            world.Sounds.PlayAt(SfxLibrary.TRexRoarGroup, rex.MouthPoint);
        }
        if (shows.HasFlag(TRexShows.Snore)) world.Sounds.PlayAt(SfxLibrary.TRexSnoreGroup, rex.SnoutPoint);
        if (shows.HasFlag(TRexShows.Stir)) world.Sounds.PlayAt(SfxLibrary.TRexStirGroup, rex.SnoutPoint);
    }

    private void Slam(Vector3 at, Vector3 eye, int dust, float shake)
    {
        Dust(at, dust, 2.4f);
        Shake(at, eye, shake);
        world.Sounds.PlayAt(SfxLibrary.YetiSlamGroup, at);
    }

    // Chips of the very ground there
    private void Dust(Vector3 at, int count, float speed)
    {
        if (GroundDust.TryFindSurface(chunks, at with { Y = MathF.Floor(at.Y) }, 0.4f, out var cell, out var id))
            debris.Puff(at with { Y = cell.Y + 1.05f }, cell, id, count, speed, 0.12f);
    }

    private void Breathe(TRex rex, int count) =>
        debris.Spark(rex.MouthPoint, TRexConfig.BreathColor, 0.5f, count, 2.6f, 0.08f);

    private void Shake(Vector3 at, Vector3 eye, float strength) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, TRexConfig.ShakeNearBlocks, TRexConfig.ShakeRangeBlocks,
            Vector3.Distance(at, eye)));
}
