using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Juice;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// What a tower's roof altar shows, from its record alone (<see cref="TowerRecord.AltarState"/>, the simulation's own or a
/// client's mirror of it). Dormant: pale motes, and once every floor is open eight stone tablets round it whose signs glow in
/// turn. In ritual: the stages of <see cref="AltarRitual"/> over the ritual's real time, with a rumble. As it turns Awake:
/// the king's arrival, a flash, a ring and a wave over the roof, souls let go and the tablets broken. The clock is the
/// record's where it counts (the authoritative side) and this side's own on a mirror, which is told only that a ritual runs.
/// Never built on a headless server. Main thread only.
/// </summary>
internal sealed class AltarRitualEffects(World world, SpriteParticleSystem sprites)
{
    private static readonly Vector3 LightLinear = ColorSpace.SrgbToLinear(AltarRitualConfig.LightColor);

    private readonly Dictionary<(int, int), Show> _shows = [];
    private readonly List<FireLight> _lights = [];

    /// <summary>Plays one frame of every altar within <see cref="MobConfig.SkeletonKingRitualEffectRangeBlocks"/> of the eye.</summary>
    internal void Update(float deltaTime)
    {
        _lights.Clear();
        var eye = world.Camera.RenderEye;
        foreach (var record in world.Landmarks.Towers.Records)
        {
            var (x, y, z) = record.AltarCell;
            var top = new Vector3(x + 0.5f, y + 1f, z + 0.5f);
            var distance = Vector3.Distance(top, eye);
            if (distance > MobConfig.SkeletonKingRitualEffectRangeBlocks)
            {
                _shows.Remove(record.Key);
                continue;
            }
            if (!_shows.TryGetValue(record.Key, out var show))
                _shows[record.Key] = show = new Show { State = record.AltarState };
            var before = show.State;
            show.State = record.AltarState;
            show.Time += deltaTime;

            switch (record.AltarState)
            {
                case TowerAltarState.Dormant:
                    show.Clock = 0f;
                    show.SignsLit = 0;
                    if (distance <= AltarRitualConfig.IdleRangeBlocks) Wait(record, show, top, deltaTime);
                    break;
                case TowerAltarState.Ritual:
                    show.Clock = record.RitualLeft > 0f
                        ? MobConfig.SkeletonKingRitualSeconds - record.RitualLeft
                        : show.Clock + deltaTime;
                    Perform(record, show, top, distance, deltaTime);
                    break;
                case TowerAltarState.Awake when before == TowerAltarState.Ritual:
                    Arrive(show, top, distance);
                    break;
            }
            if (show.Fading > 0f) Fade(show, top, deltaTime);
        }
    }

    /// <summary>Adds the light of the altars at work to the world's point lights.</summary>
    internal void AppendLights(List<FireLight> lights) => lights.AddRange(_lights);

    // A dormant altar: motes over it, and its tablets once nothing seals it
    private void Wait(TowerRecord record, Show show, Vector3 top, float deltaTime)
    {
        for (var n = Owed(ref show.MoteDebt, AltarRitualConfig.IdleMotesPerSecond, deltaTime); n > 0; n--)
            sprites.Puff("soul_mote", top + new Vector3(0f, 0.4f, 0f), 1, AltarRitualConfig.IdleMoteSpread);
        if (TowerRules.AltarVerdictOf(record) != AltarVerdict.Begin) return;
        show.Angle += AltarRitualConfig.IdleTurnsPerSecond * MathF.Tau * deltaTime;
        for (var i = 0; i < AltarRitualConfig.Tablets; i++)
        {
            var turn = show.Time * AltarRitualConfig.IdleSignTurnsPerSecond - i / (float)AltarRitualConfig.Tablets;
            var glow = MathF.Max(0f, MathF.Cos(turn * MathF.Tau));
            ShowTablet(show, top, i, AltarRitualConfig.TabletIdleLift, glow * glow * glow * AltarRitualConfig.IdleSignLight);
        }
    }

