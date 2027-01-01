using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Rendering;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// What a tower's end looks and sounds like on this side, read off the clock of its record
/// (<see cref="TowerRecord.DomeSeconds"/>), the simulation's own or a client's mirror of it: the altar's charge, the beam and
/// the dying shimmer as sounds, the lights at the altar and the hit, the sparks that drift off the dissolving film, and what
/// the renderer draws (<see cref="Showing"/>, <see cref="Film"/>), with the trembling that follows
/// (<see cref="Tremor"/>). It shows the same to a viewer of the scene and to whoever stands by. Never built on a headless server. Main thread only.
/// </summary>
internal sealed class TowerDomeEffects(Camera camera, TowerManager towers, WorldSounds sounds, FireParticleSystem fire,
    TowerTremorEffects tremor)
{
    // A tower first seen further on than this keeps the sounds it has missed to itself
    private const float LateSeconds = 0.6f;
    private const float ShakeStrength = 0.45f;
    private const float ShakeNearBlocks = 20f;
    private const float SparkScale = 2.6f;

    private static readonly (float At, string Group)[] Sounds =
    [
        (0.05f, SfxLibrary.AltarChargeGroup),
        (TowerSceneConfig.FireSeconds, SfxLibrary.AltarBeamGroup),
        (TowerSceneConfig.DissolveFromSeconds, SfxLibrary.DomeFadeGroup),
    ];

    private static readonly Vector3 LightLinear = ColorSpace.SrgbToLinear(TowerSceneConfig.LightColor);

    // The sparks' colors: the light's own, a paler and a deeper one
    private static readonly (byte R, byte G, byte B)[] SparkTints = [(140, 236, 255), (196, 246, 255), (92, 190, 246)];

    private readonly List<TowerShow> _showing = [];
    // The clock each show was at a frame ago, by tower
    private readonly Dictionary<(int, int), float> _before = [];
    private float _sparkDebt;

    /// <summary>The towers trembling before their collapse.</summary>
    internal TowerTremorEffects Tremor => tremor;

    /// <summary>The towers whose altar shines right now.</summary>
    internal IReadOnlyList<TowerShow> Showing => _showing;

    /// <summary>The struck forcefield nearest to the eye, for the film's shader. It stays struck when the show is over, so film
    /// whose block is still on its way out is never seen again.</summary>
    internal ForcefieldHit Film { get; private set; } = ForcefieldHit.None;

    internal void Update(float deltaTime)
    {
        tremor.Update(deltaTime);
        _showing.Clear();
        Film = ForcefieldHit.None;
        var nearest = float.MaxValue;
        foreach (var record in towers.Records)
        {
            if (record.DomeSeconds is not { } seconds) continue;
            var dome = TowerDomeShape.Of(record);
            var distance = Vector3.Distance(camera.RenderEye, dome.Hit);
            if (seconds >= TowerSceneConfig.HitSeconds && distance < nearest)
            {
                nearest = distance;
                Film = new ForcefieldHit(dome.Hit, dome.Reach, seconds - TowerSceneConfig.HitSeconds);
            }
            if (record.IsDomeGone)
            {
                _before.Remove(record.Key);
                continue;
            }

            _showing.Add(new TowerShow(dome, seconds));
            var before = _before.TryGetValue(record.Key, out var last) ? last : seconds < LateSeconds ? -1f : seconds;
            _before[record.Key] = seconds;
            Cross(before, seconds, distance);
            ShedSparks(dome, seconds, deltaTime);
        }
    }

    /// <summary>How loud a tower's end is heard from <paramref name="distance"/> blocks off, 0..1.</summary>
    internal static float VolumeAt(float distance)
    {
        var near = 1f - MathUtils.Clamp01((distance - TowerSceneConfig.SoundFullBlocks)
                                          / (TowerSceneConfig.SoundRangeBlocks - TowerSceneConfig.SoundFullBlocks));
        return near * near;
    }

    // What happens at the moments the clock has just passed
    private void Cross(float before, float now, float distance)
    {
        var volume = VolumeAt(distance);
        foreach (var (at, group) in Sounds)
            if (before < at && now >= at && volume > 0f) sounds.Play(group, volume);
        if (before < TowerSceneConfig.HitSeconds && now >= TowerSceneConfig.HitSeconds)
            camera.AddShake(ShakeFalloff.Trauma(ShakeStrength, ShakeNearBlocks, TowerSceneConfig.SoundRangeBlocks, distance));
    }

    // Sparks lift off the film where it is going right now: the front the shader's dissolve has reached
    private void ShedSparks(TowerDomeShape dome, float seconds, float deltaTime)
    {
        var progress = ForcefieldDissolve.Progress(seconds - TowerSceneConfig.HitSeconds);
        if (progress is <= 0f or >= 1f) return;
        _sparkDebt += deltaTime * TowerSceneConfig.SparksPerSecond;
        for (; _sparkDebt >= 1f; _sparkDebt -= 1f)
        {
            var share = (progress - Random.Shared.NextSingle() * TowerSceneConfig.DissolveNoiseShare)
                        / (1f - TowerSceneConfig.DissolveNoiseShare);
            if (share is < 0f or > 1f) continue;
            var (sin, cos) = MathF.SinCos(Random.Shared.NextSingle() * MathF.Tau);
            var at = dome.On(cos, sin, dome.LiftAt(share * dome.Reach));
            var tint = SparkTints[Random.Shared.Next(SparkTints.Length)];
            fire.Add(Random.Shared.Next(3) == 0
                ? FireParticle.Fleck(at, tint, SparkScale, Random.Shared)
                : FireParticle.Glint(at, tint, 0f, Random.Shared, SparkScale));
        }
    }

    /// <summary>Adds the light of the altars and of the struck domes to the world's point lights.</summary>
    internal void AppendLights(List<FireLight> lights)
    {
        foreach (var (dome, seconds) in _showing)
        {
            var altar = TowerBeam.Gathered(seconds);
            if (altar > 0.02f)
                lights.Add(new FireLight(dome.Altar + Vector3.UnitY - FrameLighting.FireLightOffset, LightLinear,
                    TowerSceneConfig.AltarLight * altar));
            var hit = TowerBeam.HitLight(seconds);
            if (hit > 0.02f)
                lights.Add(new FireLight(dome.Hit - Vector3.UnitY * 2f - FrameLighting.FireLightOffset, LightLinear,
                    TowerSceneConfig.HitLight * hit));
        }
    }
}
