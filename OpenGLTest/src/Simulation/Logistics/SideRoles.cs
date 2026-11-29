using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The per-side roles of the machines (plans/TODO.md P-20): for each of a cell's six sides (<see cref="Faces"/>), whether
/// the machine pulls its input from the container against it, pushes its output into it, both, or neither. A side nobody
/// set keeps its default, hopper-like: the top is an input and every other side an output (<see cref="DefaultRole"/>).
/// Only the sides set away from their default are stored and saved. Main thread only.
/// </summary>
public sealed class SideRoles
{
    /// <summary>The six sides by index: east (+X), west (-X), up (+Y), down (-Y), south (+Z), north (-Z).</summary>
    public static readonly (int X, int Y, int Z)[] Faces = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

    /// <summary>The index of the top side in <see cref="Faces"/>.</summary>
    public const int Up = 2;

    private readonly Dictionary<(int X, int Y, int Z), SideRole[]> _set = new();

    /// <summary>A side's role when nobody set it: the top is an input, every other side an output.</summary>
    public static SideRole DefaultRole(int face) => face == Up ? SideRole.Input : SideRole.Output;

    /// <summary>The role of side <paramref name="face"/> of the machine at <paramref name="cell"/>.</summary>
    public SideRole RoleOf((int X, int Y, int Z) cell, int face) =>
        _set.TryGetValue(cell, out var roles) ? roles[face] : DefaultRole(face);

    /// <summary>Whether side <paramref name="face"/> takes input (an <see cref="SideRole.Input"/> or a
    /// <see cref="SideRole.Both"/> side).</summary>
    public bool Pulls((int X, int Y, int Z) cell, int face) => RoleOf(cell, face) is SideRole.Input or SideRole.Both;

    /// <summary>Whether side <paramref name="face"/> gives output (an <see cref="SideRole.Output"/> or a
    /// <see cref="SideRole.Both"/> side).</summary>
    public bool Pushes((int X, int Y, int Z) cell, int face) => RoleOf(cell, face) is SideRole.Output or SideRole.Both;

    /// <summary>Sets side <paramref name="face"/> of the machine at <paramref name="cell"/> to <paramref name="role"/>; a
    /// cell whose every side is back at its default is forgotten.</summary>
    public void Set((int X, int Y, int Z) cell, int face, SideRole role)
    {
        if ((uint)face >= Faces.Length) return;
        if (!_set.TryGetValue(cell, out var roles))
        {
            roles = Enumerable.Range(0, Faces.Length).Select(DefaultRole).ToArray();
            _set[cell] = roles;
        }
        roles[face] = role;
        if (IsDefault(roles)) _set.Remove(cell);
    }

    /// <summary>Forgets the roles set on <paramref name="cell"/> (its block is gone).</summary>
    public void Forget((int X, int Y, int Z) cell) => _set.Remove(cell);

    /// <summary>The cells with a side set away from its default.</summary>
    public IEnumerable<(int X, int Y, int Z)> Cells => _set.Keys;

    private static bool IsDefault(SideRole[] roles)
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
}
