using System.Collections.Generic;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Electricity;

/// <summary>What a player reads about electric blocks and wires in the tooltip and under the crosshair.</summary>
public static class ElectricText
{
    /// <summary>The tooltip lines of an electric block (a battery's with the charge of its own <paramref name="stack"/>).</summary>
    public static void AddLines(List<string> lines, ElectricProfile profile, ItemStack? stack)
    {
        switch (profile.Kind)
        {
            case ElectricKind.Connector:
                lines.Add($"Holds {profile.Wires} wires");
                break;
            case ElectricKind.Dynamo:
                lines.Add($"Gives {profile.Supply:0.#} kW at speed 1");
                break;
            case ElectricKind.Battery:
                lines.Add($"Charge {ChargeText(BatteryCharges.Of(stack), profile)}");
                lines.Add($"In and out {profile.Rate:0.#} kW");
                break;
            default:
                lines.Add($"Takes {profile.Draw:0.#} kW");
                break;
        }
    }

    /// <summary>The tooltip lines of a wire.</summary>
    public static void AddLines(List<string> lines, WireProfile wire)
    {
        lines.Add($"Carries {wire.Flow:0} kW, up to {ElectricConfig.MaxWireBlocks:0} m");
        lines.Add(wire.Insulated ? "Safe to touch" : "Shocks whoever comes near it");
    }

    /// <summary>A battery's charge against what it holds.</summary>
    public static string ChargeText(float kilojoules, ElectricProfile profile) => $"{kilojoules:0} of {profile.Capacity:0} kJ";
}
