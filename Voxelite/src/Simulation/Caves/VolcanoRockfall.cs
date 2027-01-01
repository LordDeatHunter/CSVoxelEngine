using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// What falls on a Magma Elemental's marks, on the authoritative side only (singleplayer and the server): the boulders
/// its smash shakes loose from the chamber's wall and the bombs it lobs (<see cref="MagmaFall"/>, set flying by its
/// <see cref="MagmaFight"/>). Each leaves when its delay has run and flies an arc solved to come down on its mark as
/// the mark strikes (<see cref="LaunchVelocity"/>), as a plain <see cref="ThrownProjectile"/> (a boulder the
/// <c>volcanic_boulder</c> item, a big charred stone cube; a bomb the ashcaller's bolt), so a client mirrors and draws
/// it like any mob missile. It is only the show: the mark's strike does the damage, and takes its boulder or bomb away
/// (<see cref="Land"/>); a fall whose boss died, reset or changed phase is called off (<see cref="Cancel"/>). GL-free,
/// main thread only.
/// </summary>
internal sealed class VolcanoRockfall
{
    /// <summary>The item a boulder flies as.</summary>
    public const string BoulderItem = "volcanic_boulder";

    /// <summary>The item a lobbed bomb flies as.</summary>
    public const string BombItem = "ember_shard";

    // How long past its landing a boulder or bomb may still fly before it is dropped unlanded
    private const float SpareLifeSeconds = 1f;

    private readonly ushort _boulderId = ContentRegistry.RequireItem(BoulderItem).Id;
    private readonly ushort _bombId = ContentRegistry.RequireItem(BombItem).Id;
    private readonly List<Pending> _pending = [];
    private readonly List<Flight> _flights = [];
    private readonly List<ThrownProjectile> _flying = [];

    /// <summary>The boulders and bombs in flight; drawn and mirrored like every mob missile.</summary>
    public IReadOnlyList<ThrownProjectile> Flying => _flying;

    /// <summary>Sets one of <paramref name="owner"/>'s falls flying once its delay has run.</summary>
    public void Drop(MagmaElemental owner, in MagmaFall fall) => _pending.Add(new Pending(owner, fall, fall.Delay));

    /// <summary>The launch velocity that carries a body under <see cref="ThrownProjectile.Gravity"/> from
    /// <paramref name="from"/> to <paramref name="to"/> in <paramref name="seconds"/>.</summary>
    public static Vector3 LaunchVelocity(Vector3 from, Vector3 to, float seconds) =>
        (to - from) / seconds + new Vector3(0f, 0.5f * ThrownProjectile.Gravity * seconds, 0f);

    /// <summary>The mark <paramref name="markId"/> of <paramref name="owner"/> struck: its boulder or bomb is spent.</summary>
    public void Land(MagmaElemental owner, int markId)
    {
        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            if (_flights[i].Owner != owner || _flights[i].MarkId != markId) continue;
            _flying.Remove(_flights[i].Rock);
            _flights.RemoveAt(i);
        }
        for (var i = _pending.Count - 1; i >= 0; i--)
            if (_pending[i].Owner == owner && _pending[i].Fall.MarkId == markId) _pending.RemoveAt(i);
    }

    /// <summary>Calls off everything of <paramref name="owner"/>'s, flying or still to leave.</summary>
    public void Cancel(MagmaElemental owner)
    {
        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            if (_flights[i].Owner != owner) continue;
            _flying.Remove(_flights[i].Rock);
            _flights.RemoveAt(i);
        }
        for (var i = _pending.Count - 1; i >= 0; i--)
            if (_pending[i].Owner == owner) _pending.RemoveAt(i);
    }

    /// <summary>One frame: launches the falls whose moment has come and flies every one. One whose boss is gone, or
    /// that outlived its landing, is dropped.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var pending = _pending[i];
            if (pending.Owner.IsDead || pending.Owner.IsDying)
            {
                _pending.RemoveAt(i);
                continue;
            }
            pending.Delay -= deltaTime;
            _pending[i] = pending;
            if (pending.Delay > 0f) continue;
            Launch(pending.Owner, pending.Fall);
            _pending.RemoveAt(i);
        }

        for (var i = _flights.Count - 1; i >= 0; i--)
        {
            var flight = _flights[i];
            flight.Life -= deltaTime;
            _flights[i] = flight;
            // It falls through whatever it meets: its mark, not its touch, decides where and when it lands
            flight.Rock.Update(deltaTime, chunks, null, out _);
            if (flight.Life > 0f && !flight.Owner.IsDead && !flight.Owner.IsDying) continue;
            _flying.Remove(flight.Rock);
            _flights.RemoveAt(i);
        }
    }

    private void Launch(MagmaElemental owner, in MagmaFall fall)
    {
        var rock = new ThrownProjectile(fall.Bomb ? _bombId : _boulderId, fall.From,
            LaunchVelocity(fall.From, fall.To, fall.Flight), 0f, 1f, lifeSeconds: fall.Flight + SpareLifeSeconds);
        _flying.Add(rock);
        _flights.Add(new Flight(owner, fall.MarkId, rock, fall.Flight + SpareLifeSeconds));
    }

    private struct Pending(MagmaElemental owner, MagmaFall fall, float delay)
    {
        public readonly MagmaElemental Owner = owner;
        public readonly MagmaFall Fall = fall;
        public float Delay = delay;
    }

    private struct Flight(MagmaElemental owner, int markId, ThrownProjectile rock, float life)
    {
        public readonly MagmaElemental Owner = owner;
        public readonly int MarkId = markId;
        public readonly ThrownProjectile Rock = rock;
        public float Life = life;
    }
}
