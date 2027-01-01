using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Sandworms.Moves;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// The ground marks of a sandworm's set pieces (GL-free), each from the phase, its clock and the point and yaw it is laid
/// out from, all of which a client's mirror has: where a leap and a tail come down, the line of a ridge, the closing ring
/// with its gap, the wall a coil will be, the spots of its globs and the mounds its scarabs come out of; the spot a breach has
/// locked on and the one a dive comes down on; and, of a stand, where it rises, the sweep of its venom, where each glob and
/// scarab lands and the strip it bows along. The pools it left lie there as patches of darker sand or of bile.
/// </summary>
public static class SandwormGroundMarks
{
    /// <summary>Appends the marks of <paramref name="worm"/> to <paramref name="into"/>.</summary>
    public static void Collect(Sandworm worm, List<GroundMark> into)
    {
        if (worm.IsDying) return;
        var at = worm.SurfacePoint;
        var blow = JuiceConfig.TelegraphBlowColor;
        switch (worm.Phase)
        {
            case SandwormPhase.Dig when worm.Telegraph > SandwormStandConfig.BreachMarkFrom:
                into.Add(GroundMark.Disc(at, SandwormStandConfig.BreachMarkRadius,
                    MathUtils.InverseLerp(SandwormStandConfig.BreachMarkFrom, 1f, worm.Telegraph), blow));
                break;
            case SandwormPhase.Air when worm.Telegraph > 0f:
                into.Add(GroundMark.Disc(at, SandwormConfig.DiveShockRadius, worm.Telegraph, blow));
                break;
            case SandwormPhase.Rise when worm.PhaseSeconds < SandwormStandConfig.ChurnSeconds:
                into.Add(GroundMark.Disc(at, SandwormStandConfig.MarkRadius, worm.PhaseSeconds / SandwormStandConfig.ChurnSeconds,
                    JuiceConfig.QuicksandColor));
                break;
            case SandwormPhase.Spew when worm.PhaseSeconds < SandwormStandConfig.SpewWindupSeconds:
                into.Add(GroundMark.Cone(at, Toward(worm.SurfaceYaw), SandwormStandConfig.SpewMinReach, SandwormStandConfig.SpewMaxReach,
                    MathUtils.ToRadians(SandwormStandConfig.SpewMarkDegrees), worm.PhaseSeconds / SandwormStandConfig.SpewWindupSeconds,
                    JuiceConfig.VenomColor));
                break;
            case SandwormPhase.Lob:
                for (var i = 0; i < StandMove.GlobsOf(worm.IsEnraged); i++)
                {
                    var lands = StandMove.LobLands(at, worm.AimPoint, i);
                    if (worm.PhaseSeconds < lands)
                        into.Add(GroundMark.Disc(StandMove.LobSpot(at, worm.AimPoint, i), SandwormStandConfig.LobRadius,
                            worm.PhaseSeconds / lands, JuiceConfig.VenomColor));
                }
                break;
            case SandwormPhase.Brood:
                for (var i = 0; i < SandwormStandConfig.BroodScarabs; i++)
                {
                    var lands = SandwormStandConfig.BroodWindupSeconds + i * SandwormStandConfig.BroodEverySeconds
                                + SandwormStandConfig.BroodFlightSeconds;
                    if (worm.PhaseSeconds < lands)
                        into.Add(GroundMark.Disc(ScarabMounds.BroodSpot(at, worm.SurfaceYaw, i), SandwormStandConfig.BroodMarkRadius,
                            worm.PhaseSeconds / lands, JuiceConfig.TelegraphSummonColor));
                }
                break;
            case SandwormPhase.Bow:
                into.Add(GroundMark.Strip(at, Toward(worm.SurfaceYaw), SandwormStandConfig.BowLength, SandwormStandConfig.BowHalfWidth,
                    MathUtils.Clamp01(worm.PhaseSeconds / (SandwormStandConfig.BowWindupSeconds + SandwormStandConfig.BowFallSeconds)), blow));
                break;
            case SandwormPhase.TailSlam when worm.PhaseSeconds < SandwormConfig.TailSlamWindupSeconds:
                into.Add(GroundMark.Disc(at, SandwormConfig.TailSlamRadius, worm.PhaseSeconds / SandwormConfig.TailSlamWindupSeconds, blow));
                break;
            case SandwormPhase.Leap:
                into.Add(GroundMark.Disc(at, SandwormConfig.DiveShockRadius,
                    MathUtils.Clamp01(worm.PhaseSeconds / (SandwormConfig.LeapWindupSeconds + SandwormConfig.LeapFlightSeconds)), blow));
                break;
            case SandwormPhase.Ridge:
                into.Add(GroundMark.Strip(at, Toward(worm.SurfaceYaw), SandwormConfig.RidgeLengthBlocks, SandwormConfig.RidgeRadius,
                    MathUtils.Clamp01(worm.PhaseSeconds * SandwormConfig.RidgeSpeed / SandwormConfig.RidgeLengthBlocks), blow));
                break;
            case SandwormPhase.Ring:
                into.Add(GroundMark.Cone(at, -Toward(worm.SurfaceYaw), 0f, SandwormConfig.RingStartRadius + SandwormConfig.RingRadius,
                    MathF.PI - MathUtils.ToRadians(SandwormConfig.RingGapDegrees * 0.5f),
                    MathUtils.Clamp01(worm.PhaseSeconds / (SandwormConfig.RingSteps * SandwormConfig.RingStepSeconds)), blow));
                break;
            case SandwormPhase.Coil when worm.PhaseSeconds < SandwormConfig.CoilGraceSeconds * 2f:
                into.Add(GroundMark.Ring(at, SandwormConfig.CoilRadiusBlocks - SandwormConfig.HeadRadiusBlocks,
                    SandwormConfig.CoilRadiusBlocks + SandwormConfig.HeadRadiusBlocks,
                    worm.PhaseSeconds / (SandwormConfig.CoilGraceSeconds * 2f), blow));
                break;
            case SandwormPhase.Quicksand:
                for (var i = 0; i < QuicksandMove.GlobsOf(worm.IsEnraged); i++)
                    into.Add(GroundMark.Disc(QuicksandMove.SpotOf(at, worm.SurfaceYaw, i), SandwormConfig.QuicksandRadius,
                        MathUtils.Clamp01(worm.PhaseSeconds / SandwormConfig.QuicksandWindupSeconds), JuiceConfig.QuicksandColor));
                break;
            // Only a call that scarabs answer is telegraphed
            case SandwormPhase.Call when worm.Telegraph > 0f:
                for (var i = 0; i < SandwormConfig.CallScarabs; i++)
                    into.Add(GroundMark.Disc(ScarabMounds.At(at, worm.SurfaceYaw, i), SandwormConfig.CallMoundRadius, worm.Telegraph,
                        JuiceConfig.TelegraphSummonColor));
                break;
        }
    }

    /// <summary>Appends a patch for every one of <paramref name="pools"/>, shrinking as it soaks in.</summary>
    public static void Collect(IReadOnlyList<QuicksandPool> pools, List<GroundMark> into)
    {
        for (var i = 0; i < pools.Count; i++)
            into.Add(GroundMark.Disc(pools[i].Center, pools[i].Radius * pools[i].Strength, 1f,
                pools[i].Kind == SandwormPoolKind.Venom ? JuiceConfig.VenomColor : JuiceConfig.QuicksandColor));
    }

    private static Vector3 Toward(float yaw) => new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
}
