using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// The room a chamber's landforms are placed in: its main dome's floor and roof, its random stream, and the floor still
/// free. A form claims a disc of floor (or roof) when placed, and a spot is free only off the passages' lanes into the
/// room (every passage of the site, the ones its neighbors own included, rebuilt from the same pure rule), off the clear
/// patches the room keeps open, off a sinkhole's shaft and off any lower floor a satellite dome opens, so no form seals
/// a way in or a drop, stands on air or crowds another. Each theme works round its own focus on the floor, so a big room
/// reads as parts of different character.
/// </summary>
internal sealed class FormRoom
{
    private readonly List<ChamberForm> _forms;
    private readonly List<ChamberShaft> _shafts;
    private readonly List<ChamberDome> _domes;
    private readonly List<ChamberPassage> _lanes = [];
    private readonly List<(float X, float Z, float R)> _floorTaken = [];
    private readonly List<(float X, float Z, float R)> _roofTaken = [];
    private readonly List<(float X, float Z, float R)> _clear = [];
    private int _themes;

    public FormRoom(ChamberDome main, ChamberBox box, SplitMix64 rng, List<ChamberForm> forms, List<ChamberShaft> shafts,
        List<ChamberDome> domes)
    {
        Main = main;
        Box = box;
        Rng = rng;
        _forms = forms;
        _shafts = shafts;
        _domes = domes;
        AddLanes();
        // The clear patches: open floor a big room keeps, so it reads as a room and not a thicket
        var patches = main.Rx < ChamberFormConfig.ClearPatchRadius ? 0 : main.Rx < 30f ? 1 : 2;
        for (var i = 0; i < patches; i++)
        {
            var (x, z) = Point(0.15f, 0.6f);
            _clear.Add((x, z, main.Rz * Rng.NextFloat(0.16f, 0.26f)));
        }
    }

    public ChamberDome Main { get; }
    public ChamberBox Box { get; }
    public SplitMix64 Rng { get; }

    /// <summary>The domes the room carves (satellites and a sinkhole's lower room join the main one).</summary>
    public List<ChamberDome> Domes => _domes;

    /// <summary>The main dome's floor area, blocks squared.</summary>
    public float Area => MathF.PI * Main.Rx * Main.Rz;

    /// <summary>The focus of the theme being placed: a point on the floor and how far round it its forms spread.</summary>
    public (float X, float Z, float Spread) Focus { get; private set; }

    /// <summary>How many forms a theme of <paramref name="density"/> gets on this floor: more the bigger the room.</summary>
    public int Count(float density, int min) =>
        Math.Clamp((int)MathF.Round(Area / ChamberFormConfig.FormArea * density), min, ChamberFormConfig.MaxFormsPerTheme);

    /// <summary>Moves on to the next theme: a new focus, the themes spread round the room by the golden angle.</summary>
    public void NextTheme()
    {
        var angle = Rng.NextFloat() * 0.6f + _themes * 2.39996f;
        var share = _themes == 0 ? Rng.NextFloat(0f, 0.35f) : Rng.NextFloat(0.3f, 0.55f);
        var (x, z) = AtShare(angle, share);
        Focus = (x, z, MathF.Max(0.45f, 1.1f - 0.12f * _themes));
        _themes++;
    }

    /// <summary>The floor point at heading <paramref name="angle"/> and share <paramref name="share"/> of the main radius.</summary>
    public (float X, float Z) AtShare(float angle, float share)
    {
        var u = MathF.Cos(angle) * share * Main.Rx;
        var v = MathF.Sin(angle) * share * Main.Rz;
        return (Main.X + u * Main.Cos - v * Main.Sin, Main.Z + u * Main.Sin + v * Main.Cos);
    }

    /// <summary>A point on the main dome's floor between two shares of its radius, at a random heading.</summary>
    public (float X, float Z) Point(float inner, float outer)
    {
        var angle = Rng.NextFloat() * MathF.Tau;
        return AtShare(angle, MathF.Sqrt(Rng.NextFloat(inner * inner, outer * outer)));
    }

