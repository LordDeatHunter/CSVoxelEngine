using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Charging;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Channels;

/// <summary>
/// What a caster's staff shows to everyone, as plain data: the color of the spell it has ready (its selected slot's)
/// and the channel it holds. A server writes one per player into the player list; every side draws from it
/// (<see cref="Tip.TipGlows"/>, <see cref="ChannelBeams"/>).
/// </summary>
/// <param name="ReadyColorSrgb">The sRGB color of the spell the staff in hand would cast; null without a staff or
/// with nothing castable in its selected slot.</param>
/// <param name="Channel">The channel it holds.</param>
public readonly record struct StaffLook(Vector3? ReadyColorSrgb, ChannelLook Channel)
{
    /// <summary>The charge it holds on a spell that is not held (<see cref="ChargeOrbs"/> draws it).</summary>
    public ChargeLook Charge { get; init; }

    /// <summary>The look of the staff in <paramref name="inventory"/>'s hand, holding <paramref name="channel"/> and
    /// charging <paramref name="charge"/>.</summary>
    internal static StaffLook Of(Inventory inventory, HeldChannel channel, ChargeLook charge) =>
        new(ReadyColor(inventory), channel.Look) { Charge = charge };

    /// <summary>The color of the spell in the selected slot of the staff in hand: a circle's heart's, else an old
    /// spell's first stage's element's. Null without a staff, for an unbound slot and for a design this run cannot read.</summary>
    internal static Vector3? ReadyColor(Inventory inventory)
    {
        if (!HeldStaff.TryGet(inventory, out _, out var stack)) return null;
        if (CircleCastRules.Ready(inventory) is { } reading) return SpellLook.ColorOf(reading);
        var component = stack.Get<StaffComponent>();
        if (!component.IsBound(component.Selected)) return null;
        return SpellDesign.TryParse(component.PartsAt(component.Selected), out var design, out _)
            ? SpellCaster.CastColor(design, false)
            : null;
    }
}
