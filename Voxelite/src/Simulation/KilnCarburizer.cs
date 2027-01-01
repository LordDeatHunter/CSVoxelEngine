using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Simulation;

/// <summary>
/// A smeltery's carburizer (<see cref="CarburizeProfile"/>, PR-6): iron blooms packed with coke in
/// a lit alloy furnace become steel blooms, one pair at a time, only while a bellows keeps the fire in the bloomery's
/// heat band. It runs the bloomery's heat model (<see cref="BloomeryRules"/>): the heat decays, a landing on a bellows
/// at a tuyere adds to it at most once per <see cref="BloomeryConfig.PumpCooldownSeconds"/>, the unit progresses in the
/// band and runs back under it, never losing a bloom. Finished steel blooms wait until an empty hand collects them.
/// A profile with a <see cref="CarburizeProfile.Fitting"/> (the sealed retort) packs nothing until that part is fitted
/// (<see cref="Fitted"/>), and a broken smeltery hands the part back with what it held. GL-free.
/// </summary>
public sealed class KilnCarburizer
{
    /// <summary>Iron blooms packed in.</summary>
    public int Blooms;

    /// <summary>Coke packed in.</summary>
    public int Coke;

    /// <summary>Seconds of good heat the pair carburizing now has had.</summary>
    public float Progress;

    /// <summary>Finished steel blooms waiting to be collected.</summary>
    public int Done;

    /// <summary>The fire's heat, 0..1.</summary>
    public float Heat;

    /// <summary>Seconds until a bellows landing counts again.</summary>
    public float PumpCooldown;

    /// <summary>Whether the profile's part (<see cref="CarburizeProfile.Fitting"/>) is fitted.</summary>
    public bool Fitted;

    /// <summary>Whether it works under <paramref name="profile"/>: its part is fitted, or it needs none.</summary>
    public bool Works(CarburizeProfile profile) => Fitted || profile.Fitting == null;

    /// <summary>Fits the profile's part; false when it needs none or has it already.</summary>
    public bool TryFit(CarburizeProfile profile)
    {
        if (profile.Fitting == null || Fitted) return false;
        Fitted = true;
        return true;
    }

    /// <summary>Whether nothing is packed in or waiting.</summary>
    public bool IsEmpty => Blooms == 0 && Coke == 0 && Done == 0;

    /// <summary>Whether a pair is ready to carburize: a bloom and a coke packed in.</summary>
    public bool HasPair => Blooms > 0 && Coke > 0;

    /// <summary>Packs one <paramref name="itemId"/> in: the profile's input (hot or cold) or carburizer, up to its
    /// cap.</summary>
    public bool TryLoad(ushort itemId, CarburizeProfile profile)
    {
        if (!Works(profile)) return false;
        if (HotMetals.ColdOf(itemId) == profile.InputId && Blooms < profile.Cap)
        {
            Blooms++;
            return true;
        }
        if (itemId == profile.CarburizerId && Coke < profile.Cap)
        {
            Coke++;
            return true;
        }
        return false;
    }

    /// <summary>The fire was lit: it starts at the bloomery's ignition heat.</summary>
    public void Ignite() => Heat = MathF.Max(Heat, BloomeryConfig.IgnitionHeat);

    /// <summary>A landing on a bellows at a tuyere after a fall of <paramref name="fallBlocks"/>; false while the pump
    /// cools down or the fall adds nothing.</summary>
    public bool Press(float fallBlocks)
    {
        var added = BloomeryRules.LandingHeat(fallBlocks);
        if (added <= 0f || PumpCooldown > 0f) return false;
        Heat = BloomeryRules.Pump(Heat, added);
        PumpCooldown = BloomeryConfig.PumpCooldownSeconds;
        return true;
    }

    /// <summary>One step of <paramref name="dt"/> seconds: the heat decays, and while <paramref name="lit"/> with a pair
    /// packed in the unit progresses at <see cref="BloomeryRules.ProgressRate"/> (back under the band, never below 0),
    /// each finished unit spending a bloom and a coke for a steel bloom.</summary>
    public void Tick(float dt, bool lit, CarburizeProfile profile)
    {
        if (dt <= 0f) return;
        PumpCooldown = MathF.Max(0f, PumpCooldown - dt);
        if (!lit)
        {
            Heat = 0f;
            return;
        }
        Heat = BloomeryRules.Decay(Heat, dt);
        if (!HasPair || Done >= BloomeryConfig.MaxStoredOutput) return;
        Progress = MathF.Max(0f, Progress + BloomeryRules.ProgressRate(Heat) * dt);
        while (Progress >= profile.Seconds && HasPair && Done < BloomeryConfig.MaxStoredOutput)
        {
            Progress -= profile.Seconds;
            Blooms--;
            Coke--;
            Done++;
        }
        if (!HasPair) Progress = 0f;
    }

    /// <summary>Hands every finished steel bloom, glowing, to <paramref name="output"/>; false when none waits.</summary>
    public bool TryCollect(List<ushort> output, CarburizeProfile profile)
    {
        if (Done <= 0) return false;
        for (var i = 0; i < Done; i++)
            output.Add(HotMetals.HotOf(profile.ResultId));
        Done = 0;
        return true;
    }

    /// <summary>Takes the iron blooms and coke packed in back out into <paramref name="output"/>, one id per unit; the heat
    /// the pair carburizing now has had is lost.</summary>
    public void TakeInputs(List<ushort> output, CarburizeProfile profile)
    {
        for (var i = 0; i < Blooms; i++) output.Add(profile.InputId);
        for (var i = 0; i < Coke; i++) output.Add(profile.CarburizerId);
        (Blooms, Coke, Progress) = (0, 0, 0f);
    }

    /// <summary>Everything packed in or waiting, one id per unit, and its fitted part: what a broken smeltery drops.
    /// Empties it.</summary>
    public void Spill(List<ushort> output, CarburizeProfile profile)
    {
        if (Fitted && profile.Fitting is { } fitting) output.Add(fitting.ItemId);
        Fitted = false;
        TakeInputs(output, profile);
        TryCollect(output, profile);
    }

    /// <summary>Clamps restored or received numbers into range.</summary>
    public void Clamp(CarburizeProfile? profile)
    {
        var cap = profile?.Cap ?? 0;
        Blooms = Math.Clamp(Blooms, 0, cap);
        Coke = Math.Clamp(Coke, 0, cap);
        Done = Math.Clamp(Done, 0, profile == null ? 0 : BloomeryConfig.MaxStoredOutput);
        Progress = float.IsFinite(Progress) ? Math.Clamp(Progress, 0f, profile?.Seconds ?? 0f) : 0f;
        Heat = float.IsFinite(Heat) ? Math.Clamp(Heat, 0f, 1f) : 0f;
        PumpCooldown = float.IsFinite(PumpCooldown) ? Math.Clamp(PumpCooldown, 0f, BloomeryConfig.PumpCooldownSeconds) : 0f;
    }
}
