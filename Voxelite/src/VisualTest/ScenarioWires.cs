using System;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Electricity;

namespace VoxelEngine.VisualTest;

/// <summary>
/// The electric networks' scenario ops, so a wired scene is built exactly rather than by aiming clicks: <c>wire</c> hangs a
/// wire between two connectors by the player's rules and fails the run with their reason when they refuse it;
/// <c>charge</c> fills a battery to a share of what it holds.
/// </summary>
internal static class ScenarioWires
{
    /// <summary>Hangs a wire of <paramref name="item"/> between the connectors at two cells.</summary>
    public static string Hang(World world, Vector3 from, Vector3 to, string item)
    {
        var graph = world.Electricity.Graph;
        var (start, end) = (from.BlockCell(), to.BlockCell());
        var id = ContentRegistry.RequireItem(item).Id;
        var plan = WireRules.Plan(world.GetChunkManager(), graph, start, end, id);
        if (plan.Verdict != WireVerdict.Ok) throw new InvalidOperationException($"wire {from} -> {to}: {plan.Verdict}");
        graph.Hang(start, end, id, plan.Curve);
        return $"{item} {from} -> {to}, {plan.Curve.Length:0.0} blocks, {plan.Items} items";
    }

    /// <summary>Fills the battery at <paramref name="at"/> to <paramref name="share"/> of its capacity.</summary>
    public static void Charge(World world, Vector3 at, float share)
    {
        var (x, y, z) = at.BlockCell();
        var profile = BatteryCharges.ProfileOf(world.GetChunkManager().GetBlockGlobal(x, y, z))
                      ?? throw new InvalidOperationException($"charge: no battery at {at}");
        world.Electricity.Batteries.Set((x, y, z), profile.Capacity * share);
    }
}
