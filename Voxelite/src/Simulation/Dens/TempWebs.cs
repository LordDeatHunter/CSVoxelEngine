using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Status;

namespace VoxelEngine.Simulation.Dens;

/// <summary>
/// The webs a webshot bow's arrow strings where it strikes (<see cref="WebShot"/>): real <c>temp_web</c> cells, so a
/// body is held in one like in a cobweb on every side (the local physics and a server's body probes read the block's own
/// <c>movementSpeed</c> and <c>fallSpeed</c>), the crosshair walks through them (<c>targetable</c> false) and a placement
/// takes their cell over (<c>replaceableByPlacement</c>). The authoritative side strings them in the open cells nearest
/// the hit (<see cref="String"/>), slows every mob caught in one but a spider (the <c>slowness</c> effect), and clears
/// each once its life runs out, through the same hooks as any cell write: the raw writer (which marks the save and
/// journals the cell to clients and reports the chunk to the far LOD's scanner), a remesh and the fluids. Each web's cell state byte is its life in
/// quarter seconds, so a client that hears of one (<see cref="NoteCell"/>) knows its life too; both sides keep the list
/// <see cref="Visible"/> the renderer draws, each web off its cell's grid and spreading open as it appears. The lives
/// left ride the station save (<see cref="Capture"/>), so a web saved in a chunk still goes. Main thread only.
/// </summary>
internal sealed class TempWebs
{
    /// <summary>One web as the renderer reads it: its cell, its age and its whole life (seconds).</summary>
    internal readonly record struct View(Vector3 Cell, float Age, float Life);

    private sealed class Web
    {
        public double Born;
        public double Expires;
    }

    private static ushort _webId;

    private readonly ChunkManager _chunks;
    private readonly FluidManager? _fluids;
    private readonly bool _authoritative;
    private readonly Dictionary<(int X, int Y, int Z), Web> _webs = new();
    private readonly List<View> _visible = [];
    private readonly List<(int X, int Y, int Z)> _scratch = [];
    private double _clock;

    /// <summary>The <c>temp_web</c> block's id.</summary>
    internal static ushort WebId => _webId != 0 ? _webId : _webId = ContentRegistry.RequireBlock("temp_web").Id;

    /// <summary>The 0..1 rolls a string's count and spread read. A test seam.</summary>
    internal Func<float> Roll { get; set; } = static () => Random.Shared.NextSingle();

    /// <summary>Where the world refuses a web's block (a garden's rooms, <c>GardenManager.RefusesPlacing</c>).</summary>
    internal Func<int, int, int, ushort, bool> Refused { get; init; } = static (_, _, _, _) => false;

    /// <summary>The webs standing now, for the renderer.</summary>
    internal IReadOnlyList<View> Visible => _visible;

    /// <summary>An authoritative list writing through <paramref name="fluids"/>, or a client's mirror (no fluids,
    /// <paramref name="authoritative"/> false) that only learns of webs as cells.</summary>
    internal TempWebs(ChunkManager chunks, FluidManager? fluids, bool authoritative)
    {
        _chunks = chunks;
        _fluids = fluids;
        _authoritative = authoritative;
    }

    /// <summary>
    /// Strings <paramref name="shot"/>'s webs round <paramref name="at"/> (authoritative only): a rolled count, each in an
    /// open cell (air, or one a placement could take over, never a fluid) within the shot's radius, the nearest first
    /// with a little shuffle. Returns how many it strung.
    /// </summary>
    internal int String(Vector3 at, WebShot shot)
    {
        if (!_authoritative) return 0;
        var count = shot.Min + Math.Min(shot.Max - shot.Min, (int)(Roll() * (shot.Max - shot.Min + 1)));
        var reach = (int)MathF.Ceiling(shot.Radius);
        var candidates = new List<(float Order, (int X, int Y, int Z) Cell)>();
        var cx = MathUtils.FloorToInt(at.X);
        var cy = MathUtils.FloorToInt(at.Y);
        var cz = MathUtils.FloorToInt(at.Z);
        for (var x = cx - reach; x <= cx + reach; x++)
        for (var y = cy - reach; y <= cy + reach; y++)
        for (var z = cz - reach; z <= cz + reach; z++)
        {
            var distance = Vector3.Distance(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), at);
            if (distance > shot.Radius + 0.5f || !Open(x, y, z)) continue;
            candidates.Add((distance + Roll() * 0.75f, (x, y, z)));
        }
        candidates.Sort(static (a, b) => a.Order.CompareTo(b.Order));

