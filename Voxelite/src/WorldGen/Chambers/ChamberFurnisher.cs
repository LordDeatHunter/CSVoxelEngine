using System.Collections.Generic;
using VoxelEngine.WorldGen.Chambers.Forms;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// Furnishes one chamber, theme by theme, from the layout's random stream: each theme places its forms (one class per
/// form under <see cref="Forms"/>) round its own focus on the main dome's floor through a <see cref="FormRoom"/>, which
/// keeps the passages' lanes, the clear patches, the drops and the floor already taken free. Every form is sized to the
/// room where it stands. Last come the scree fans at the foot of the wall and, in a big room, a form in any quarter of
/// the floor the themes left bare, so no view across it is empty.
/// </summary>
internal sealed class ChamberFurnisher(ChamberDome main, ChamberBox box, SplitMix64 rng, List<ChamberForm> forms,
    List<ChamberShaft> shafts, List<ChamberDome> domes)
{
    private readonly FormRoom _room = new(main, box, rng, forms, shafts, domes);

    /// <summary>Places the forms of one theme.</summary>
    public void Place(ChamberTheme theme)
    {
        _room.NextTheme();
        switch (theme)
        {
            case ChamberTheme.PillarHall: PillarForm.PlaceHall(_room, broken: false); break;
            case ChamberTheme.BrokenPillars: PillarForm.PlaceHall(_room, broken: true); break;
            case ChamberTheme.NaturalArches: ArchForm.PlaceArches(_room); break;
            case ChamberTheme.RockBridge: BridgeForm.PlaceBridge(_room); break;
            case ChamberTheme.TableRocks: TableRockForm.PlaceTables(_room); break;
            case ChamberTheme.DoubleHills: HillForm.PlaceHills(_room); break;
            case ChamberTheme.SpireField: SpireForm.PlaceField(_room, 0.35f); break;
            case ChamberTheme.Terraces: TerraceForm.PlaceFlights(_room); break;
            case ChamberTheme.Curtains: CurtainForm.PlaceDrapery(_room); break;
            case ChamberTheme.Sinkhole: SinkholeDrop.Place(_room); break;
            case ChamberTheme.WallShelves: LedgeForm.PlaceShelves(_room); break;
            case ChamberTheme.RockStacks: StackForm.PlaceStacks(_room); break;
            case ChamberTheme.OrganPipes: OrganPipeForm.PlaceClusters(_room); break;
            case ChamberTheme.Breakdown: BoulderForm.PlaceHeaps(_room); break;
            case ChamberTheme.Pendants: PendantForm.PlaceHanging(_room); break;
            case ChamberTheme.Shards: ShardForm.PlaceDruses(_room); break;
        }
    }

    /// <summary>Scree fans at the foot of the wall, in every room, and a form in each bare quarter of a big room.</summary>
    public void Scree()
    {
        HillForm.PlaceScree(_room);
        _room.FillBareQuarters();
    }
}
