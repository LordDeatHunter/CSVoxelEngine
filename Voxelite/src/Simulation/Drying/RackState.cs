using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Drying;

/// <summary>
/// Live state of one drying rack: its block and what hangs on each peg. It takes one kind of thing at a time, as many as
/// its capacity bears, and a piece whose recipe names a catalyst waits until all of it is rubbed in. A rack from an older
/// save may hold several kinds, or more than fit: they dry and come off like any other, and only nothing more goes on.
/// </summary>
public sealed class RackState(ushort blockId, DryingProfile profile)
{
    /// <summary>Block id of the rack this entry was registered with.</summary>
    public ushort BlockId { get; } = blockId;

    /// <summary>What the rack dries and how it hangs.</summary>
    public DryingProfile Profile { get; } = profile;

    /// <summary>What hangs on each peg, in the order they fill.</summary>
    public RackPeg[] Pegs { get; } = new RackPeg[profile.PegCount];

    // The air as last looked at, and the seconds until the next look
    internal DryingAir Air;
    internal float NextAirCheck;

    /// <summary>Whether nothing hangs on it.</summary>
    public bool IsEmpty => Pegs.All(p => p.InputId == 0);

    /// <summary>What the thing on the peg dries by, or null for a bare one.</summary>
    public DryingRecipe? RecipeOn(int peg) => Profile.RecipeFor(Pegs[peg].InputId);

    /// <summary>Whether what hangs on the peg has all the catalyst it takes, so it dries; false for a bare one.</summary>
    public bool IsStarted(int peg) => RecipeOn(peg) is { } recipe && Pegs[peg].Catalyst >= recipe.CatalystCount;

    /// <summary>Whether what hangs on the peg is dry; false for a bare one.</summary>
    public bool IsDry(int peg) => RecipeOn(peg) is { } recipe && Pegs[peg].Seconds >= recipe.Seconds;

    /// <summary>What hangs on the peg now, as an item: the fresh input, its result once dry, 0 for a bare peg.</summary>
    public ushort ItemOn(int peg) => IsDry(peg) ? RecipeOn(peg)!.ResultId : Pegs[peg].InputId;

    /// <summary>The first peg whose piece still lacks catalyst, -1 when none does.</summary>
    public int NextUnstarted => Array.FindIndex(Pegs, p => Profile.RecipeFor(p.InputId) is { } recipe && p.Catalyst < recipe.CatalystCount);

    /// <summary>How its load hangs: as its one kind does, or on the most pegs for the mixed or overfull load of an older save.</summary>
    public DryingHang Hang
    {
        get
        {
            var last = Array.FindLastIndex(Pegs, p => p.InputId != 0);
            if (last < 0 || Pegs.Any(p => p.InputId != 0 && p.InputId != Pegs[last].InputId)) return Profile.Hangs[^1];
            var fits = Profile.FitsOf(RecipeOn(last)!);
            return last < fits ? Profile.HangFor(fits) : Profile.Hangs[^1];
        }
    }

    /// <summary>How far the peg nearest to done of those drying is, 0..1; null when none dries.</summary>
    public float? Progress01()
    {
        float? most = null;
        for (var i = 0; i < Pegs.Length; i++)
            if (IsStarted(i) && !IsDry(i))
                most = MathF.Max(most ?? 0f, Pegs[i].Seconds / RecipeOn(i)!.Seconds);
        return most;
    }

    /// <summary>Hangs one of <paramref name="itemId"/> on the first bare peg. False when the rack does not dry it, holds
    /// anything else, or holds all of it that fit.</summary>
    internal bool TryHang(ushort itemId)
    {
        if (Profile.RecipeFor(itemId) is not { } recipe || Pegs.Any(p => p.InputId != 0 && p.InputId != itemId)
            || Pegs.Count(p => p.InputId != 0) >= Profile.FitsOf(recipe))
            return false;
        Pegs[Array.FindIndex(Pegs, p => p.InputId == 0)] = new RackPeg(itemId, 0f);
        return true;
    }

    /// <summary>Rubs one of <paramref name="itemId"/> into the first piece that still lacks catalyst; false when none
    /// does, or its recipe takes another one.</summary>
    internal bool TryRub(ushort itemId)
    {
        var peg = NextUnstarted;
        if (peg < 0 || RecipeOn(peg)!.CatalystId != itemId) return false;
        Pegs[peg] = Pegs[peg] with { Catalyst = (byte)(Pegs[peg].Catalyst + 1) };
        return true;
    }

    /// <summary>Takes what hangs on the peg off into <paramref name="output"/>, with the catalyst rubbed into it if it has
    /// not started: from then on that is spent.</summary>
    internal void Take(int peg, List<ushort> output)
    {
        if (RecipeOn(peg) is not { } recipe) return;
        output.Add(ItemOn(peg));
        if (!IsStarted(peg)) output.AddRange(Enumerable.Repeat(recipe.CatalystId, Pegs[peg].Catalyst));
        Pegs[peg] = default;
    }
}
