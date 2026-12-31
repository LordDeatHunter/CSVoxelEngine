using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content;
using VoxelEngine.Content.Spells;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Settings;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.Status;
using VoxelEngine.UI;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.VisualTest;

/// <summary>
/// Runs a <see cref="VisualScenario"/> inside the live game: each frame advances one step by
/// calling the same <c>World</c> functions real input reaches, with movement keys coming from
/// a <see cref="ScriptedKeyboard"/>. Steps are timed or instant, so a scenario always ends.
/// </summary>
public sealed class VisualDirector(VisualScenario scenario, World world, IScenarioUi? ui = null)
{
    // The player id a scenario's stand-in passenger sits by (no connected player has it)
    private const int StandInId = 9001;
    // The action counter of the standin op's player: a new value plays its action again
    private byte _standInActions;

    // Where the "side" view stands: to the caster's right, level with a point this far along the look, a little up
    private const float SideViewBlocks = 9f;
    private const float SideViewAheadBlocks = 4f;
    private const float SideViewHeightBlocks = 1f;

    private readonly ScriptedKeyboard _keys = new();
    private readonly ScenarioChannel _channel = new();
    private int _step;
    private float _timeLeft;

    public bool IsDone { get; private set; }
    public bool TakeScreenshot { get; set; }
    public string ScreenshotPath { get; private set; } = "";
    public bool ScreenshotHideHud { get; private set; }

    /// <summary>Asks for this frame to be saved to <paramref name="path"/> once it is drawn.</summary>
    internal void RequestScreenshot(string path, bool hideHud)
    {
        ScreenshotPath = path;
        ScreenshotHideHud = hideHud;
        TakeScreenshot = true;
    }

    public void Drive(double deltaTime)
    {
        if (IsDone) return;

        if (_step >= scenario.Steps.Count)
        {
            Log.WriteLine($"[visual] '{scenario.Name}' done ({scenario.Steps.Count} steps).");
            IsDone = true;
            return;
        }

        var step = scenario.Steps[_step];
        switch (step.Op)
        {
            case "teleport":
                world.Camera.TestTeleport(step.Pos!.Value,
                    step.Yaw ?? world.Camera.Yaw, step.Pitch ?? world.Camera.Pitch);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} teleport {step.Pos}");
                Advance();
                break;

            case "garden":
                var (gardenEye, gardenYaw, gardenPitch) = ScenarioGarden.Stand(world.Camera.Position, step.Action!, step.Floor,
                    step.Row, step.Mode);
                world.Camera.TestTeleport(gardenEye, gardenYaw, gardenPitch);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} garden {step.Action} at {gardenEye}");
                Advance();
                break;

