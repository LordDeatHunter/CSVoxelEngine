namespace VoxelEngine.Content.Stations;

/// <summary>
/// How one kind of work station behaves, compiled from its block's <c>workstation</c> object
/// (<see cref="BlockType.WorkStation"/>): the anvil, the fleshing beam, the leather table and the potter's table are all
/// one mechanic. A stack of one input lies on it, a recipe from its folder is picked for the stack with the station's
/// tool, and that tool's hits work it (<see cref="Simulation.WorkStations.WorkStationManager"/>).
/// </summary>
/// <param name="ToolTag">The item tag whose members pick and hit on it (<c>tool</c>: <c>hammer</c>, <c>knife</c>), or
/// null when an empty hand does (<see cref="BareHanded"/>).</param>
/// <param name="Recipes">The recipe folder under <c>recipes/</c> its work recipes come from (<c>recipes</c>:
/// <c>forge</c>, <c>scrape</c>, <c>cut</c>, <c>shape</c>).</param>
/// <param name="SurfaceY">Height of its work surface in the cell, 0..1, where the stack is drawn (<c>surface</c>).</param>
/// <param name="Stack">The most of one input it stacks when that is more than its largest recipe takes (<c>stack</c>:
/// a fleshing beam holds several hides it scrapes one after another); 0 for no more than the largest recipe.</param>
/// <param name="Pool">Whether its stack is a pool of material (<c>pool</c>: a potter's table's clay): its list offers
/// every recipe of its folder whatever the pool holds (working one the pool cannot pay for is refused), a pick stays
/// picked after it is made, and a result of its recipes put on it goes back into the pool at its recipe's cost.</param>
/// <param name="DoneSfx">The sound group played on it when the last hit finishes a work (<c>doneSfx</c>: the anvil's
/// final blow and quench, the beam's slap of wet hide); unset, its block's place group.</param>
public sealed record WorkStationProfile(string? ToolTag, string Recipes, float SurfaceY, int Stack, bool Pool,
    string DoneSfx)
{
    /// <summary>Whether an empty hand is its tool: it picks with an empty hand's right-click and works with an empty
    /// hand's left button, and a crouched empty hand takes its stack back.</summary>
    public bool BareHanded => ToolTag == null;
}
