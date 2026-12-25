using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Scenes;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>What a <see cref="PharaohFight"/> asks of the world round it.</summary>
/// <param name="Stage">Where its scene plays; null for none (the fight then starts at once).</param>
/// <param name="Carry">Puts a player's eye at a point, looking toward another (<see cref="PlayerCarrier.Carry"/>).</param>
/// <param name="PlaySound">Plays a sound group at a point for everybody near it.</param>
internal sealed record PharaohFightHooks(SceneStage? Stage = null, Action<IMobTarget, Vector3, Vector3>? Carry = null,
    Action<string, Vector3>? PlaySound = null);