            case "gardenplay":
                ScenarioGarden.Play(world, step.Action!, step.Target!, step.Floor, step.Row, step.Mode);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} gardenplay {step.Action} {step.Target} on floor {step.Floor}");
                Advance();
                break;

            case "look":
                world.Camera.TestTeleport(world.Camera.Position,
                    step.Yaw ?? world.Camera.Yaw, step.Pitch ?? world.Camera.Pitch);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} look yaw {world.Camera.Yaw:F0} pitch {world.Camera.Pitch:F0}");
                Advance();
                break;

            case "wait":
                _keys.ReleaseAll();
                if (world.RightClick.IsUseCharging) world.RightClick.UpdateUseCharge((float)deltaTime);
                // The button a "mine" held is let go, and a whip's lash and rest run on
                if (world.LeftClick.IsBreaking || world.Inventory.HeldItem is { Whip: not null }) world.LeftClick.UpdateBlockBreaking(deltaTime, isHolding: false);
                world.Update(deltaTime, _keys);
                TickTimed(deltaTime, step, "wait");
                break;

            case "walk":
                _keys.Press(step.Keys);
                world.Update(deltaTime, _keys);
                TickTimed(deltaTime, step, $"walk [{string.Join("+", step.Keys)}]");
                break;

            case "mine":
                _keys.ReleaseAll();
                world.Update(deltaTime, _keys);
                FrameProfiler.Begin(ProfileSection.Breaking);
                world.LeftClick.UpdateBlockBreaking(deltaTime, isHolding: true);
                FrameProfiler.End(ProfileSection.Breaking);
                TickTimed(deltaTime, step, "mine");
                break;

            case "swing":
                // One tap: the button is down for the step's first frame only, so a blade swings (a hold would raise
                // it for its heavy blow) and the swing lands while the step runs on
                _keys.ReleaseAll();
                _keys.Press(step.Keys);
                world.Update(deltaTime, _keys);
                world.LeftClick.UpdateBlockBreaking(deltaTime, isHolding: _timeLeft <= 0f);
                TickTimed(deltaTime, step, "swing");
                break;

            case "place":
                // A crouched click holds sneak for the click alone; the next frame's movement sets it again
                var wasSneaking = world.Camera.IsSneaking;
                world.Camera.SetSneaking(step.On || wasSneaking);
                FrameProfiler.Begin(ProfileSection.UsePlace);
                world.RightClick.TryUseSelected(World.InteractionReach, out var clicked);
                FrameProfiler.End(ProfileSection.UsePlace);
                world.Camera.SetSneaking(wasSneaking);
                if (clicked == RightClickOutcome.Workbench) RunUi("place", u => u.OpenCraftingPage());
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} place/use{(step.On ? " (crouched)" : "")}");
                Advance();
                break;

            case "prime":
                // A firestarter strike that never misses: the strike's chance roll would make a
                // blast scenario flaky. Where no explosive block stands it lights the kiln, bloomery or log pile there instead, and
                // any other block is struck itself on its top (it catches fire if it burns, BlockFireManager.Strike)
                if (!world.ItemUse.Prime(step.Pos!.Value) && !world.ItemUse.IgniteAt(step.Pos!.Value)
                    && !world.Fires.Strike(world.GetChunkManager(), world.FireHost, (int)MathF.Floor(step.Pos.Value.X),
                        (int)MathF.Floor(step.Pos.Value.Y), (int)MathF.Floor(step.Pos.Value.Z),
                        Simulation.Fire.FireRules.FaceOf(Vector3.UnitY), Random.Shared))
                    throw new InvalidOperationException(
                        $"Step {_step + 1} primes {step.Pos}, which holds no primable or lightable block.");
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} prime {step.Pos}");
                Advance();
                break;

            case "fly":
                world.Camera.TestSetFlight(step.On);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} fly {(step.On ? "on" : "off")}");
                Advance();
                break;

            case "creative":
                // Creative alone, no flight: a dropped player still falls and lands, but takes no
                // fall damage. Turning it off ends flight too, as the C key does.
                world.Camera.SetModes(step.On, step.On && world.Camera.IsFlying);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} creative {(step.On ? "on" : "off")}");
                Advance();
                break;

            case "give":
                var id = ContentRegistry.Require(step.Block!);
                if (step.Rarity is { } rarity) GiveRolled(id, rarity, step);
                else if (step.Metal != null) GiveFilledCrucible(id, step);
                else Give(id, step);
                Advance();
                break;

            case "pour":
                // A held right-click as GameplayInput feeds it: the press runs the chain (a crucible on a mold binds
                // its pour), and the button stays down until a "pour" step with "on": false lets it go
                if (step.On) world.RightClick.TryUseSelected(World.InteractionReach);
                world.RightClick.SetUseHeld(step.On);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} pour {(step.On ? "held" : "released")}");
                Advance();
                break;

            case "drop":
                // Count loose drops of the id popped out at one point (they bunch up into a pile as they land), or with
                // "pile" one pile carrying the count, as a spill drops it
                var dropId = ContentRegistry.Require(step.Block!);
                if (step.Whole) world.DropSpawner.SpawnAt(dropId, step.Pos!.Value, count: step.Count);
                else
                    for (var i = 0; i < step.Count; i++)
                        world.DropSpawner.SpawnAt(dropId, step.Pos!.Value);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} drop {step.Count} {step.Block} at {step.Pos}{(step.Whole ? " as one pile" : "")}");
                Advance();
                break;

            case "launch":
                // A loose projectile of the item, as a mob's missile flies, to film its flight look up close
                world.Throws.Launch(ContentRegistry.Require(step.Block!), step.Pos!.Value, step.Velocity, step.Scale);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} launch {step.Block} from {step.Pos} at {step.Velocity}");
                Advance();
                break;

            case "spawn":
                for (var gx = 0; gx < step.GridX; gx++)
                for (var gz = 0; gz < step.GridZ; gz++)
                    SpawnAt(step, GridPoint(step, gx, gz));
                Advance();
                break;

            case "grow":
                // The species name is validated here rather than at parse time, so parsing stays
                // registry-free for the tests.
                if (TreeSpeciesRegistry.TryGet(step.Species!) == null)
                    throw new InvalidOperationException(
                        $"Step {_step + 1} grows unknown tree species '{step.Species}'.");
                for (var gx = 0; gx < step.GridX; gx++)
                for (var gz = 0; gz < step.GridZ; gz++)
                    GrowAt(step, GridPoint(step, gx, gz));
                Advance();
                break;

            case "mark":
                // The perf-lab runner (tools/perf-lab.ps1) groups the profiler lines that follow under this name
                Log.WriteLine($"perf-mark {step.ShotName}");
                FrameLog.SetMark(step.ShotName!);
                Advance();
                break;

            case "damage":
                if (step.Target == "player")
                    world.LocalPlayer.DamagePlayer(step.Amount);
                else
                    world.Director.DamageAllMobs(step.Amount);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} damage {step.Target} by {step.Amount}");
                Advance();
                break;

            case "effect":
                ApplyEffect(step);
                Advance();
                break;

            case "climate":
            {
                // Sets one climate gauge outright (the other kept); the climate steps on from there
                var exposure = world.LocalPlayer.Climate;
                exposure.Set(step.Target == "heat" ? step.Scale : exposure.Heat, step.Target == "cold" ? step.Scale : exposure.Cold);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} climate {step.Target} {step.Scale:0.00}");
                Advance();
                break;
            }

            case "cast":
                Cast(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} cast {string.Join(" + ", step.Parts)}");
                Advance();
                break;

            case "channel":
                if (_channel.Drive(world, step, _step, scenario, _keys, deltaTime, this))
                    Advance();
                break;

            case "view" when step.Mode == "side":
                world.Camera.TestFrameFromSide(SideViewBlocks, SideViewAheadBlocks, SideViewHeightBlocks);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} view side");
                Advance();
                break;

            case "view":
                world.Camera.TestSetMode(step.Mode switch
                {
                    "shoulder" => CameraMode.Shoulder,
                    "orbit" => CameraMode.Orbit,
                    _ => CameraMode.FirstPerson,
                });
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} view {step.Mode}");
                Advance();
                break;

            case "player":
                if (step.Action == "use") world.RightClick.TryUseOrBeginCharge(World.InteractionReach, out _);
                // The button let go on a held timed use (a bow shoots, anything else is given up)
                else if (step.Action == "letgo") world.RightClick.ReleaseUseCharge();
                else world.LocalPlayer.TestPlayerAction(step.Action!, step.Charge);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} player {step.Action}");
                Advance();
                break;

            case "select":
                // What a hotbar number key does in singleplayer
                world.Inventory.Select(step.Slot - 1);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} select slot {step.Slot}");
                Advance();
                break;

            case "throw":
                // What the Q key does: one of the selected slot's items is thrown from the eye along the view (with
                // "all", Ctrl+Q: the whole stack, as one pile)
                world.Throws.ThrowSelected(step.Whole);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} throw{(step.Whole ? " all" : "")}");
                Advance();
                break;

            case "swaphands":
                // What the F key does: the selected slot's item goes to the offhand and the offhand's comes back
                world.Inventory.SwapHands();
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} swaphands");
                Advance();
                break;

            case "champion":
                // The live mob nearest the column becomes a champion with the named trait (none when omitted)
                var trait = step.Text is { } traitName ? Enum.Parse<ChampionTrait>(traitName, ignoreCase: true) : ChampionTrait.None;
                if (!world.Director.MakeChampionNear(step.Pos!.Value, trait))
                    throw new InvalidOperationException($"Step {_step + 1} (champion) found no live mob.");
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} champion {trait} near {step.Pos}");
                Advance();
                break;

            case "aim":
                // The view turns onto the nearest live mob (of the named kind); with none in the world it stays
                if (ScenarioAim.TryLookAt(world.Camera.Position, world.Mobs, step.Entity, out var aimYaw, out var aimPitch))
                {
                    world.Camera.TestTeleport(world.Camera.Position, aimYaw, aimPitch);
                    // The turn leaves a shoulder camera inside the head; a shot right after would show only that
                    world.Camera.UpdateShoulderOffset(world.GetChunkManager(), 0f);
                }
                Advance();
                break;

            case "raptor":
                // The nearest galeraptor that is free starts the named attack on the player now
                var attack = Enum.Parse<RaptorAttack>(step.Text!, ignoreCase: true);
                var started = world.Director.BeginRaptorAttack(attack);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} raptor {attack}: {(started ? "started" : "no free galeraptor")}");
                Advance();
                break;

            case "pharaoh":
                // Every risen pharaoh does the named move next
                var pharaohMove = Enum.Parse<PharaohMove>(step.Text!, ignoreCase: true);
                foreach (var pharaoh in world.Populations.CaveMobs.OfType<Pharaoh>()) pharaoh.Combat?.Order(pharaohMove);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} pharaoh {pharaohMove}");
                Advance();
                break;
            case "sandworm":
                // Every sandworm starts the named move as soon as it digs
                var move = Enum.Parse<SandwormPhase>(step.Text!, ignoreCase: true);
                foreach (var worm in world.Populations.Sandworms) worm.Brain.Order(move);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} sandworm {move}");
                Advance();
                break;

            case "guard":
                // What a held right-click does with a shield or a sword in hand: the guard comes up (or, off, drops)
                if (step.On) world.LocalPlayer.Guard.Begin();
                else world.LocalPlayer.Guard.End();
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} guard {(step.On ? "up" : "down")}");
                Advance();
                break;

            case "panel":
                RunUi("panel", u => u.SetPanelOpen(step.On));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} panel {(step.On ? "open" : "closed")}");
                Advance();
                break;

            case "tab":
                RunUi("tab", u => u.SelectTab(step.Tab!));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} tab {step.Tab}");
                Advance();
                break;

            case "search":
                RunUi("search", u => u.TypeSearch(step.Text!, step.On));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} search '{step.Text}'");
                Advance();
                break;

            case "row":
                RunUi("row", u => u.PickRow(step.Row - 1));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} row {step.Row}");
                Advance();
                break;

            case "hover":
                RunUi("hover", u => u.SetPointer(step.Point));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} hover {(step.Point is { } p ? p.ToString() : "cleared")}");
                Advance();
                break;

            case "track":
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} track: "
                              + ScenarioRails.Track(world, step.Pos!.Value, step.Yaw ?? 0f, step.To!.Value, step.Mode == "old", step.Block));
                Advance();
                break;

            case "wire":
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} wire: "
                              + ScenarioWires.Hang(world, step.Pos!.Value, step.To!.Value, step.Block!));
                Advance();
                break;

            case "charge":
                ScenarioWires.Charge(world, step.Pos!.Value, step.Scale);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} charge {step.Pos} to {step.Scale:0%}");
                Advance();
                break;

            case "cart":
                ScenarioRails.PlaceCart(world, step.Pos!.Value, step.Mode == "chest" ? Railway.Carts.CartKind.Chest : Railway.Carts.CartKind.Plain);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} cart near {step.Pos}");
                Advance();
                break;

            case "ride":
                ScenarioRails.Ride(world);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} ride");
                Advance();
                break;

            case "cartspeed":
                ScenarioRails.Speed(world, step.Scale);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} cart speed {step.Scale}");
                Advance();
                break;

            case "railturn":
                world.Railway.TurnLocal(step.Amount);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} turn the rails by {step.Amount}");
                Advance();
                break;

            case "statue":
                ScenarioStatues.Stand(world, step.Statue!, step.Block);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} statue {step.Statue}");
                Advance();
                break;

            case "statuecrumble":
                world.Landmarks.Statues.CrumbleLoose();
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} statues crumble");
                Advance();
                break;

            case "setblock":
            {
                var cell = step.Pos!.Value;
                var chunks = world.GetChunkManager();
                var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
                    ?? throw new InvalidOperationException($"Step {_step + 1} sets {cell}, which is not in a loaded chunk.");
                // "air" clears the cell whatever stands there; a block only goes into a cell a placement may take
                var placed = true;
                if (step.Block == "air")
                    chunk.RemoveBlockAt(cell, chunks);
                else
                    placed = chunk.PlaceBlockAt(cell, ContentRegistry.Require(step.Block!), chunks, (byte)step.State);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} setblock {step.Block} at {cell}"
                              + (placed ? "" : ": REFUSED, the cell is taken (set it to air first)"));
                Advance();
                break;
            }

            case "kiln":
                BuildKiln(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} kiln {step.Block} at {step.Pos}");
                Advance();
                break;

            case "bloomery":
                BuildBloomery(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} bloomery at {step.Pos}");
                Advance();
                break;

            case "barrel":
                BuildBarrel(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} barrel at {step.Pos}");
                Advance();
                break;

            case "rack":
                BuildRack(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} rack at {step.Pos}");
                Advance();
                break;

            case "anvil":
                BuildAnvil(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} anvil at {step.Pos}");
                Advance();
                break;

            case "hammer":
                // One hit that ignores the hammer's gap, so a scenario can film the whole work in a few frames
                world.Interactions.WorkStationHit(step.Pos!.Value, 0f, 0f);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} hammer {step.Pos}");
                Advance();
                break;

            case "goblincamp":
            {
                // A night's goblin camp pitched now on that column: its lit fire and its goblins round it
                var at = step.Pos!.Value;
                var risen = world.Director.PitchGoblinCamp((int)MathF.Floor(at.X), (int)MathF.Floor(at.Z));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} goblincamp at ({at.X}, {at.Z}): "
                              + (risen >= 0 ? $"{risen} goblins" : "no camp here"));
                Advance();
                break;
            }

            case "towerclear":
                // Clears the floor of the tower around the camera (its piles spent, its skeletons dead), so its
                // door opens on the next frames as if the floor had been fought
                var cleared = world.Landmarks.ClearTowerFloor(world.Camera.Position, step.Floor);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} towerclear floor {step.Floor}: "
                              + (cleared ? "cleared" : "no tower here"));
                Advance();
                break;

            case "altar":
                // A right-click on the tower altar at that cell, through the same call the click chain makes
                var verdict = world.Landmarks.UseAltar(step.Pos!.Value);
                world.Hud.Toast.Show(TowerReadout.AltarToast(verdict));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} altar {step.Pos}: {verdict}");
                Advance();
                break;

            case "towerdefeat":
                // Marks the Skeleton King of the tower around the camera killed, so the real collapse runs
                var defeated = world.Landmarks.DefeatTower(world.Camera.Position);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} towerdefeat: "
                              + (defeated ? "defeated" : "no tower here"));
                Advance();
                break;

            case "character":
                // For this run only (never saved)
                GameSettings.Look = step.Look!;
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} character");
                Advance();
                break;

            case "age":
                world.Inventory.Age = Enum.Parse<MaterialAge>(step.Action!, ignoreCase: true);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} age {step.Action}");
                Advance();
                break;

            case "hidebody":
                // The Hide Body in First Person setting for this run only (never saved)
                GameSettings.HideBodyInFirstPerson = step.On;
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} hidebody {step.On}");
                Advance();
                break;

            case "bloom":
                // The Bloom setting for this run only (never saved), for before/after shots
                GameSettings.Bloom = Math.Max(0f, step.Scale);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} bloom {GameSettings.Bloom}");
                Advance();
                break;

            case "fancyleaves":
                // The Leaves setting for this run only (never saved). A scripted run skips the
                // gameplay frame whose MenuInput.SyncWindowSettings would apply it, so apply it here
                if (LeafStyle.TryParse(step.Action!, out var leaves)) GameSettings.Leaves = leaves;
                LeafStyle.Apply(GameSettings.Leaves, world.GetChunkManager());
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} fancyleaves {step.Action}");
                Advance();
                break;

            case "fringedistance":
                // The Leaf Fringe Distance setting for this run only (never saved); the chunk passes read it every frame
                GameSettings.FringeDistance = Math.Clamp(step.Tier, 0, FringeDistance.Names.Length - 1);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} fringedistance {FringeDistance.Names[GameSettings.FringeDistance]}");
                Advance();
                break;

            case "florapush":
                // The Plants Move Away setting for this run only (never saved)
                GameSettings.FloraPush = Math.Clamp(step.Tier, 0, FloraPushLevels.Names.Length - 1);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} florapush {FloraPushLevels.Names[GameSettings.FloraPush]}");
                Advance();
                break;

            case "guiscale":
            {
                // In memory only: the UI pass picks it up on its next frame
                var gui = Array.IndexOf(GameSettings.GuiScales, step.Scale);
                GameSettings.GuiScaleIndex = step.Scale <= 0f ? 0 : gui >= 0 ? gui + 1
                    : throw new InvalidOperationException($"Step {_step + 1} (guiscale): {step.Scale} is not a GUI scale.");
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} guiscale {step.Scale}");
                Advance();
                break;
            }

            case "tickspeed":
                // The random tick, the weather draw and the drying racks this many times faster, for a scenario that films
                // a snowfall or a cheese ripening
                world.RandomTicks.Speed = step.Scale;
                world.Stations.Smithing.Racks.Speed = step.Scale;
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} tickspeed {step.Scale}");
                Advance();
                break;

            case "graphics":
                // A graphics preset (or the hardware's recommended one) for this run only, never saved
                if (step.Action == "recommended")
                    RecommendedGraphics.Apply();
                else
                    GameSettings.ApplyPreset(Enum.Parse<GraphicsPreset>(step.Action!, ignoreCase: true));
                LeafStyle.Apply(GameSettings.Leaves, world.GetChunkManager());
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} graphics {step.Action}");
                Advance();
                break;

            case "lantern":
                RunUi("lantern", u => u.OpenLantern());
                Advance();
                break;

            case "chest":
                RunUi("chest", u =>
                {
                    if (step.On && step.Mode == "cart") u.OpenCartChest();
                    else if (step.On && step.Mode == "mount") u.OpenMountChests();
                    else if (step.On) u.OpenChest((int)step.Pos!.Value.X, (int)step.Pos.Value.Y, (int)step.Pos.Value.Z);
                    else u.CloseChest();
                });
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} chest {(step.On ? "open" : "closed")}");
                Advance();
                break;

            case "tame":
            {
                // A feeding's lucky roll on demand: the nearest animal of that kind (a wild one with "wild") is tamed
                // and saddled if asked, so a ride can be filmed without a run of failed feedings
                var eye = world.Camera.Position;
                var animal = world.Mobs.OfType<Animal>()
                                 .Where(a => a.Type.Name == step.Entity && !a.IsDying && (step.Mode != "wild" || !a.IsTamed))
                                 .MinBy(a => Vector3.DistanceSquared(a.Position, eye))
                             ?? throw new InvalidOperationException($"Step {_step + 1} tames a {step.Entity}, but none is near.");
                if (!animal.IsTamed) animal.Tame("");
                if (step.On && !animal.IsSaddled) animal.Bond!.Saddles = 1;
                if (step.Count > 0 && animal.Type.Mount?.Chests is { } chests) animal.Bond!.Chests ??= new ChestState(chests.Slots);
                if (step.Pos is { } at) animal.TeleportTo(at);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} tame {step.Entity}{(step.On ? " (saddled)" : "")}");
                Advance();
                break;
            }

            case "standin":
            {
                // Another player in singleplayer, standing at pos and facing yaw: holds the block named, wears the
                // gear in parts and, with an action, does what a client would be told: "use" starts that item's timed
                // use, "letgo" ends it early and "landed" is the server's word that it took effect
                var held = step.Block is { } name ? ContentRegistry.Require(name) : (ushort)0;
                var worn = new ushort[ArmorLook.IdCount];
                foreach (var part in step.Parts)
                    if (ItemRegistry.TryGet(ContentRegistry.Require(part)) is GearItem gear)
                        if (gear.Info.Eyewear != null) worn[ArmorLook.EyewearIndex] = gear.Id;
                        else if ((int)gear.Info.Slot < GearConfig.ArmorSlotCount) worn[(int)gear.Info.Slot] = gear.Id;
                var standInId = StandInId + 1 + step.Slot;
                var standIn = world.Others.Players.FirstOrDefault(r => r.Id == standInId) ?? world.Others.AddStandIn(standInId, step.Text ?? "Stand-in");
                if (step.Look is { } character) standIn.Look = character;
                standIn.SetTarget(step.Pos!.Value, step.Yaw ?? 0f, step.Pitch ?? 0f,
                    action: step.Action switch
                    {
                        "use" => NetPlayerAction.UseCharge,
                        "letgo" => NetPlayerAction.BowLowered,
                        "landed" => NetPlayerAction.Punch,
                        _ => NetPlayerAction.None,
                    }, actionSeq: ++_standInActions,
                    armor: ArmorLook.FromWire(worn), heldId: held);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} standin at {step.Pos} {step.Action}");
                Advance();
                break;
            }

            case "passenger":
            {
                // Another rider in singleplayer: a stand-in drawn like a remote player, in a free seat behind
                var eye = world.Camera.Position;
                var mount = world.Mobs.OfType<Animal>()
                                .Where(a => a.Type.Name == step.Entity && a.Bond is { Ridden: true })
                                .MinBy(a => Vector3.DistanceSquared(a.Position, eye))
                            ?? throw new InvalidOperationException($"Step {_step + 1} seats a passenger, but no {step.Entity} is ridden.");
                var bond = mount.Bond!;
                var seat = Entities.Taming.Taming.SeatFor(bond, mount.Type.Mount!, maySteer: false);
                if (seat < 0) throw new InvalidOperationException($"Step {_step + 1}: the {step.Entity} has no free seat behind, or no saddle.");
                bond.Seat(seat, StandInId);
                world.Others.AddStandIn(StandInId, "Passenger");
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} passenger on the {step.Entity} (seat {seat})");
                Advance();
                break;
            }

            case "chestwobble":
            {
                // The locked rattle (a locked chest plays it when refused), on demand
                var cell = step.Pos!.Value;
                var played = world.Openables.ChestLids.Wobble((int)cell.X, (int)cell.Y, (int)cell.Z);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} chest wobble at {cell}"
                              + (played ? "" : " (ignored: the lid is open or moving)"));
                Advance();
                break;
            }

            case "amount":
                RunUi("amount", u => u.Amount(step.Action!, step.Action == "wheel" ? step.Row : step.Row - 1, step.Text));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} amount {step.Action} {step.Text}");
                Advance();
                break;

            case "panelinput":
                RunUi("panelinput", u => u.PanelInput(step.Action!, step.Mode, step.Row - 1));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} panel input {step.Action} {step.Mode}");
                Advance();
                break;

            case "chestfill":
            {
                var cell = step.Pos!.Value;
                var chest = world.Stations.Chests.Open(world.GetChunkManager(), (int)cell.X, (int)cell.Y, (int)cell.Z)
                            ?? throw new InvalidOperationException($"chestfill: no chest at {cell}");
                var put = ChestTransfer.Place(chest, ContentRegistry.Require(step.Block!), step.Count);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} chest fill {put} {step.Block} at {cell}");
                Advance();
                break;
            }

            case "glassfilter":
                world.Openables.ChestFilter.Search(step.Text!);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} glass filter '{step.Text}'");
                Advance();
                break;

            case "chestrow":
                RunUi("chestrow", u => u.PickChestRow(step.Row - 1, step.On));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} chest row {step.Row}");
                Advance();
                break;

            case "sideconfig":
                RunUi("sideconfig", u => u.SideConfig(step.Action!, step.Pos, step.Row - 1, step.Text, step.On, step.Select));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} sideconfig {step.Action}");
                Advance();
                break;

            case "stationtools":
                RunUi("stationtools", u => u.StationTools(step.Action!, step.Pos, step.Row - 1));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} stationtools {step.Action}");
                Advance();
                break;

            case "orbtable":
                RunUi("orbtable", u => u.OrbTable(step.Action!, step.Pos, step.Text, step.Row));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} orbtable {step.Action} {step.Text}");
                Advance();
                break;

            case "site":
                RunUi("site", u => u.Site(step.Action!, step.Text));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} site {step.Action} {step.Text}");
                Advance();
                break;

            case "book":
                RunUi("book", u => u.Book(step.Action!, step.Tab, step.Text, step.Row));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} book {step.Action} {step.Tab} {step.Text}");
                Advance();
                break;

            case "fish":
                Fish(step);
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} fish {step.Action} {step.Text}");
                Advance();
                break;

            case "forge":
                RunUi("forge", u => u.Forge(step.Action!, step.Pos, step.Row - 1));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} forge {step.Action}");
                Advance();
                break;

            case "quests":
                RunUi("quests", u => u.Quests(step.Action!, step.Text, step.Scale, step.Point));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} quests {step.Action} {step.Text}");
                Advance();
                break;

            case "menu":
                RunUi("menu", u => u.Menu(step.Action!, step.On, step.Mode, step.Tab, step.Progress, step.Character));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} menu {step.Action}{(step.Tab != null ? $" ({step.Tab})" : "")}");
                Advance();
                break;

            case "map":
                RunUi("map", u => u.Map(step.Action!, step.Scale, step.Point));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} map {step.Action}");
                Advance();
                break;

            case "waypoint":
                RunUi("waypoint", u => u.Waypoint(step.Action!, step.Text, step.Row - 1, step.Point));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} waypoint {step.Action} {step.Text}");
                Advance();
                break;

            case "compass":
                RunUi("compass", u => u.Compass(step.Action!, step.Text));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} compass {step.Action} {step.Text}");
                Advance();
                break;

            case "chat":
                RunUi("chat", u => u.Chat(step.Action!, step.Text));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} chat {step.Action} {step.Text}");
                Advance();
                break;

            case "waystone":
                RunUi("waystone", u => u.Waystone(step.Action!, step.Pos, step.Text, step.Row - 1));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} waystone {step.Action}");
                Advance();
                break;

            case "circle":
                RunUi("circle", u => u.SetCircleOpen(step.On, step.Slot > 0 ? step.Slot - 1 : null));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} circle {(step.On ? "open" : "closed")}");
                Advance();
                break;

            case "learn":
                RunUi("learn", u => u.LearnAspect(step.Text!));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} learn {step.Text}");
                Advance();
                break;

            case "orb":
                // Slot 0 is the first free place, 1 the heart, 2 to 5 the ring
                RunUi("orb", u => u.PlaceOrb(step.Text!, step.Slot == 0 ? null : step.Slot - 2));
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} orb {step.Text}");
                Advance();
                break;

            case "bind":
                RunUi("bind", u => u.BindSpell());
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} bind");
                Advance();
                break;

            case "screenshot":
                ScreenshotPath = Path.Combine(scenario.OutputDir, $"{_step + 1:D2}-{step.ShotName}.png");
                ScreenshotHideHud = step.HideHud;
                TakeScreenshot = true;
                Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} screenshot -> {ScreenshotPath}");
                Advance();
                break;
        }
    }

    private void TickTimed(double deltaTime, VisualStep step, string label)
    {
        if (_timeLeft <= 0f)
        {
            _timeLeft = step.Seconds;
            Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} {label} {step.Seconds}s");
        }

        _timeLeft -= (float)deltaTime;
        if (_timeLeft <= 0f)
        {
            _timeLeft = 0f;
            _keys.ReleaseAll();
            Advance();
        }
    }

    // A plain give: the item lands in the inventory and is put to use, so a shot shows it
    private void Give(ushort id, VisualStep step)
    {
        world.Inventory.Add(id, step.Count);
        if (Inventory.CategoryOf(id) == InventoryCategory.Gear)
        {
            // A piece of gear is put on, in its first fitting slot, so a shot shows it worn
            var worn = world.Inventory.GearEntries().Where(t => t.ItemId == id).Select(t => t.InstanceId)
                .DefaultIfEmpty(-1).Max();
            if (worn >= 0) world.Inventory.Equipment.TryEquipAuto(worn);
        }
        else if (Inventory.CategoryOf(id) == InventoryCategory.Tools)
        {
            // A tool arrives as a new instance: put the newest one of that id in hand
            var newest = world.Inventory.ToolEntries().Where(t => t.ItemId == id).Select(t => t.InstanceId).DefaultIfEmpty(-1).Max();
            if (newest >= 0 && world.Inventory.ToolInstanceAt(world.Inventory.SelectedIndex) != newest)
                world.Inventory.EquipTool(world.Inventory.SelectedIndex, newest);
        }
        else if (world.Inventory.IdAt(world.Inventory.SelectedIndex) != id)
            world.Inventory.EquipStackable(world.Inventory.SelectedIndex, id);
        Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} give {step.Count} {step.Block}");
    }

    // A give of a crucible with a "metal": one vessel holding that molten material, to its capacity or the step's ml, in hand
    private void GiveFilledCrucible(ushort id, VisualStep step)
    {
        if (ItemRegistry.TryGet(id) is not CrucibleItem crucible)
            throw new InvalidOperationException($"Step {_step + 1} gives {step.Block} a metal, but only a crucible holds one.");
        var material = ContentRegistry.MoltenMaterialByName(step.Metal!)
            ?? throw new InvalidOperationException($"Step {_step + 1} gives an unknown molten metal '{step.Metal}'.");
        var ml = step.Ml > 0 ? Math.Min(step.Ml, crucible.CrucibleCapacityMl) : crucible.CrucibleCapacityMl;
        var stack = CrucibleInventory.Add(world.Inventory, id, new CrucibleComponent(material.Id, ml, 0))
            ?? throw new InvalidOperationException($"Step {_step + 1} gives {step.Block}, but the tools pool is full.");
        if (world.Inventory.SelectedToolInstance != stack.InstanceId)
            world.Inventory.EquipTool(world.Inventory.SelectedIndex, stack.InstanceId);
        Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} give {step.Block} with {ml} ml of {step.Metal}");
    }

    // A give with a rarity: each piece is rolled at it (seeded by the step, so a run is repeatable) and left unworn,
    // so the Gear list shows every piece; only gear rolls one
    private void GiveRolled(ushort id, Rarity rarity, VisualStep step)
    {
        if (ItemRegistry.TryGet(id) is not GearItem gear)
            throw new InvalidOperationException($"Step {_step + 1} gives {step.Block} a rarity, but only gear rolls one.");
        for (var i = 0; i < step.Count; i++)
            if (!world.Inventory.AddRolledGear(id, GearRoller.Roll(gear, rarity, (ulong)(_step * 64 + i))))
                throw new InvalidOperationException($"Step {_step + 1} gives {step.Block}, but the gear pool is full.");
        Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} give {step.Count} {step.Block} ({rarity})");
    }

    /// <summary>An <c>effect</c> step: the effect name is validated here rather than at parse time, so
    /// parsing stays registry-free; an unknown name warns and the step is skipped.</summary>
    // A bloomery at the step's anchor (BuildStructure), loaded with the step's ore and fuel; a lit one burns at the
    // step's heat, and with "bellows" a bellows stands against each tuyere
    private void BuildBloomery(VisualStep step)
    {
        var type = ContentRegistry.RequireBlock("bloomery");
        var anchor = BuildStructure(step, type);

        var bloomeries = world.Stations.Smithing.Bloomeries;
        bloomeries.Ensure(anchor, step.State & 3, type.Id);
        for (var i = 0; i < step.Ore; i++)
            bloomeries.TryAddOre(anchor, type.Bloomery!.OreId);
        var fuel = ContentRegistry.RequireItem("coal");
        for (var i = 0; i < step.Fuel; i++)
            bloomeries.TryAddFuel(anchor, fuel);
        if (step.On && bloomeries.Ignite(anchor))
            bloomeries.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!.Heat = step.Heat;
    }

    // A kiln (the step's "block": any kiln anchor, the mud brick kiln or the alloy furnace) at the step's anchor,
    // loaded with the step's coal, optionally holding an empty crucible, and lit when asked
    private void BuildKiln(VisualStep step)
    {
        var type = ContentRegistry.RequireBlock(step.Block!);
        if (type.Kiln == null)
            throw new InvalidOperationException($"Step {_step + 1} builds kiln '{step.Block}', which is not a kiln anchor.");
        // A one-cell stove is set down as itself, facing the step's state; a multiblock kiln is built and converted
        var anchor = type.Multiblock == null ? SetStove(step, type) : BuildStructure(step, type);

        var kilns = world.Stations.Kilns;
        kilns.Ensure(anchor, step.State & 3, type.Id);
        var fuel = ContentRegistry.RequireItem("coal");
        for (var i = 0; i < step.Fuel; i++)
            kilns.TryAddFuel(anchor, fuel);
        if (step.Crucible)
            kilns.TryPlaceCrucible(anchor, ContentRegistry.RequireItem("crucible").Id, default);
        var brick = ContentRegistry.RequireItem("fireclay_brick_raw").Id;
        for (var i = 0; i < step.Bake; i++)
            kilns.TryLoadBake(anchor, brick);
        if (step.On)
            kilns.Ignite(anchor);
    }

    // A one-cell kiln (a stove) at the step's position, facing its state
    private Vector3 SetStove(VisualStep step, BlockType type)
    {
        var cell = step.Pos!.Value;
        var chunks = world.GetChunkManager();
        var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
            ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
        chunk.PlaceBlockAt(cell, type.Id, chunks, (byte)(step.State & 3));
        return cell;
    }

    // The structure of a multiblock anchor at the step's position, built the way the converter builds one (the blocks of
    // its pattern, converted in place, facing the step's state), with a bellows against each tuyere when asked
    private Vector3 BuildStructure(VisualStep step, BlockType type)
    {
        var anchor = step.Pos!.Value;
        var chunks = world.GetChunkManager();
        var touched = new HashSet<Vector3>();
        foreach (var part in type.Multiblock!.CellsAt(step.State & 3))
        {
            var cell = anchor + part.Offset;
            var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
                ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
            chunk.PlaceBlockAt(cell, part.Cell.Id, chunks, 0);
        }
        Multiblock.Convert(chunks, anchor, step.State & 3, type, touched);
        if (step.Bellows)
            PlaceBellows(chunks, anchor, step.State & 3, type, touched);
        foreach (var chunkPos in touched)
            if (chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                chunk.RemeshAfterBatchEdit(chunks);
        return anchor;
    }

    // A bellows on every cell where a tuyere of the bloomery at anchor (turned to facing) works it
    private void PlaceBellows(ChunkManager chunks, Vector3 anchor, int facing, BlockType bloomery, HashSet<Vector3> touched)
    {
        var bellows = ContentRegistry.RequireBlock("bellows");
        var size = bloomery.Multiblock!.Size.X;
        for (var dx = -1; dx <= size; dx++)
        for (var dy = 0; dy < size; dy++)
        for (var dz = -1; dz <= size; dz++)
        {
            if (!bloomery.Bloomery!.IsTuyere((dx, dy, dz), facing, size)) continue;
            var cell = anchor + new Vector3(dx, dy, dz);
            var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
                ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
            chunk.PlaceBlockAt(cell, bellows.Id, chunks, 0);
            touched.Add(chunk.Position);
        }
    }

    // A work station (the step's block, an anvil by default) at the step's cell with the step's input stacked on it,
    // and the step's recipe picked with its hits
    private void BuildAnvil(VisualStep step)
    {
        var type = ContentRegistry.RequireBlock(step.Block ?? "anvil");
        var cell = step.Pos!.Value;
        var chunks = world.GetChunkManager();
        var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
            ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
        chunk.PlaceBlockAt(cell, type.Id, chunks, 0);
        var anvils = world.Stations.Smithing.WorkStations;
        anvils.Ensure(cell, type.Id);
        if (step.Metal == null) return;
        // A scenario names the metal cold; an anvil takes it hot
        var metal = ContentRegistry.RequireItem(step.Metal).Id;
        if (type.WorkStation?.Recipes == HotMetals.Forge) metal = HotMetals.HotOf(metal);
        for (var i = 0; i < step.Count; i++)
            if (!anvils.TryStack(cell, metal))
                throw new InvalidOperationException(
                    $"Step {_step + 1} stacks {step.Count} {step.Metal}, which that station does not take or more than its stack holds.");
        if (step.Select == null) return;
        if (!ContentFiles.TryResolve(step.Select, out var selected) || !anvils.TrySelect(cell, selected))
            throw new InvalidOperationException(
                $"Step {_step + 1} picks {step.Select}, which no recipe of that station offers for {step.Count} {step.Metal}.");
        var state = anvils.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;
        state.Hits = Math.Clamp(step.Hits, 0, state.Selected!.Hits - 1);
    }

    // A barrel at the step's cell with the step's contents in it, as a save would name them
    private void BuildBarrel(VisualStep step)
    {
        var type = ContentRegistry.RequireBlock("barrel");
        var cell = step.Pos!.Value;
        var chunks = world.GetChunkManager();
        var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
            ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
        chunk.PlaceBlockAt(cell, type.Id, chunks, 0);
        var unknown = new List<string>();
        world.Stations.Smithing.Barrels.Ensure(cell, type.Id).Contents = BarrelSaveCodec.Import(step.Barrel, type.Barrel!, unknown);
        if (unknown.Count > 0) throw new InvalidOperationException($"Step {_step + 1} fills a barrel with {string.Join(", ", unknown)}, which no barrel holds.");
    }

    // A drying rack at the step's cell with the step's count of its "metal" (or its first recipe's input) hung on it, the first
    // "fuel" of them dry and salted, "ore" more salt rubbed into the rest
    private void BuildRack(VisualStep step)
    {
        var type = ContentRegistry.RequireBlock(step.Block!);
        if (type.Drying is not { } profile)
            throw new InvalidOperationException($"Step {_step + 1} hangs things on '{step.Block}', which is no drying rack.");
        var cell = step.Pos!.Value;
        var chunks = world.GetChunkManager();
        var chunk = chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)
            ?? throw new InvalidOperationException($"Step {_step + 1} builds at {cell}, which is not in a loaded chunk.");
        chunk.PlaceBlockAt(cell, type.Id, chunks, 0);
        var racks = world.Stations.Smithing.Racks;
        racks.Ensure(cell, type.Id);
        var state = racks.StateAt((int)cell.X, (int)cell.Y, (int)cell.Z)!;
        var recipe = step.Metal == null ? profile.Recipes[0]
            : (ContentFiles.TryResolve(step.Metal, out var input) ? profile.RecipeFor(input) : null)
              ?? throw new InvalidOperationException($"Step {_step + 1} hangs '{step.Metal}' on '{step.Block}', which does not dry it.");
        var salt = step.Ore;
        Array.Clear(state.Pegs);
        for (var i = 0; i < Math.Min(step.Count, profile.FitsOf(recipe)); i++)
        {
            var dry = i < step.Fuel;
            var rubbed = dry ? recipe.CatalystCount : Math.Min(salt, recipe.CatalystCount);
            if (!dry) salt -= rubbed;
            state.Pegs[i] = new RackPeg(recipe.InputId, dry ? recipe.Seconds : 0f, (byte)rubbed);
        }
    }

    private void ApplyEffect(VisualStep step)
    {
        var label = $"[visual] {_step + 1}/{scenario.Steps.Count} effect {step.Effect} on {step.Target} (x{step.Scale})";
        if (!StatusEffectRegistry.Contains(step.Effect!))
        {
            Log.Warn($"{label}: no status effect '{step.Effect}' is registered; skipped.");
            return;
        }

        if (step.Target == "player")
        {
            var applied = world.LocalPlayer.ApplyPlayerEffect(step.Effect!, step.Scale);
            Log.WriteLine(applied ? label : $"{label}: refused (immune or dead)");
            return;
        }

        var count = 0;
        foreach (var mob in world.Mobs)
        {
            if (StatusEffects.Apply(mob, step.Effect!, step.Scale))
                count++;
        }
        Log.WriteLine($"{label}: {count} mob(s)");
    }

    /// <summary>A <c>cast</c> step: the part keys (a <c>&gt;</c> entry starts a payload stage) are resolved here
    /// rather than at parse time, so parsing stays registry-free; an unknown key or an invalid design stops the run.</summary>
    private void Cast(VisualStep step)
    {
        if (!SpellDesign.TryParse(step.Parts, out var design, out var missing))
            throw new InvalidOperationException($"Step {_step + 1} (cast): no spell part '{missing}'.");
        var spells = world.Spells
                     ?? throw new InvalidOperationException($"Step {_step + 1} (cast): this world casts no spells.");
        if (!spells.TestCast(design))
            throw new InvalidOperationException(
                $"Step {_step + 1} (cast): '{string.Join(", ", step.Parts)}' is not a valid spell.");
    }

    // A UI step runs against the live UI; a refusal (no world playing, a creative row, no staff) stops the run
    // naming the step, like the other run-time checks.
    // The rod's menu goes through the live UI; the cast, the bite, the held buttons and the reel act on the world's
    // fishing as the rod's input does in singleplayer
    private void Fish(VisualStep step)
    {
        var context = world.LocalPlayer.LocalContext();
        switch (step.Action)
        {
            case "menu" or "bait":
                RunUi("fish", u => u.Fish(step.Action!, step.Text));
                return;
            case "cast":
                if (!world.Fishing.Cast(context, step.Scale, world.GetChunkManager()))
                    throw new InvalidOperationException($"Step {_step + 1} (fish cast) cast nothing: select a rod with no line out.");
                world.Player.ReleaseThrow(step.Scale);
                return;
            case "bite":
                // A fish that already bit by itself is as good as a forced one
                if (world.Fishing.IsPlaying(world.Angling.LocalAnglerId)) return;
                if (!world.Fishing.ForceBite(world.Angling.LocalAnglerId, world.Populations.Wildlife))
                {
                    var lure = world.Fishing.LureOf(world.Angling.LocalAnglerId);
                    throw new InvalidOperationException($"Step {_step + 1} (fish bite) found no calm fish near a floating lure "
                        + $"(lure {lure?.Position}, floating {lure?.InWater}, bitten {lure?.IsBitten}).");
                }
                return;
            case "hold":
                world.Fishing.SetInput(world.Angling.LocalAnglerId, step.Text == "left", step.Text == "right");
                return;
            case "reel":
                world.Fishing.Reel(context);
                return;
        }
    }

    private void RunUi(string op, Action<IScenarioUi> action)
    {
        if (ui == null)
            throw new InvalidOperationException($"Step {_step + 1} ({op}) needs the live UI, which this run has none of.");
        try
        {
            action(ui);
        }
        catch (InvalidOperationException e)
        {
            throw new InvalidOperationException($"Step {_step + 1} ({op}): {e.Message}", e);
        }
    }

    // A grid step's (gx, gz)th point: the step's position moved Spacing blocks per neighbor along X and Z
    private static Vector3 GridPoint(VisualStep step, int gx, int gz) =>
        step.Pos!.Value + new Vector3(gx * step.Spacing, 0f, gz * step.Spacing);

    // One spawn of a spawn step. The entity name is validated here rather than at parse time, so parsing stays
    // registry-free for the tests.
    private void SpawnAt(VisualStep step, Vector3 feet)
    {
        if (step.SnapToGround)
        {
            if (!world.GetChunkManager().TryGroundHeight((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), out var ground))
                throw new InvalidOperationException(
                    $"Step {_step + 1} spawns on column ({feet.X}, {feet.Z}), whose ground height is unavailable.");
            feet.Y = ground + 1;
        }
        if (!world.Director.SpawnEntity(step.Entity!, feet, step.Size, step.Tier))
            throw new InvalidOperationException(
                $"Step {_step + 1} cannot spawn '{step.Entity}': an unknown entity, or the mob hard cap is full.");
        Log.WriteLine($"[visual] {_step + 1}/{scenario.Steps.Count} spawn {step.Entity} (size {step.Size}, tier {step.Tier}) at {feet}");
    }

    // One tree of a grow step, on the ground of the column under the point
    private void GrowAt(VisualStep step, Vector3 point)
    {
        var gx = (int)MathF.Floor(point.X);
        var gz = (int)MathF.Floor(point.Z);
        if (!world.GetChunkManager().TryGroundHeight(gx, gz, out var growGround))
            throw new InvalidOperationException(
                $"Step {_step + 1} grows on column ({gx}, {gz}), whose ground height is unavailable.");
        var result = world.Trees.TryGrowTree(step.Species!, gx, growGround + 1, gz, step.GrowSteps);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Step {_step + 1} could not grow {step.Species} on column ({gx}, {gz}): {result.Status}.");
        Log.WriteLine(
            $"[visual] {_step + 1}/{scenario.Steps.Count} grow {step.Species} at ({gx}, {gz}): "
            + $"{result.Status}, +{result.NodesAdded} nodes, {result.CellsWritten} cells");
    }

    private void Advance() => _step++;
}
