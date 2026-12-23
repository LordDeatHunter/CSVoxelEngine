using VoxelEngine.Content.Spells;
using VoxelEngine.Player;

namespace VoxelEngine.Magic;

/// <summary>
/// One cast being carried out: who cast it, the design, each stage's compiled stats, and how many mob hits
/// the cast may still land (<see cref="SpellConfig.MaxHitsPerCast"/>, shared by every stage, burst and
/// chain, so no design can run away). Its bolts in flight hold on to it. Main thread only.
/// </summary>
internal sealed class SpellRun
{
    private readonly SpellStats[] _stats;

    public SpellRun(PlayerContext caster, SpellDesign design)
    {
        Caster = caster;
        Design = design;
        _stats = new SpellStats[design.Stages.Count];
        // Only the stage the caster holds is channeled: a payload stage is delivered once per landing
        for (var i = 0; i < _stats.Length; i++)
            _stats[i] = design.Stages[i].Compile() with { Channeled = i == 0 && design.Stages[0].First(SpellPartKind.Shape)?.Channeled == true };
    }

    /// <summary>Who cast it.</summary>
    public PlayerContext Caster { get; }

    /// <summary>Whether its first stage leaves the caster's staff tip (<see cref="Tip.SpellAim.FromTip"/>) rather than
    /// the eye.</summary>
    public bool LeavesTip { get; init; }

    /// <summary>The spell being cast.</summary>
    public SpellDesign Design { get; }

    /// <summary>The mob hits the cast may still land.</summary>
    public int HitsLeft { get; private set; } = SpellConfig.MaxHitsPerCast;

    /// <summary>The compiled stats of stage <paramref name="stage"/> alone.</summary>
    public SpellStats StatsOf(int stage) => _stats[stage];

    /// <summary>Takes one hit out of the budget; false, taking nothing, once it is spent.</summary>
    public bool TakeHit()
    {
        if (HitsLeft <= 0) return false;
        HitsLeft--;
        return true;
    }
}
