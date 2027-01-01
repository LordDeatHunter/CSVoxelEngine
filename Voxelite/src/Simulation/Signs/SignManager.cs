using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Simulation.Signs;

/// <summary>
/// What is written on the world's signs (blocks with a <c>signFace</c>, <see cref="BlockType.IsSign"/>), keyed by cell, main
/// thread only like the station managers. Only a written sign has an entry: a blank one is just its block. Anyone within
/// reach may rewrite a sign (<see cref="TryWrite"/>); one that is broken or loses its support takes its words with it.
/// Saved in <c>stations.json</c>. Authoritative in singleplayer and on a server; a client holds the server's copy
/// (<see cref="Replace"/>), which is sent whole whenever <see cref="Version"/> moves.
/// </summary>
public sealed class SignManager
{
    private readonly Dictionary<(int X, int Y, int Z), SignWriting> _texts = new();
    private readonly List<(int X, int Y, int Z)> _gone = [];

    /// <summary>What every written sign says, by cell.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), SignWriting> Texts => _texts;

    /// <summary>Moves whenever a sign is written, wiped or lost.</summary>
    public int Version { get; private set; }

    /// <summary>What the sign at the cell says: blank, centered lines when nothing is written there.</summary>
    public SignWriting WritingAt((int X, int Y, int Z) cell) =>
        _texts.TryGetValue(cell, out var writing) ? writing : new SignWriting(SignText.Clean(null), SignAlign.Center);

    /// <summary>Whether a sign stands at the loaded cell.</summary>
    public static bool IsSignAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id] is { IsSign: true };

    /// <summary>
    /// <paramref name="player"/> writes <paramref name="lines"/> (cleaned, <see cref="SignText.Clean"/>), lined up by
    /// <paramref name="align"/>, on the sign at a cell; blank ones wipe it. Refused, changing nothing, for a dead player, a cell out of reach or holding no sign, and
    /// a new sign past <see cref="SignConfig.MaxSigns"/>.
    /// </summary>
    public bool TryWrite(PlayerContext player, ChunkManager chunks, (int X, int Y, int Z) cell, IReadOnlyList<string?> lines,
        SignAlign align = SignAlign.Center)
    {
        if (player.Health?.IsDead == true
            || !ChestAccess.InReach(player.Eye, cell.X, cell.Y, cell.Z, World.InteractionReach)
            || !IsSignAt(chunks, cell))
            return false;
        var clean = SignText.Clean(lines);
        if (SignText.IsBlank(clean))
        {
            NotifyBlockRemoved(cell);
            return true;
        }
        if (!_texts.ContainsKey(cell) && _texts.Count >= SignConfig.MaxSigns) return false;
        _texts[cell] = new SignWriting(clean, align);
        Version++;
        return true;
    }

    /// <summary>The sign at the cell is gone, and its words with it.</summary>
    public void NotifyBlockRemoved((int X, int Y, int Z) cell)
    {
        if (_texts.Remove(cell)) Version++;
    }

    /// <summary>Forgets every written sign whose block went without a break (a blast, lost support); one in an unloaded
    /// chunk is left alone until it is back.</summary>
    public void Update(ChunkManager chunks)
    {
        if (_texts.Count == 0) return;
        _gone.Clear();
        foreach (var cell in _texts.Keys)
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.ById[id] is not { IsSign: true })
                _gone.Add(cell);
        foreach (var cell in _gone) NotifyBlockRemoved(cell);
    }

    /// <summary>Replaces everything with the server's copy.</summary>
    public void Replace(IEnumerable<KeyValuePair<(int X, int Y, int Z), SignWriting>> texts)
    {
        _texts.Clear();
        foreach (var (cell, writing) in texts) _texts[cell] = writing;
        Version++;
    }

    /// <summary>Every written sign, for <c>stations.json</c>.</summary>
    public List<StationSaveData.SignData> Capture() =>
        _texts.Select(entry => new StationSaveData.SignData
        {
            Cell = [entry.Key.X, entry.Key.Y, entry.Key.Z],
            Lines = [.. entry.Value.Lines],
            Align = entry.Value.Align == SignAlign.Center ? null : entry.Value.Align.ToString(),
        }).ToList();

    /// <summary>Adds the saved signs to the empty manager; returns how many entries were dropped (no cell, or nothing
    /// written).</summary>
    public int Restore(IReadOnlyList<StationSaveData.SignData>? saved)
    {
        if (saved == null) return 0;
        var kept = 0;
        foreach (var data in saved.Take(SignConfig.MaxSigns))
        {
            if (data == null || !StationSaveCodec.TryCell(data.Cell, out var cell)) continue;
            var lines = SignText.Clean(data.Lines);
            if (SignText.IsBlank(lines)) continue;
            // An unknown or missing alignment reads as centered
            var known = Enum.TryParse<SignAlign>(data.Align, ignoreCase: true, out var align) && Enum.IsDefined(align);
            _texts[cell] = new SignWriting(lines, known ? align : SignAlign.Center);
            kept++;
        }
        Version++;
        return saved.Count - kept;
    }
}