    // The ritual's stages at the clock's share of its time
    private void Perform(TowerRecord record, Show show, Vector3 top, float distance, float deltaTime)
    {
        var progress = MathUtils.Clamp01(show.Clock / MobConfig.SkeletonKingRitualSeconds);
        show.Angle += AltarRitual.TurnsPerSecond(progress) * MathF.Tau * deltaTime;
        var lift = MathUtils.Lerp(AltarRitualConfig.TabletIdleLift, AltarRitualConfig.TabletRitualLift,
            AltarRitual.Lifted(progress));
        for (var i = 0; i < AltarRitualConfig.Tablets; i++)
            ShowTablet(show, top, i, lift, AltarRitual.SignLight(i, progress));

        var lit = AltarRitual.SignsLit(progress);
        for (; show.SignsLit < lit; show.SignsLit++)
            sprites.Puff("soul_mote", TabletAt(show, top, show.SignsLit, lift), 3, 0.7f);
        ShowHalo(show, top + new Vector3(0f, lift, 0f), lit);
        // The seal is whole by the time the column rises out of it
        var drawn = MathUtils.Clamp01(progress / AltarRitualConfig.ColumnFrom);
        var frames = SpriteParticleRegistry.Require("ritual_seal").Frames;
        sprites.Show("ritual_seal", top + new Vector3(0f, 0.02f, 0f), Math.Min((int)(drawn * frames), frames - 1), 1f,
            -Vector3.UnitZ, Vector3.UnitX);
        ShowColumn(show, top, AltarRitual.Column(progress), 1f);
        Gather(record, show, top, AltarRitual.Gathering(progress), deltaTime);

        var light = AltarRitual.Light(progress);
        if (light > 0.01f)
            AddLight(top + new Vector3(0f, 1f + light, 0f), light * AltarRitualConfig.LightStrength);
        show.ShakeClock += deltaTime;
        if (show.ShakeClock < MobConfig.SkeletonKingRitualShakePulseSeconds) return;
        show.ShakeClock = 0f;
        Shake(MobConfig.SkeletonKingRitualShakeStrength * (0.6f + 0.6f * progress), distance);
    }

    // Splinters of bone and souls set out from all round the roof and wind in to the altar
    private void Gather(TowerRecord record, Show show, Vector3 top, float share, float deltaTime)
    {
        var rim = MathF.Min(record.OuterRadius - 1f, AltarRitualConfig.GatherRadiusMax);
        for (var n = Owed(ref show.BoneDebt, AltarRitualConfig.BonesPerSecond * share, deltaTime); n > 0; n--)
            sprites.Draw("bone_dust", Inward(top, rim, -0.3f, 0.9f));
        for (var n = Owed(ref show.SoulDebt, AltarRitualConfig.SoulsPerSecond * share, deltaTime); n > 0; n--)
            sprites.Draw("soul_wisp", Inward(top, rim, 0.4f, 2.6f));
    }

    private static SpiralPath Inward(Vector3 top, float rim, float lowest, float highest)
    {
        var random = Random.Shared;
        return new SpiralPath(top, rim * (0.7f + 0.3f * random.NextSingle()), 0.15f,
            MathUtils.Lerp(lowest, highest, random.NextSingle()), 0.3f + 0.9f * random.NextSingle(),
            random.NextSingle() * MathF.Tau, AltarRitualConfig.GatherTurns);
    }

    // The king stands on the altar: everything the ritual gathered goes out over the roof
    private void Arrive(Show show, Vector3 top, float distance)
    {
        show.Fading = AltarRitualConfig.ArrivalFadeSeconds;
        sprites.Puff("soul_flare", top + new Vector3(0f, 1.2f, 0f), 1, 0f);
        // Just over the dais, whose bricks are level with the altar's top
        var low = top + new Vector3(0f, 0.05f, 0f);
        for (var quarter = 0; quarter < 4; quarter++)
        {
            var (right, up) = Quarter(quarter * MathF.PI * 0.5f);
            sprites.Lay("ritual_shock", low + right + up, up, right);
        }
        for (var i = 0; i < AltarRitualConfig.WaveBlocks; i++)
        {
            var (outward, along) = Quarter(i * MathF.Tau / AltarRitualConfig.WaveBlocks);
            sprites.Lay("ritual_wave", low + outward * AltarRitualConfig.WaveRadius, outward, along,
                outward * AltarRitualConfig.WaveSpeed);
        }
        var random = Random.Shared;
        for (var i = 0; i < AltarRitualConfig.ArrivalSouls; i++)
        {
            var (outward, _) = Quarter((i + random.NextSingle()) * MathF.Tau / AltarRitualConfig.ArrivalSouls);
            sprites.Throw("soul_wisp", top + outward * 0.6f + new Vector3(0f, 0.8f, 0f),
                (outward + new Vector3(0f, 0.4f + 0.8f * random.NextSingle(), 0f)) * AltarRitualConfig.ArrivalSoulSpeed);
        }
        for (var i = 0; i < AltarRitualConfig.ArrivalBones; i++)
        {
            var (outward, _) = Quarter(random.NextSingle() * MathF.Tau);
            sprites.Throw("bone_dust", top + new Vector3(0f, 0.3f, 0f),
                (outward * random.NextSingle() + new Vector3(0f, 0.5f + 0.5f * random.NextSingle(), 0f))
                * AltarRitualConfig.ArrivalBoneSpeed);
        }
        for (var i = 0; i < AltarRitualConfig.Tablets; i++)
        {
            var at = TabletAt(show, top, i, AltarRitualConfig.TabletRitualLift);
            sprites.Puff("flint_chip", at, AltarRitualConfig.ChipsPerTablet, 0.6f, AltarRitualConfig.TabletTint);
            sprites.Puff("soul_mote", at, 1, 0f);
        }
        Shake(AltarRitualConfig.ArrivalShakeStrength, distance);
    }

