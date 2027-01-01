namespace VoxelEngine.Entities.PyramidMobs;

/// <summary>What each kind of the pharaoh's marks does to somebody it catches: its raw damage, how it can be blocked (what the
/// khopesh does can be parried, what comes out of the floor or the sun cannot), how it throws them, and the curse or the
/// slowness it leaves (scales of the two effects).</summary>
internal static class PharaohBlows
{
    /// <summary>The blow of <paramref name="kind"/>.</summary>
    public static (int Damage, HitKind Kind, float Speed, float Lift, float Curse, float Slowness) Of(PharaohMarkKind kind) => kind switch
    {
        PharaohMarkKind.Cut => (PharaohMovesConfig.CutDamage, HitKind.Melee, 6f, 2.5f, 0f, 0f),
        PharaohMarkKind.Cleave => (PharaohMovesConfig.CleaveDamage, HitKind.Heavy, 9f, 4f, 0f, 0f),
        PharaohMarkKind.Spin => (PharaohMovesConfig.SpinDamage, HitKind.Heavy, 12f, 4.5f, 0f, 0f),
        PharaohMarkKind.Landing => (PharaohMovesConfig.LandingDamage, HitKind.Heavy, 9f, 5f, 0f, 0f),
        PharaohMarkKind.Crook => (PharaohMovesConfig.CrookDamage, HitKind.Area, 0f, PharaohMovesConfig.PullLift, 0f, 0f),
        PharaohMarkKind.Blade => (PharaohMovesConfig.BladeDamage, HitKind.Heavy, 7f, 3f, 0f, 0f),
        PharaohMarkKind.Obelisk => (PharaohMovesConfig.ObeliskDamage, HitKind.Area, 7f, 7f, 0f, 0f),
        PharaohMarkKind.Beam => (PharaohMovesConfig.BeamDamage, HitKind.Area, 5f, 4f, 0f, 0f),
        PharaohMarkKind.Swarm => (PharaohMovesConfig.SwarmDamage, HitKind.Area, 0f, 0f, 0.5f, 0f),
        PharaohMarkKind.Storm => (PharaohMovesConfig.StormDamage, HitKind.Area, 0f, 0f, 0f, PharaohMovesConfig.StormSlowness),
        _ => (PharaohMovesConfig.JudgmentDamage, HitKind.Area, 6f, 3f, 0f, 0f),
    };
}