    /// <summary>A point near the current focus: within its spread of the main radius round it.</summary>
    public (float X, float Z) NearFocus()
    {
        var angle = Rng.NextFloat() * MathF.Tau;
        var r = MathF.Sqrt(Rng.NextFloat()) * Focus.Spread * Main.Rz * 0.6f;
        return (Focus.X + MathF.Cos(angle) * r, Focus.Z + MathF.Sin(angle) * r);
    }

    /// <summary>The share of the main radius (x, z) lies at: 1 on the dome's foot.</summary>
    public float ShareAt(float x, float z)
    {
        var dx = x - Main.X;
        var dz = z - Main.Z;
        var u = (dx * Main.Cos + dz * Main.Sin) / Main.Rx;
        var v = (dz * Main.Cos - dx * Main.Sin) / Main.Rz;
        return MathF.Sqrt(u * u + v * v);
    }

    /// <summary>The main dome's floor under (x, z), before the roll and the scree.</summary>
    public float FloorAt(float x, float z) => Main.FloorAt(x, z);

    /// <summary>The main dome's roof over (x, z), its lean included; the floor where (x, z) lies outside it.</summary>
    public float RoofAt(float x, float z)
    {
        var h = 0f;
        for (var i = 0; i < 4; i++)
        {
            var dx = x - Main.X - Main.LeanX * h;
            var dz = z - Main.Z - Main.LeanZ * h;
            var u = (dx * Main.Cos + dz * Main.Sin) / Main.Rx;
            var v = (dz * Main.Cos - dx * Main.Sin) / Main.Rz;
            h = Main.Height * MathF.Sqrt(MathF.Max(0f, 1f - u * u - v * v));
        }
        return Main.FloorY + h;
    }

    /// <summary>The height from floor to roof at (x, z).</summary>
    public float SpanAt(float x, float z) => RoofAt(x, z) - FloorAt(x, z);

    /// <summary>
    /// Whether a floor form of <paramref name="radius"/> may stand at (x, z): inside the main dome
    /// (<paramref name="wall"/> its largest share of the radius), clear of the lanes, the clear patches, the shafts, the
    /// lower floors and every form already standing, with <paramref name="gap"/> to walk between.
    /// Inside <paramref name="openLanes"/> of the radius the lanes do not count (a form one can walk round).
    /// </summary>
    public bool FloorFree(float x, float z, float radius, float wall = 0.9f, float gap = 1.5f, float openLanes = 0f)
    {
        var share = ShareAt(x, z);
        if (share + radius / Main.Rz > wall) return false;
        if (share >= openLanes && OnLane(x, z, radius * 0.7f + 0.5f)) return false;
        if (Overlaps(_clear, x, z, radius)) return false;
        if (Overlaps(_floorTaken, x, z, radius + gap)) return false;
        return !OverLowerFloor(x, z, radius);
    }

    /// <summary>Whether a roof form of <paramref name="radius"/> may hang at (x, z) (it may hang over a clear patch).</summary>
    public bool RoofFree(float x, float z, float radius, float gap = 1.5f) =>
        ShareAt(x, z) < 0.85f && !Overlaps(_roofTaken, x, z, radius + gap) && !OnLane(x, z, radius);

    /// <summary>Tries a few spots near the focus (or anywhere between the shares) for a floor form; false if none is free.</summary>
    public bool TryFloorSpot(float radius, out float x, out float z, bool nearFocus = true, float inner = 0f, float outer = 0.85f)
    {
        for (var i = 0; i < 24; i++)
        {
            (x, z) = nearFocus && i < 12 ? NearFocus() : Point(inner, outer);
            if (FloorFree(x, z, radius)) return true;
        }
        x = z = 0f;
        return false;
    }

