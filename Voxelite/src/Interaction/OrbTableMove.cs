using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Interaction;

/// <summary>
/// One thing a player does on an orb table's screen, judged and applied by <see cref="OrbTableInteraction.Apply"/> on the
/// authoritative side (<see cref="Networking.NetIntentKind.OrbTable"/> from a client).
/// </summary>
/// <param name="Action">What it does.</param>
/// <param name="Id">The orb item it moves (<see cref="OrbTableAction.PutEmpties"/>, <see cref="OrbTableAction.TakeFilled"/>).</param>
/// <param name="Value">How many it moves, 0 for all of them; a <see cref="OrbTableAction.PutPartial"/>'s inventory instance;
/// a <see cref="OrbTableAction.Pick"/>'s aspect index plus one, 0 for none.</param>
public readonly record struct OrbTableMove(OrbTableAction Action, ushort Id = 0, int Value = 0)
{
    public static OrbTableMove Pick(ArcanaAspect? aspect) => new(OrbTableAction.Pick, Value: aspect == null ? 0 : aspect.Index + 1);

    public static OrbTableMove Infuse(bool on) => new(on ? OrbTableAction.Infuse : OrbTableAction.Stop);

    public static OrbTableMove PutEmpties(ushort id, int count) => new(OrbTableAction.PutEmpties, id, count);

    public static OrbTableMove PutPartial(int instanceId) => new(OrbTableAction.PutPartial, Value: instanceId);

    public static OrbTableMove TakeEmpties(int count) => new(OrbTableAction.TakeEmpties, Value: count);

    public static OrbTableMove TakePartial() => new(OrbTableAction.TakePartial);

    public static OrbTableMove TakeFilled(ushort id, int count) => new(OrbTableAction.TakeFilled, id, count);
}
