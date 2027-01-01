using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Particles.Splashes;

/// <summary>
/// The live fluid splashes (<see cref="FluidSplash"/>): <see cref="WaterSplash.Track"/> starts one where a body falls into a
/// fluid, <see cref="Update"/> ages them out and <see cref="Rendering.Actors.FluidSplashPass"/> draws them. At
/// <see cref="ParticleConfig.FluidSplashMax"/> the oldest makes room. Cosmetic: never on a headless server. Main thread only.
/// </summary>
internal sealed class FluidSplashSystem
{
    private readonly ParticleRing<FluidSplash> _live = new(ParticleConfig.FluidSplashMax);
    private Vector3 _eye;

    /// <summary>The splashes standing right now, oldest first.</summary>
    public IReadOnlyList<FluidSplash> Splashes => _live;

    /// <summary>A body <paramref name="scale"/> times a player's width fell through <paramref name="surface"/> of the fluid
    /// <paramref name="fluidId"/> at <paramref name="speed"/>: a splash, unless it only waded in or is far off.</summary>
    public void Spawn(ushort fluidId, Vector3 surface, float speed, float scale)
    {
        if (Vector3.DistanceSquared(surface, _eye) > ParticleConfig.FluidSplashReach * ParticleConfig.FluidSplashReach) return;
        if (FluidSplash.Of(fluidId, surface, speed, scale, Random.Shared.NextSingle()) is not { } splash) return;
        if (_live.Count >= ParticleConfig.FluidSplashMax) _live.RemoveAt(0);
        _live.Add(splash);
    }

    /// <summary>Ages every splash.</summary>
    public void Update(float deltaTime, Vector3 eye)
    {
        _eye = eye;
        for (var i = _live.Count - 1; i >= 0; i--)
            if (!_live[i].Update(deltaTime)) _live.RemoveAt(i);
    }
}