    /// <summary>Claims a disc of floor.</summary>
    public void TakeFloor(float x, float z, float radius) => _floorTaken.Add((x, z, radius));

    /// <summary>Claims a disc of roof.</summary>
    public void TakeRoof(float x, float z, float radius) => _roofTaken.Add((x, z, radius));

    /// <summary>Whether (x, z) lies within <paramref name="margin"/> of a sinkhole's shaft.</summary>
    public bool NearShaft(float x, float z, float margin)
    {
        foreach (var s in _shafts)
        {
            var r = s.Radius * 1.3f + margin + MathF.Abs(s.TopY - s.BottomY) * MathF.Max(MathF.Abs(s.DriftX), MathF.Abs(s.DriftZ));
            if ((x - s.X) * (x - s.X) + (z - s.Z) * (z - s.Z) < r * r) return true;
        }
        return false;
    }

    /// <summary>Adds a sinkhole's shaft and its lower room, which every later form keeps clear of.</summary>
    public void AddDrop(ChamberShaft shaft, ChamberDome lower)
    {
        _domes.Add(lower);
        _shafts.Add(shaft);
    }

    /// <summary>Adds one more shaft to a drop already dug (a rift's).</summary>
    public void AddShaft(ChamberShaft shaft) => _shafts.Add(shaft);

    /// <summary>The shafts dug so far.</summary>
    public IReadOnlyList<ChamberShaft> Shafts => _shafts;

    /// <summary>
    /// Whether (x, y, z) lies in rock at least <paramref name="margin"/> past every dome and shaft before the warp, so a
    /// form running there is buried whatever the warp and the wall noise do.
    /// </summary>
    public bool Buried(float x, float y, float z, float margin)
    {
        foreach (var d in _domes)
            if (d.Distance(x, y, z, 0f, out _) < margin) return false;
        foreach (var s in _shafts)
            if (s.Distance(x, y, z, out _) < margin) return false;
        return true;
    }

    /// <summary>A rooted form's box: its own footprint, the chamber's height.</summary>
    public ChamberBox Column(float x, float z, float radius) => new(
        (int)MathF.Floor(x - radius), Box.MinY, (int)MathF.Floor(z - radius),
        (int)MathF.Ceiling(x + radius), Box.MaxY, (int)MathF.Ceiling(z + radius));

    /// <summary>Keeps a form whose box meets the chamber's.</summary>
    public void Add(ChamberForm form)
    {
        if (form.Bounds.Intersects(Box)) _forms.Add(form);
    }

    /// <summary>
    /// In a room from <see cref="ChamberFormConfig.BareQuarterRadius"/>, puts something in every quarter of the floor
    /// that holds no form yet: a pair of spires, or a heap with a knoll, so no view across the room is empty.
    /// </summary>
    public void FillBareQuarters()
    {
        if (Main.Rx < ChamberFormConfig.BareQuarterRadius) return;
        Span<bool> held = stackalloc bool[4];
        foreach (var (x, z, _) in _floorTaken) Mark(held, x, z);
        foreach (var (x, z, _) in _roofTaken) Mark(held, x, z);
        var turn = MathF.Atan2(Main.Sin, Main.Cos);
        for (var q = 0; q < 4; q++)
        {
            if (held[q]) continue;
            for (var tries = 0; tries < 8; tries++)
            {
                var angle = (q + Rng.NextFloat(0.15f, 0.85f)) * MathF.PI / 2f;
                var (x, z) = AtShare(angle - turn, Rng.NextFloat(0.3f, 0.75f));
                if (Rng.NextFloat() < 0.5f)
                {
                    if (!SpireForm.TryPlace(this, x, z, SpanAt(x, z) * Rng.NextFloat(0.25f, 0.5f), false, 0.25f)) continue;
                    SpireForm.TryPlace(this, x + Rng.NextFloat(-4f, 4f), z + Rng.NextFloat(-4f, 4f),
                        SpanAt(x, z) * Rng.NextFloat(0.15f, 0.35f), Rng.NextFloat() < 0.5f, 0.22f);
                    break;
                }
                var radius = Main.Rz * Rng.NextFloat(0.12f, 0.2f);
                if (!FloorFree(x, z, radius)) continue;
                HillForm.TryHeap(this, x, z, radius, MathF.Min(radius * 0.6f, SpanAt(x, z) * 0.3f));
                TakeFloor(x, z, radius);
                break;
            }
        }
    }