        var life = Math.Clamp((int)MathF.Round(shot.Seconds * 4f), 1, byte.MaxValue);
        var strung = 0;
        for (var i = 0; i < candidates.Count && strung < count; i++)
        {
            var (x, y, z) = candidates[i].Cell;
            if (!Write(x, y, z, WebId, (byte)life)) continue;
            _webs[(x, y, z)] = new Web { Born = _clock, Expires = _clock + life / 4.0 };
            strung++;
        }
        RebuildVisible();
        return strung;
    }

    // A cell a web may take: loaded, and air or a non-fluid a placement could take over, no web already and not refused
    private bool Open(int x, int y, int z) =>
        _chunks.TryGetCell(x, y, z, out var id, out var state) && id != WebId
        && (id == BlockType.Air || (!BlockType.IsFluid(id) && BlockType.IsReplaceableByPlacement(id, state)))
        && !Refused(x, y, z, WebId);

    /// <summary>
    /// Ages the webs. Authoritative: clears every web whose life ran out (unless something else took its cell), forgets
    /// one whose cell no longer holds it, and slows every living mob but a spider whose body touches a web
    /// (<paramref name="mobs"/>; a client passes none, its mobs' effects are the server's).
    /// </summary>
    internal void Update(float deltaTime, IReadOnlyList<Mob>? mobs)
    {
        _clock += deltaTime;
        if (_webs.Count == 0)
        {
            _visible.Clear();
            return;
        }

        _scratch.Clear();
        foreach (var (cell, web) in _webs)
        {
            // A web in an unloaded chunk (one a save brought back) waits for its chunk
            if (!_chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _)) continue;
            if (id != WebId || (_authoritative && _clock >= web.Expires)) _scratch.Add(cell);
        }
        foreach (var cell in _scratch)
        {
            if (_authoritative && _chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && id == WebId)
                Write(cell.X, cell.Y, cell.Z, BlockType.Air, 0);
            _webs.Remove(cell);
        }

        if (_authoritative && mobs != null) SlowCaught(mobs);
        RebuildVisible();
    }

    private void SlowCaught(IReadOnlyList<Mob> mobs)
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob is Spider) continue;
            foreach (var cell in _webs.Keys)
            {
                if (!mob.OverlapsBox(new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f), 0.5f)) continue;
                StatusEffects.Apply(mob, "slowness", SpiderDenConfig.TempWebSlownessScale);
                break;
            }
        }
    }

    /// <summary>Seconds a web takes to spread open as it appears, and to draw closed as its life runs out.</summary>
    internal const float SpreadSeconds = 0.3f;
    internal const float CloseSeconds = 0.35f;

    /// <summary>
    /// How big a web is drawn, 0..1 of a cell (a little more mid-spread): it springs open over
    /// <see cref="SpreadSeconds"/> (an ease out past full, settling back) and draws shut over the last
    /// <see cref="CloseSeconds"/> of its <paramref name="life"/>.
    /// </summary>
    internal static float Spread(float age, float life)
    {
        var open = MathUtils.EaseOutBack(MathUtils.Clamp01(age / SpreadSeconds));
        var close = MathUtils.SmoothStep(MathUtils.Clamp01((life - age) / CloseSeconds));
        return MathF.Max(0f, MathF.Min(open, close));
    }

    /// <summary>
    /// The model matrix a web in <paramref name="web"/>'s cell is drawn with (the cobweb's cross model, centered on the
    /// origin): <see cref="Spread"/> in size, turned about the vertical and nudged off its cell's center by its cell's own
    /// hash, so a cluster of them never reads as a grid.
    /// </summary>
    internal static Matrix4x4 Pose(in View web)
    {
        var hash = WorldGen.SplitMix64.Hash((int)web.Cell.X, (int)web.Cell.Z, (int)web.Cell.Y * 0x2F0B3A49);
        var offset = new Vector3(WorldGen.SplitMix64.Unit(hash, 1) - 0.5f, WorldGen.SplitMix64.Unit(hash, 2) - 0.5f,
            WorldGen.SplitMix64.Unit(hash, 3) - 0.5f) * new Vector3(0.36f, 0.24f, 0.36f);
        var yaw = WorldGen.SplitMix64.Unit(hash, 4) * MathF.PI * 0.5f;
        return Matrix4x4.CreateScale(Spread(web.Age, web.Life)) * Matrix4x4.CreateRotationY(yaw)
               * Matrix4x4.CreateTranslation(web.Cell + new Vector3(0.5f) + offset);
    }

    /// <summary>A client's mirror heard cell (x, y, z) became <paramref name="id"/> with <paramref name="state"/>: a new
    /// web starts its spread (its life is its state in quarter seconds), anything else ends one there.</summary>
    internal void NoteCell(int x, int y, int z, ushort id, byte state)
    {
        if (id != WebId)
        {
            if (_webs.Remove((x, y, z))) RebuildVisible();
            return;
        }
        if (_webs.ContainsKey((x, y, z))) return;
        _webs[(x, y, z)] = new Web { Born = _clock, Expires = _clock + Math.Max(1, (int)state) / 4.0 };
        RebuildVisible();
    }

    private void RebuildVisible()
    {
        _visible.Clear();
        foreach (var (cell, web) in _webs)
            _visible.Add(new View(new Vector3(cell.X, cell.Y, cell.Z), (float)(_clock - web.Born),
                (float)(web.Expires - web.Born)));
    }

    // Writes one cell with the edit hooks a non-solid, non-tree cell needs: the raw writer (save and the clients'
    // journal), a remesh over the light radius and the fluids. False for an unloaded cell
    private bool Write(int x, int y, int z, ushort id, byte state)
    {
        var chunk = _chunks.ChunkAt(x, y, z);
        if (chunk == null) return false;
        chunk.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, id, state);
        _chunks.UnmarkPlayerPlaced(x, y, z);
        var cell = new Vector3(x, y, z);
        _chunks.MarkLightDirty(cell, cell);
        _fluids?.ScheduleAround(x, y, z);
        return true;
    }

    /// <summary>The webs still standing and the seconds each has left, for <c>stations.json</c>; null when there are none.</summary>
    internal List<StationSaveData.TempWebData>? Capture()
    {
        if (_webs.Count == 0) return null;
        var saved = new List<StationSaveData.TempWebData>(_webs.Count);
        foreach (var (cell, web) in _webs)
            saved.Add(new StationSaveData.TempWebData
            {
                Cell = [cell.X, cell.Y, cell.Z], SecondsLeft = (float)Math.Max(0.0, web.Expires - _clock),
            });
        return saved;
    }

    /// <summary>Puts back the webs <see cref="Capture"/> saved, each to go once its seconds run out (its cell is
    /// cleared then if it still holds a web); a malformed entry is skipped.</summary>
    internal void Restore(List<StationSaveData.TempWebData>? saved)
    {
        _webs.Clear();
        if (saved == null) return;
        foreach (var web in saved)
            if (web.Cell is { Length: 3 } cell && float.IsFinite(web.SecondsLeft))
                _webs[(cell[0], cell[1], cell[2])] = new Web { Born = _clock, Expires = _clock + Math.Max(0f, web.SecondsLeft) };
        RebuildVisible();
    }
}
