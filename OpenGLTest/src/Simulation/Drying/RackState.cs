using System;
using System.Linq;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Drying;

/// <summary>Live state of one drying rack: its block and what hangs on each peg.</summary>
public sealed class RackState(ushort blockId, DryingProfile profile)
{
    /// <summary>Block id of the rack this entry was registered with.</summary>
    public ushort BlockId { get; } = blockId;

    /// <summary>What the rack dries and where it hangs.</summary>
    public DryingProfile Profile { get; } = profile;

    /// <summary>What hangs on each peg, in the profile's order.</summary>
    public RackPeg[] Pegs { get; } = new RackPeg[profile.PegCount];

    // The air as last looked at, and the seconds until the next look
    internal DryingAir Air;
    internal float NextAirCheck;

    /// <summary>Whether nothing hangs on it.</summary>
    public bool IsEmpty => Pegs.All(p => p.InputId == 0);

    /// <summary>Whether what hangs on the peg is dry; false for a bare one.</summary>
    public bool IsDry(int peg) => Profile.RecipeFor(Pegs[peg].InputId) is { } recipe && Pegs[peg].Seconds >= recipe.Seconds;

    /// <summary>What hangs on the peg now, as an item: the fresh input, its result once dry, 0 for a bare peg.</summary>
    public ushort ItemOn(int peg) => IsDry(peg) ? Profile.RecipeFor(Pegs[peg].InputId)!.ResultId : Pegs[peg].InputId;

    /// <summary>How far the peg nearest to done of those still drying is, 0..1; null when none dries.</summary>
    public float? Progress01()
    {
        float? most = null;
        for (var i = 0; i < Pegs.Length; i++)
            if (Pegs[i].InputId != 0 && !IsDry(i))
                most = MathF.Max(most ?? 0f, Pegs[i].Seconds / Profile.RecipeFor(Pegs[i].InputId)!.Seconds);
        return most;
    }
}
