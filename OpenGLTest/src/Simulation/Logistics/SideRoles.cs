using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// Per-side roles (plans/TODO.md P-20): for each of a cell's six sides (<see cref="Faces"/>), whether it pulls items in
/// from the container against it, pushes items out into it, both, or neither. A side nobody set keeps the store's default
/// (<see cref="DefaultRole"/>): a machine's is hopper-like (<see cref="MachineDefault"/>: the top an input, every other
/// side an output), a pipe's delivers (<see cref="PipeDefault"/>). Only the sides set away from their default are stored,
/// saved and sent (the wrench's panel shows them). Main thread only.
/// </summary>
public sealed class SideRoles(Func<int, SideRole> defaults)
{
    /// <summary>The six sides by index, in the mesher's face order (<c>Chunk.CubeFaces</c>): north (-Z), south (+Z), west
    /// (-X), east (+X), up (+Y), down (-Y).</summary>
    public static readonly (int X, int Y, int Z)[] Faces = [(0, 0, -1), (0, 0, 1), (-1, 0, 0), (1, 0, 0), (0, 1, 0), (0, -1, 0)];

    /// <summary>The sides' names, in <see cref="Faces"/> order.</summary>
    public static readonly string[] FaceNames = ["North", "South", "West", "East", "Up", "Down"];

    /// <summary>The index of the top side in <see cref="Faces"/>.</summary>
    public const int Up = 4;

    /// <summary>The side across from <paramref name="face"/>.</summary>
    public static int Opposite(int face) => face ^ 1;

    /// <summary>A machine side nobody set: the top pulls its input in, every other side pushes its output out.</summary>
    public static SideRole MachineDefault(int face) => face == Up ? SideRole.Input : SideRole.Output;

    /// <summary>A pipe side nobody set: it delivers into the container against it and takes nothing out of it.</summary>
    public static SideRole PipeDefault(int face) => SideRole.Output;

    private readonly Dictionary<(int X, int Y, int Z), SideRole[]> _set = new();

    /// <summary>Bumped on every change, so a mirror or a panel can tell it moved on.</summary>
    public int Version { get; private set; }

    /// <summary>A side's role when nobody set it.</summary>
    public SideRole DefaultRole(int face) => defaults(face);

    /// <summary>The role of side <paramref name="face"/> of <paramref name="cell"/>.</summary>
    public SideRole RoleOf((int X, int Y, int Z) cell, int face) =>
        _set.TryGetValue(cell, out var roles) ? roles[face] : DefaultRole(face);

    /// <summary>Whether side <paramref name="face"/> takes items in (an <see cref="SideRole.Input"/> or a
    /// <see cref="SideRole.Both"/> side).</summary>
    public bool Pulls((int X, int Y, int Z) cell, int face) => RoleOf(cell, face) is SideRole.Input or SideRole.Both;

    /// <summary>Whether side <paramref name="face"/> gives items out (an <see cref="SideRole.Output"/> or a
    /// <see cref="SideRole.Both"/> side).</summary>
    public bool Pushes((int X, int Y, int Z) cell, int face) => RoleOf(cell, face) is SideRole.Output or SideRole.Both;

    /// <summary>Sets side <paramref name="face"/> of <paramref name="cell"/> to <paramref name="role"/>; a cell whose every
    /// side is back at its default is forgotten.</summary>
    public void Set((int X, int Y, int Z) cell, int face, SideRole role)
    {
        if ((uint)face >= Faces.Length || role > SideRole.Both) return;
        if (!_set.TryGetValue(cell, out var roles))
        {
            roles = Enumerable.Range(0, Faces.Length).Select(DefaultRole).ToArray();
            _set[cell] = roles;
        }
        roles[face] = role;
        if (IsDefault(roles)) _set.Remove(cell);
        Version++;
    }

    /// <summary>Forgets the roles set on <paramref name="cell"/> (its block is gone).</summary>
    public void Forget((int X, int Y, int Z) cell)
    {
        if (_set.Remove(cell)) Version++;
    }

    /// <summary>The cells with a side set away from its default.</summary>
    public IEnumerable<(int X, int Y, int Z)> Cells => _set.Keys;

    private bool IsDefault(SideRole[] roles)
    {
        for (var face = 0; face < roles.Length; face++)
            if (roles[face] != DefaultRole(face)) return false;
        return true;
    }

    /// <summary>Every cell with a side set, for <c>stations.json</c> (at most <see cref="StationNetCodec.MaxEntries"/>).</summary>
    internal List<StationSaveData.SideRoleData> Capture() => _set
        .Take(StationNetCodec.MaxEntries)
        .Select(pair => new StationSaveData.SideRoleData
        {
            Cell = [pair.Key.X, pair.Key.Y, pair.Key.Z],
            Roles = pair.Value.Select(r => (int)r).ToArray(),
        })
        .ToList();

    /// <summary>Adds the roles saved by <see cref="Capture"/>; an entry with a bad cell or roles is dropped. Returns how
    /// many were dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.SideRoleData>? saved)
    {
        if (saved == null) return 0;
        var skipped = 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell) || data.Roles is not { Length: 6 } roles
                || roles.Any(r => r < 0 || r > (int)SideRole.Both))
            {
                skipped++;
                continue;
            }
            for (var face = 0; face < Faces.Length; face++)
                Set(cell, face, (SideRole)roles[face]);
        }
        return skipped;
    }

    /// <summary>Writes every cell with a side set (at most <see cref="StationNetCodec.MaxEntries"/>), for the station
    /// snapshot: what a client's wrench panel shows.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var count = Math.Min(_set.Count, StationNetCodec.MaxEntries);
        writer.Write(count);
        foreach (var ((x, y, z), roles) in _set.Take(count))
        {
            StationNetCodec.WriteCell(writer, x, y, z);
            foreach (var role in roles) writer.Write((byte)role);
        }
    }

    /// <summary>Replaces the roles with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        var count = StationNetCodec.ReadCount(reader);
        var read = new Dictionary<(int X, int Y, int Z), SideRole[]>(count);
        for (var i = 0; i < count; i++)
        {
            var cell = StationNetCodec.ReadCell(reader);
            var roles = new SideRole[Faces.Length];
            for (var face = 0; face < roles.Length; face++)
            {
                var role = reader.ReadByte();
                if (role > (byte)SideRole.Both) throw new System.IO.InvalidDataException($"unknown side role {role}");
                roles[face] = (SideRole)role;
            }
            read[cell] = roles;
        }
        if (read.Count == _set.Count && read.All(pair => _set.TryGetValue(pair.Key, out var had) && had.SequenceEqual(pair.Value)))
            return;
        _set.Clear();
        foreach (var (cell, roles) in read) _set[cell] = roles;
        Version++;
    }
}