    // The column thins out and the light dies down behind the king
    private void Fade(Show show, Vector3 top, float deltaTime)
    {
        show.Fading -= deltaTime;
        var left = MathUtils.Clamp01(show.Fading / AltarRitualConfig.ArrivalFadeSeconds);
        ShowColumn(show, top, 1f, left * left);
        if (left > 0.01f) AddLight(top + new Vector3(0f, 2f, 0f), left * AltarRitualConfig.ArrivalLight);
    }

    private void ShowTablet(Show show, Vector3 top, int index, float lift, float light)
    {
        var at = TabletAt(show, top, index, lift);
        sprites.Show("ritual_tablet", at, index, 1f, Vector3.UnitY);
        sprites.Show("ritual_rune", at, index, light, Vector3.UnitY);
    }

    private static Vector3 TabletAt(Show show, Vector3 top, int index, float lift)
    {
        var (sin, cos) = MathF.SinCos(show.Angle + index * MathF.Tau / AltarRitualConfig.Tablets);
        return top + new Vector3(cos * AltarRitualConfig.TabletRadius,
            lift + AltarRitualConfig.TabletBob * MathF.Sin(show.Time * 1.7f + index * 2.4f),
            sin * AltarRitualConfig.TabletRadius);
    }

    // The circle through the tablets, its four quarters drawn in as the signs light (the strip's first four frames) and
    // then running with beads (the rest, a loop)
    private void ShowHalo(Show show, Vector3 center, int lit)
    {
        if (lit == 0) return;
        const int drawnIn = 4;
        var loop = SpriteParticleRegistry.Require("ritual_halo").Frames - drawnIn;
        var frame = lit < AltarRitualConfig.Tablets
            ? lit * drawnIn / AltarRitualConfig.Tablets
            : drawnIn + (int)(show.Time * 10f) % loop;
        for (var quarter = 0; quarter < 4; quarter++)
        {
            var (right, up) = Quarter(show.Angle + quarter * MathF.PI * 0.5f);
            sprites.Show("ritual_halo", center + right + up, frame, 0.8f, up, right);
        }
    }

    // The column's blocks from the altar's top up, the last one coming in as it grows
    private void ShowColumn(Show show, Vector3 top, float share, float alpha)
    {
        var height = share * AltarRitualConfig.ColumnBlocks;
        for (var block = 0; block < height; block++)
            sprites.Show("soul_column", top + new Vector3(0f, block + 0.5f, 0f), (int)(show.Time * 20f),
                alpha * MathUtils.Clamp01(height - block), Vector3.UnitY);
    }

    // The two level axes of a quad whose lower left corner is a circle's middle, turned by an angle: the first points
    // out from the middle, the second a quarter turn on
    private static (Vector3 Out, Vector3 On) Quarter(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return (new Vector3(cos, 0f, sin), new Vector3(-sin, 0f, cos));
    }

    private void AddLight(Vector3 at, float strength) =>
        _lights.Add(new FireLight(at - FrameLighting.FireLightOffset, LightLinear, strength));

    private void Shake(float strength, float distance) =>
        world.Camera.AddShake(ShakeFalloff.Trauma(strength, MobConfig.SkeletonKingRitualShakeNearBlocks,
            MobConfig.SkeletonKingRitualEffectRangeBlocks, distance));

    // How many whole particles a rate owes this frame; the debt keeps the rest
    private static int Owed(ref float debt, float perSecond, float deltaTime)
    {
        debt += perSecond * deltaTime;
        var owed = (int)debt;
        debt -= owed;
        return owed;
    }

    // One altar in range: the state it was last seen in and where its show has got to
    private sealed class Show
    {
        internal TowerAltarState State;
        internal float Time;
        internal float Clock;
        internal float Angle;
        internal float ShakeClock;
        internal float Fading;
        internal int SignsLit;
        internal float MoteDebt;
        internal float BoneDebt;
        internal float SoulDebt;
    }
}
