using System;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Player;

namespace VoxelEngine.Electricity;

/// <summary>
/// What the local player's right-click does to the wires: with a wire in hand the first click on a connector takes hold
/// of it, the second hangs the wire to the connector aimed at; a crouched click or another item in hand lets go. With a
/// wirecutter in hand it takes the wire aimed at down. Only the start is kept, and only here: the click that hangs a wire
/// names both ends to the authoritative side (<see cref="ElectricitySystem.Hang"/>, on a client by
/// <see cref="NetIntentKind.WireHang"/>), so the two can never think of different starts.
/// </summary>
internal sealed class WireClicks(ElectricitySystem electricity, World world, bool clientMode)
{
    private const float MissReach = 4f;

    // Keeps an aimed point in the open cell before the face
    private const float FaceGap = 0.02f;

    private (int X, int Y, int Z)? _start;
    private ushort _startItem;
    private WorldIntent? _intent;

    /// <summary>The wire the local player's next click would hang, or null while none is held; set each frame.</summary>
    public WirePlan? Ghost { get; private set; }

    /// <summary>What the newest claimed click asks of the server, once; null when it only changed the start.</summary>
    public WorldIntent? TakeIntent()
    {
        var intent = _intent;
        _intent = null;
        return intent;
    }

    /// <summary>One frame: lets go when another item is in hand or the connector is gone, and aims the preview.</summary>
    public void Update(PlayerContext player, float reach)
    {
        Ghost = null;
        if (_start is not { } start) return;
        if (player.Inventory.HeldItem?.Id != _startItem || WireRules.ConnectorAt(world.GetChunkManager(), start, out _) == null)
        {
            _start = null;
            return;
        }
        Ghost = PlanFrom(player, start, reach, out _);
    }

    /// <summary>The right-click, before the blocks: true when the wires took it.</summary>
    public bool TryUse(PlayerContext player, float reach)
    {
        if (player.Camera == null || player.Inventory.HeldItem is not { } held) return false;
        if (held.CutsWire) return TryCut(player, reach);
        if (held.Wire == null) return false;
        if (_start is not { } start || _startItem != held.Id) return TryStart(player, held.Id, reach);
        if (player.IsSneaking)
        {
            _start = null;
            world.Hud.Toast.Show("Let go of the wire");
            return true;
        }
        var plan = PlanFrom(player, start, reach, out var end);
        if (plan.Verdict != WireVerdict.Ok || end is not { } to)
        {
            world.Hud.Toast.Show(plan.Text);
            return true;
        }
        _start = null;
        // A client's wire is the server's to hang
        if (clientMode) _intent = WorldIntent.WireHang(player.Eye, player.Forward, start, to, held.Id);
        else electricity.Hang(player, start, to, held.Id);
        return true;
    }

    /// <summary>The wire the aim passes nearer than the block behind it, or null.</summary>
    public WireSpan? WireAt(PlayerContext player, float reach)
    {
        var behind = AimPoint(player, reach, out _);
        var furthest = MathF.Min(reach, Vector3.Distance(player.Eye, behind) + ElectricConfig.CutRadius);
        WireSpan? nearest = null;
        foreach (var span in electricity.Graph.Spans.Values)
        {
            var (low, high) = span.Curve.Bounds();
            var apart = Vector3.Max(Vector3.Max(low - player.Eye, player.Eye - high), Vector3.Zero);
            if (apart.LengthSquared() > reach * reach) continue;
            if (span.Curve.RayPass(player.Eye, player.Forward, furthest, ElectricConfig.CutRadius) is not { } along) continue;
            (nearest, furthest) = (span, along);
        }
        return nearest;
    }

    private bool TryStart(PlayerContext player, ushort itemId, float reach)
    {
        AimPoint(player, reach, out var hit);
        if (hit is not { } cell || WireRules.ConnectorAt(world.GetChunkManager(), cell, out _) is not { } connector) return false;
        if (electricity.Graph.TiedTo(cell).Count >= connector.Wires)
        {
            world.Hud.Toast.Show(new WirePlan(default, itemId, WireVerdict.Full).Text);
            return true;
        }
        (_start, _startItem) = (cell, itemId);
        world.Hud.Toast.Show("Click another connector to hang the wire   Crouch-click: let go");
        return true;
    }

    private bool TryCut(PlayerContext player, float reach)
    {
        if (WireAt(player, reach) is not { } span) return false;
        if (clientMode) _intent = WorldIntent.WireCut(player.Eye, player.Forward, span.Id);
        else electricity.Cut(player, span.Id);
        return true;
    }

    // The plan from the start to what is aimed at: a connector, or a bare point that only the preview shows
    private WirePlan PlanFrom(PlayerContext player, (int X, int Y, int Z) start, float reach, out (int X, int Y, int Z)? end)
    {
        var chunks = world.GetChunkManager();
        var itemId = player.Inventory.HeldItem?.Id ?? 0;
        var point = AimPoint(player, reach, out end, ElectricConfig.PreviewLift);
        if (end is not { } cell || WireRules.ConnectorAt(chunks, cell, out _) == null)
        {
            end = null;
            return WireRules.PlanTo(chunks, electricity.Graph, start, point, itemId);
        }
        return electricity.Judge(player, WireRules.Plan(chunks, electricity.Graph, start, cell, itemId));
    }

    // Where the aim meets the first block, that far off its face, and which cell that is; a point ahead in the open air otherwise
    private Vector3 AimPoint(PlayerContext player, float reach, out (int X, int Y, int Z)? cell, float off = FaceGap)
    {
        cell = null;
        if (!player.Raycast(reach, world.GetChunkManager(), out var hit, out var normal))
            return player.Eye + player.Forward * MathF.Min(reach, MissReach);
        cell = hit.BlockCell();
        var far = hit + Vector3.Max(normal, Vector3.Zero);
        var pace = Vector3.Dot(player.Forward, normal);
        var along = MathF.Abs(pace) < 1e-4f ? 0f : Vector3.Dot(far - player.Eye, normal) / pace;
        return player.Eye + player.Forward * Math.Clamp(along, 0f, reach) + normal * off;
    }
}