    // Marks the quarter of the floor (x, z) lies in, if it lies on the floor's working ring
    private void Mark(Span<bool> held, float x, float z)
    {
        var share = ShareAt(x, z);
        if (share is < 0.1f or > 0.95f) return;
        var angle = MathF.Atan2(z - Main.Z, x - Main.X);
        if (angle < 0f) angle += MathF.Tau;
        held[Math.Min(3, (int)(angle / (MathF.PI / 2f)))] = true;
    }

    private static bool Overlaps(List<(float X, float Z, float R)> discs, float x, float z, float radius)
    {
        foreach (var (dx, dz, r) in discs)
        {
            var reach = r + radius;
            if ((x - dx) * (x - dx) + (z - dz) * (z - dz) < reach * reach) return true;
        }
        return false;
    }

    /// <summary>Whether (x, z) lies within <paramref name="margin"/> of a passage's lane into the room.</summary>
    public bool OnLane(float x, float z, float margin)
    {
        foreach (var p in _lanes)
        {
            // The passage's own bent centerline (ChamberPassage.Distance): the side offset after the bow at that share
            var ex = p.X1 - p.X0;
            var ez = p.Z1 - p.Z0;
            var length = MathF.Max(1f, MathF.Sqrt(ex * ex + ez * ez));
            var ox = x - p.X0;
            var oz = z - p.Z0;
            var along = (ox * ex + oz * ez) / length;
            var t = Math.Clamp(along / length, 0f, 1f);
            var side = (ox * ez - oz * ex) / length - p.Bend * MathF.Sin(MathF.PI * t);
            var beyond = along - t * length;
            var reach = p.Width * 1.05f + margin;
            if (side * side + beyond * beyond < reach * reach) return true;
        }
        return false;
    }

    // A floor form standing where a satellite's lower floor or a shaft opens would hang over the drop
    private bool OverLowerFloor(float x, float z, float radius)
    {
        var floor = FloorAt(x, z);
        if (NearShaft(x, z, radius + 2f)) return true;
        foreach (var d in _domes)
        {
            if (d.FloorY >= floor - 1.5f) continue;
            var dx = x - d.X;
            var dz = z - d.Z;
            var u = (dx * d.Cos + dz * d.Sin) / (d.Rx + radius + ChamberConfig.WarpAcross);
            var v = (dz * d.Cos - dx * d.Sin) / (d.Rz + radius + ChamberConfig.WarpAcross);
            if (u * u + v * v < 1f) return true;
        }
        return false;
    }

    // Every passage of the site, the ones its neighbors own included: each is a lane no floor form may block
    private void AddLanes()
    {
        var cell = ChamberSites.CellOf((int)MathF.Floor(Main.X), (int)Main.FloorY, (int)MathF.Floor(Main.Z));
        var self = ChamberSites.CandidateAt(cell);
        if (!self.Fits) return;
        foreach (var n in ChamberSites.Neighbors(cell))
        {
            if (!ChamberSites.Joined(cell, n)) continue;
            var (lo, hi) = ChamberSites.Ordered(cell, n);
            var hash = ChamberSites.CellHash(lo.X, lo.Y, lo.Z, ChamberSites.PairSalt)
                       ^ ChamberSites.CellHash(hi.X, hi.Y, hi.Z, ChamberSites.PairSalt + 1);
            ChamberPassages.Build(ChamberSites.CandidateAt(lo), ChamberSites.CandidateAt(hi), hash, _lanes);
        }
    }
}
