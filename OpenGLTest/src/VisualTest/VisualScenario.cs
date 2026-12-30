using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Silk.NET.Input;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Items;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Player.Look;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.UI.Menus.Character;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.VisualTest;

/// <summary>
/// One parsed visual-scenario step. Parsing and validation are GL-free so the xUnit suite
/// covers them; only <see cref="VisualDirector"/> touches the window.
/// </summary>
public sealed class VisualStep
{
    public required string Op { get; init; }
    public Vector3? Pos { get; init; }
    public float? Yaw { get; init; }
    public float? Pitch { get; init; }

    /// <summary>How far the loading screen's reveal is held for a <c>menu</c> step's <c>reveal</c> page, 0..1; null plays it.</summary>
    public float? Progress { get; init; }

    /// <summary>What a <c>menu</c> step does to the character page.</summary>
    public CharacterPageStep? Character { get; init; }
    public float Seconds { get; init; }
    public Key[] Keys { get; init; } = [];
    public string ShotName { get; init; } = "shot";
    public bool HideHud { get; init; }
    public string? Block { get; init; }
    public int Count { get; init; } = 1;

    /// <summary>The rarity a <c>give</c> step rolls a gear piece at (left unworn); null gives the plain item.</summary>
    public Rarity? Rarity { get; init; }

    public bool On { get; init; } = true;

    /// <summary>A <c>throw</c> step's <c>"all"</c> (the whole stack, as Ctrl+Q) or a <c>drop</c> step's <c>"pile"</c>
    /// (one pile carrying the count instead of that many loose drops).</summary>
    public bool Whole { get; init; }

    /// <summary>The entity name a <c>spawn</c> step creates (resolved at run time), or the kind an <c>aim</c> step looks
    /// for (null: any mob).</summary>
    public string? Entity { get; init; }

    /// <summary>The size a <c>spawn</c> step gives a slime (1 when the step names none; other
    /// kinds ignore it).</summary>
    public int Size { get; init; } = 1;

    /// <summary>The depth tier a <c>spawn</c> step gives a cave mob (0 when the step names none, and the mob then
    /// takes the depth tier of its feet; other kinds ignore it), or the level of a <c>fringedistance</c> or <c>florapush</c> step.</summary>
    public int Tier { get; init; }

    /// <summary>True when a <c>spawn</c> step gave only <c>[x, z]</c>, and always for a <c>grow</c>
    /// step: the feet (or the tree's root search) go on top of the terrain column there, and
    /// <see cref="Pos"/>'s Y is ignored.</summary>
    public bool SnapToGround { get; init; }

    /// <summary>The tree species a <c>grow</c> step grows (resolved at run time).</summary>
    public string? Species { get; init; }

    /// <summary>The growth pulses a <c>grow</c> step runs.</summary>
    public int GrowSteps { get; init; }

    /// <summary>How many columns along X a <c>spawn</c> or <c>grow</c> step repeats over (its <c>grid</c>; 1 by
    /// default), <see cref="Spacing"/> apart starting at <see cref="Pos"/>.</summary>
    public int GridX { get; init; } = 1;

    /// <summary>How many rows along Z a <c>spawn</c> or <c>grow</c> step repeats over (its <c>grid</c>; 1 by
    /// default).</summary>
    public int GridZ { get; init; } = 1;

    /// <summary>The distance in blocks between a <c>grid</c>'s neighbors.</summary>
    public float Spacing { get; init; } = DefaultGridSpacing;

    /// <summary>A <c>grid</c>'s spacing when the step names none.</summary>
    public const float DefaultGridSpacing = 8f;

    /// <summary>Health a <c>damage</c> step takes off every live mob, or off the player.</summary>
    public int Amount { get; init; }

    /// <summary>Who a <c>damage</c> or <c>effect</c> step reaches: <c>mobs</c> (the default, every
    /// live mob) or <c>player</c> (the local player's health pool), and the gauge a <c>climate</c> step sets
    /// (<c>cold</c> or <c>heat</c>).</summary>
    public string Target { get; init; } = "mobs";

    /// <summary>The status effect an <c>effect</c> step applies (resolved at run time).</summary>
    public string? Effect { get; init; }

    /// <summary>The duration scale an <c>effect</c> step applies its effect with (1 when the step
    /// names none), the Bloom setting a <c>bloom</c> step sets (its <c>strength</c>), the share of gravity a
    /// <c>launch</c> step's projectile falls under (its <c>gravity</c>), and the 0..1 level a <c>climate</c> step sets
    /// its gauge to (its <c>level</c>).</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>The velocity, in blocks per second, a <c>launch</c> step's projectile leaves <see cref="Pos"/> at.</summary>
    public Vector3 Velocity { get; init; }

    /// <summary>The camera mode a <c>view</c> step selects (<c>first</c>, <c>shoulder</c> or <c>orbit</c>), or the kind of
    /// puzzle a <c>garden</c> or <c>gardenplay</c> step looks for.</summary>
    public string? Mode { get; init; }

    /// <summary>What a <c>player</c> step makes the player's model do (<c>hurt</c>, <c>punch</c>,
    /// <c>slice</c>, <c>slicereturn</c> (the buffered return slice), <c>cut</c>, <c>backcut</c>,
    /// <c>chop</c>, <c>equip</c>, <c>charge</c>, <c>release</c>, <c>die</c> or <c>revive</c>), or what a
    /// <c>waystone</c>, <c>forge</c> or <c>chat</c> step does to its screen (see <see cref="IScenarioUi.Waystone"/>,
    /// <see cref="IScenarioUi.Chat"/>).</summary>
    public string? Action { get; init; }

    /// <summary>The hotbar slot a <c>select</c> step picks, 1-based like the number keys.</summary>
    public int Slot { get; init; }

    /// <summary>The spell part keys (<c>&lt;kind&gt;/&lt;name&gt;</c>) a <c>cast</c> step fires, in
    /// recipe order (resolved at run time).</summary>
    public string[] Parts { get; init; } = [];

    /// <summary>The character a <c>character</c> step gives the player or a <c>standin</c> step the stand-in; null leaves it.</summary>
    public PlayerLook? Look { get; init; }

    /// <summary>How many consecutive frames a <c>channel</c> step saves as screenshots (0 for none), starting
    /// <see cref="ShotAt"/> seconds into the hold.</summary>
    public int Shots { get; init; }

    /// <summary>Seconds into a <c>channel</c> step its first screenshot is taken.</summary>
    public float ShotAt { get; init; }

    /// <summary>Seconds a <c>channel</c> step holds a spell that charges before it lets it go; 0 for a tap. For a
    /// <c>player</c> step's <c>shoot</c>, the draw (0..1) the bow is let go at, a full one by default.</summary>
    public float Charge { get; init; }

    /// <summary>The [E] panel tab a <c>tab</c> step opens (<c>blocks</c>, <c>tools</c>, <c>misc</c> or
    /// <c>crafting</c>), or the settings tab a <c>menu</c> step shows (<c>general</c> or <c>graphics</c>).</summary>
    public string? Tab { get; init; }

    /// <summary>The text a <c>search</c> step types into the [E] panel's search field, or a <c>waystone</c> or
    /// <c>chat</c> step's <c>type</c> types into its field, or the name of a <c>standin</c>.</summary>
    public string? Text { get; init; }

    /// <summary>The listed row a <c>row</c> step picks, 1-based from the top of the list, or which of its kind a <c>garden</c> step
    /// stands in, from 0.</summary>
    public int Row { get; init; }

    /// <summary>The state byte a <c>setblock</c> step writes (a facing, for a chest); 0 by default.</summary>
    public int State { get; init; }

    /// <summary>Where a <c>hover</c> step puts the pointer, in canvas units; null clears the scripted pointer.</summary>
    public Vector2? Point { get; init; }

    /// <summary>Units of ore a <c>bloomery</c> step loads.</summary>
    public int Ore { get; init; }

    /// <summary>What a <c>barrel</c> step fills its barrel with; null leaves it empty.</summary>
    public StationSaveData.BarrelContentsData? Barrel { get; init; }

    /// <summary>Whether a <c>kiln</c> step stands an empty crucible in the hearth.</summary>
    public bool Crucible { get; init; }

    /// <summary>Units of fuel a <c>bloomery</c> or <c>kiln</c> step loads.</summary>
    public int Fuel { get; init; }

    /// <summary>Raw fire bricks a <c>kiln</c> step loads into its bake chamber.</summary>
    public int Bake { get; init; }

    /// <summary>The heat (0..1) a lit <c>bloomery</c> step holds the fire at.</summary>
    public float Heat { get; init; }

    /// <summary>Whether a <c>bloomery</c> step also sets a bellows against each of its tuyeres.</summary>
    public bool Bellows { get; init; }

    /// <summary>Hammer hits an <c>anvil</c> step has already put in the recipe it picks (<see cref="Select"/>).</summary>
    public int Hits { get; init; }

    /// <summary>The forge metal an <c>anvil</c> step stacks (<see cref="Count"/> of it); null for a bare anvil. On a
    /// <c>give</c> of a crucible, the molten material it comes filled with, to its capacity or <see cref="Ml"/>.</summary>
    public string? Metal { get; init; }

    /// <summary>The milliliters of <see cref="Metal"/> a <c>give</c> puts in its vessel; 0 fills it.</summary>
    public int Ml { get; init; }

    /// <summary>The result (an item name) of the forge recipe an <c>anvil</c> step picks for its stack; null picks
    /// none.</summary>
    public string? Select { get; init; }

    /// <summary>The tower floor (0 = the ground floor) a <c>towerclear</c> step clears, or the garden floor (1 to 3) of a
    /// <c>garden</c> step's space; 0 by default.</summary>
    public int Floor { get; init; }

    /// <summary>Where a <c>track</c> step's span ends.</summary>
    public Vector3? To { get; init; }

    /// <summary>The garden statue a <c>statue</c> step stands (<see cref="ScenarioStatues"/>), holding <see cref="Block"/>.</summary>
    internal GardenStatueSpot? Statue { get; init; }
}

/// <summary>
/// A scripted in-game run: teleport/look/wait/walk/mine/place/fly/creative/give/spawn/grow/damage/effect/cast/screenshot steps loaded from
/// JSON (<c>VOXEL_SCRIPT</c>), driving the real world-update functions for agent screenshots.
/// </summary>
public sealed class VisualScenario
{
    public string Name { get; }
    public string OutputDir { get; }
    public IReadOnlyList<VisualStep> Steps { get; }

    /// <summary>The profiling world the scenario plays in instead of worldgen (its <c>testWorld</c> object), or null
    /// for the normal generated world.</summary>
    public TestWorldLayout? TestWorld { get; }

    /// <summary>Whether the scenario hosts its world and plays it as the joined client (<c>"hosted": true</c>).</summary>
    public bool Hosted { get; private init; }

    private VisualScenario(string name, string outputDir, List<VisualStep> steps, TestWorldLayout? testWorld)
    {
        Name = name;
        OutputDir = outputDir;
        Steps = steps;
        TestWorld = testWorld;
    }

    public static VisualScenario Load(string path)
    {
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Visual scenario '{path}' cannot be read: {e.Message}", e);
        }

        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            return Parse(json, name);
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"Visual scenario '{path}' is not valid JSON: {e.Message}", e);
        }
    }

    /// <summary>Loads the <c>VOXEL_SCRIPT</c> scenario at <paramref name="path"/>: null when none is named, or
    /// (logged) when it does not load, and the run then plays the plain dev world.</summary>
    public static VisualScenario? TryLoad(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            return Load(path.Trim());
        }
        catch (Exception e)
        {
            Log.WriteLine($"Ignoring {LaunchMode.ScriptVariable}=\"{path}\": {e.Message}");
            return null;
        }
    }

    /// <summary>Parses scenario JSON directly; <paramref name="name"/> stands in for the
    /// file name (output folder default and error context).</summary>
    public static VisualScenario Parse(string json, string name)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var root = document.RootElement;

        var outputDir = root.TryGetProperty("output", out var output)
            ? output.GetString() ?? ""
            : "";
        if (string.IsNullOrWhiteSpace(outputDir))
            outputDir = Path.Combine("visual", name);

        var steps = new List<VisualStep>();
        if (root.TryGetProperty("steps", out var stepsElement))
        {
            var index = 0;
            foreach (var element in stepsElement.EnumerateArray())
                steps.Add(ParseStep(element, ++index));
        }

        var testWorld = root.TryGetProperty("testWorld", out var testWorldElement)
            ? TestWorldLayout.Parse(testWorldElement)
            : null;
        var hosted = root.TryGetProperty("hosted", out var hostedElement) && hostedElement.GetBoolean();
        if (hosted && testWorld != null)
            throw new InvalidDataException("A hosted scenario plays the generated world; it takes no testWorld.");
        return new VisualScenario(name, outputDir, steps, testWorld) { Hosted = hosted };
    }

    private static VisualStep ParseStep(JsonElement element, int index)
    {
        if (!element.TryGetProperty("op", out var opElement) || opElement.GetString() is not { } op)
            throw new InvalidOperationException($"Step {index} has no 'op'.");

        return op.ToLowerInvariant() switch
        {
            "teleport" => new VisualStep
            {
                Op = "teleport",
                Pos = ReadPos(element, index, "teleport"),
                Yaw = ReadOptionalFloat(element, "yaw"),
                Pitch = ReadOptionalFloat(element, "pitch"),
            },
            // A place in the nearest Lost Garden, or in the nearest with a puzzle of "kind" (ScenarioGarden): the floor is 1 to 3
            // or 0 for any, the index counts from 0
            "garden" => new VisualStep
            {
                Op = "garden",
                Action = ReadChoice(element, index, "garden", "at", ScenarioGarden.Places),
                Floor = ReadInt(element, "floor"),
                Row = ReadInt(element, "index"),
                Mode = ReadPuzzleKind(element, index, "garden"),
            },
            // What players do to that garden (ScenarioGarden.Play); "at" is a garden step's place, a floor of 0 is any
            "gardenplay" => new VisualStep
            {
                Op = "gardenplay",
                Action = ReadChoice(element, index, "gardenplay", "do", ScenarioGarden.Plays),
                Target = element.TryGetProperty("at", out _)
                    ? ReadChoice(element, index, "gardenplay", "at", ScenarioGarden.Places)
                    : "gate",
                Floor = ReadInt(element, "floor"),
                Row = ReadInt(element, "index"),
                Mode = ReadPuzzleKind(element, index, "gardenplay"),
            },
            "look" => new VisualStep
            {
                Op = "look",
                Yaw = ReadOptionalFloat(element, "yaw"),
                Pitch = ReadOptionalFloat(element, "pitch"),
            },
            "wait" => new VisualStep { Op = "wait", Seconds = ReadSeconds(element, index) },
            "walk" => new VisualStep
            {
                Op = "walk",
                Seconds = ReadSeconds(element, index),
                Keys = ReadKeys(element, index),
            },
            "mine" => new VisualStep { Op = "mine", Seconds = ReadSeconds(element, index) },
            // A tap of the attack button, then the step's seconds for the swing to play out; "keys" may walk meanwhile
            "swing" => new VisualStep
            {
                Op = "swing",
                Seconds = ReadSeconds(element, index),
                Keys = element.TryGetProperty("keys", out _) ? ReadKeys(element, index) : [],
            },
            // On is the click's crouch here ("sneak", off by default)
            "place" => new VisualStep
            {
                Op = "place",
                On = element.TryGetProperty("sneak", out var sneak) && sneak.GetBoolean(),
            },
            "lantern" => new VisualStep { Op = "lantern" },
            "bloom" => new VisualStep
            {
                Op = "bloom",
                Scale = ReadOptionalFloat(element, "strength")
                    ?? throw new InvalidOperationException($"Step {index} (bloom) needs 'strength'."),
            },
            // Action is the leaf style: "style", or without it "on" (true by default) for fancy or fast
            "fancyleaves" => new VisualStep
            {
                Op = "fancyleaves",
                Action = element.TryGetProperty("style", out _)
                    ? ReadChoice(element, index, "fancyleaves", "style", ["fast", "balanced", "fancy"])
                    : !element.TryGetProperty("on", out var fancyOn) || fancyOn.GetBoolean() ? "fancy" : "fast",
            },
            "fringedistance" => new VisualStep { Op = "fringedistance", Tier = ReadInt(element, "level") },
            "florapush" => new VisualStep { Op = "florapush", Tier = ReadInt(element, "level") },
            "prime" => new VisualStep { Op = "prime", Pos = ReadPos(element, index, "prime") },
            "fly" => new VisualStep
            {
                Op = "fly",
                On = !element.TryGetProperty("on", out var on) || on.GetBoolean(),
            },
            "creative" => new VisualStep
            {
                Op = "creative",
                On = !element.TryGetProperty("on", out var creativeOn) || creativeOn.GetBoolean(),
            },
            // The player's own character for this run: "look" as the settings file holds one ("hair": "short",
            // "hairColor": "#5A3A22", ...), whatever it leaves out at its default
            "character" => new VisualStep { Op = "character", Look = ReadLook(element) ?? PlayerLook.Default },
            // The player reaches an age, as if by making its metal: the UI's look follows, with its line on the screen
            "age" => new VisualStep { Op = "age", Action = ReadChoice(element, index, "age", "age", ["oak", "bronze", "steel", "magmasteel"]) },
            "hidebody" => new VisualStep
            {
                Op = "hidebody",
                On = !element.TryGetProperty("on", out var hideBodyOn) || hideBodyOn.GetBoolean(),
            },
            "give" => new VisualStep
            {
                Op = "give",
                Block = ReadGiveBlock(element, index),
                Count = ReadGiveCount(element, index),
                Rarity = ReadGiveRarity(element, index),
                Metal = element.TryGetProperty("metal", out var giveMetal) ? giveMetal.GetString() : null,
                Ml = element.TryGetProperty("ml", out var giveMl) ? giveMl.GetInt32() : 0,
            },
            "pour" => new VisualStep { Op = "pour", On = !element.TryGetProperty("on", out var pourOn) || pourOn.GetBoolean() },
            "drop" => new VisualStep
            {
                Op = "drop",
                Block = ReadGiveBlock(element, index),
                Count = ReadGiveCount(element, index),
                Pos = ReadPos(element, index, "drop"),
                Whole = element.TryGetProperty("pile", out var pile) && pile.GetBoolean(),
            },
            "launch" => new VisualStep
            {
                Op = "launch",
                Block = ReadGiveBlock(element, index),
                Pos = ReadPos(element, index, "launch"),
                Velocity = ReadVector(element, index, "launch", "velocity"),
                Scale = element.TryGetProperty("gravity", out var gravity) ? (float)gravity.GetDouble() : 1f,
            },
            "spawn" => ReadSpawn(element, index),
            "grow" => ReadGrow(element, index),
            "damage" => new VisualStep
            {
                Op = "damage",
                Amount = element.TryGetProperty("amount", out var amount) && amount.TryGetInt32(out var hp) && hp > 0
                    ? hp
                    : throw new InvalidOperationException($"Step {index} (damage) needs 'amount' above 0."),
                Target = element.TryGetProperty("target", out _)
                    ? ReadChoice(element, index, "damage", "target", ["mobs", "player"])
                    : "mobs",
            },
            "effect" => ReadEffect(element, index),
            "climate" => new VisualStep
            {
                Op = "climate",
                Target = ReadChoice(element, index, "climate", "gauge", ["cold", "heat"]),
                Scale = element.TryGetProperty("level", out var level) && level.ValueKind == JsonValueKind.Number
                        && level.GetDouble() is >= 0.0 and <= 1.0
                    ? (float)level.GetDouble()
                    : throw new InvalidOperationException($"Step {index} (climate) needs 'level' in 0..1."),
            },
            "cast" => ReadCast(element, index),
            "view" => new VisualStep { Op = "view", Mode = ReadChoice(element, index, "view", "mode", ["first", "shoulder", "orbit", "side"]) },
            "player" => new VisualStep
            {
                Op = "player",
                Action = ReadChoice(element, index, "player", "action", ["use", "letgo", "hurt", "punch", "slice", "slicereturn", "cut", "backcut", "chop", "axechop", "axesplit", "hammerstrike", "equip", "charge", "release", "throw", "draw", "nock", "halfdraw", "loose", "shoot", "cast", "slideleft", "slideright", "slideback", "die", "revive", "respawn"]),
                Charge = ReadOptionalFloat(element, "charge") ?? 1f,
            },
            "select" => new VisualStep
            {
                Op = "select",
                Slot = element.TryGetProperty("slot", out var slot) && slot.TryGetInt32(out var s)
                       && s >= 1 && s <= Inventory.SlotCount
                    ? s
                    : throw new InvalidOperationException(
                        $"Step {index} (select) needs 'slot' from 1 to {Inventory.SlotCount}."),
            },
            "swaphands" => new VisualStep { Op = "swaphands" },
            "champion" => new VisualStep
            {
                Op = "champion",
                Pos = ReadPos(element, index, "champion"),
                Text = element.TryGetProperty("trait", out var championTrait) ? championTrait.GetString() : null,
            },
            "guard" => new VisualStep { Op = "guard", On = !element.TryGetProperty("on", out var guardOn) || guardOn.GetBoolean() },
            "aim" => new VisualStep
            {
                Op = "aim",
                Entity = element.TryGetProperty("entity", out var aimEntity) ? aimEntity.GetString() : null,
            },
            "raptor" => new VisualStep
            {
                Op = "raptor",
                Text = ReadChoice(element, index, "raptor", "attack", ["swoop", "volley", "gust", "boulder"]),
            },
            "pharaoh" => new VisualStep
            {
                Op = "pharaoh",
                Text = ReadChoice(element, index, "pharaoh", "move",
                    ["combo", "combospin", "summon", "curse", "sandstep", "pull", "throw", "obelisks", "scarabs", "storm", "judgment", "ward"]),
            },
            "sandworm" => new VisualStep
            {
                Op = "sandworm",
                Text = ReadChoice(element, index, "sandworm", "move",
                    ["call", "leap", "quicksand", "coil", "circle", "ridge", "spit", "tailslam",
                        "stand", "spew", "lob", "brood", "bow", "reel"]),
            },
            "throw" => new VisualStep
                { Op = "throw", Whole = element.TryGetProperty("all", out var all) && all.GetBoolean() },
            "panel" => new VisualStep { Op = "panel", On = ReadOpen(element) },
            "tab" => new VisualStep
            {
                Op = "tab",
                Tab = ReadChoice(element, index, "tab", "tab", ["blocks", "tools", "misc", "gear", "crafting"]),
            },
            "search" => new VisualStep
            {
                Op = "search",
                Text = element.TryGetProperty("text", out var searchText) && searchText.ValueKind == JsonValueKind.String
                    ? searchText.GetString()!
                    : throw new InvalidOperationException($"Step {index} (search) needs a 'text' string."),
                On = element.TryGetProperty("clear", out var clear) && clear.GetBoolean(),
            },
            "row" => new VisualStep
            {
                Op = "row",
                Row = element.TryGetProperty("row", out var rowElement) && rowElement.TryGetInt32(out var row) && row >= 1
                    ? row
                    : throw new InvalidOperationException($"Step {index} (row) needs 'row', a 1-based row from the top of the list."),
            },
            "hover" => ReadHover(element, index),
            "circle" => new VisualStep
            {
                Op = "circle",
                On = ReadOpen(element),
                Slot = element.TryGetProperty("slot", out var circleSlot) && circleSlot.TryGetInt32(out var shownSlot) && shownSlot >= 1
                    ? shownSlot
                    : 0,
            },
            "learn" => new VisualStep
            {
                Op = "learn",
                Text = element.TryGetProperty("aspect", out var learnAspect) && !string.IsNullOrWhiteSpace(learnAspect.GetString())
                    ? learnAspect.GetString()!.Trim()
                    : throw new InvalidOperationException($"Step {index} (learn) needs 'aspect', an aspect id such as fire."),
            },
            "orb" => new VisualStep
            {
                Op = "orb",
                Text = element.TryGetProperty("aspect", out var orbAspect) && !string.IsNullOrWhiteSpace(orbAspect.GetString())
                    ? orbAspect.GetString()!.Trim()
                    : throw new InvalidOperationException($"Step {index} (orb) needs 'aspect', an aspect id such as fire."),
                // 0 the first free place, 1 the heart, 2 to 5 the ring places 1 to 4
                Slot = !element.TryGetProperty("place", out var orbPlace) ? 0
                    : orbPlace.ValueKind == JsonValueKind.String && orbPlace.GetString() == "heart" ? 1
                    : orbPlace.TryGetInt32(out var ringPlace) && ringPlace is >= 1 and <= 4 ? ringPlace + 1
                    : throw new InvalidOperationException($"Step {index} (orb): 'place' is \"heart\" or a ring place 1 to 4."),
            },
            "bind" => new VisualStep { Op = "bind" },
            "track" => new VisualStep
            {
                Op = "track",
                Pos = ReadPos(element, index, "track"),
                To = ReadVector(element, index, "track", "to"),
                Yaw = ReadOptionalFloat(element, "yaw"),
                Mode = element.TryGetProperty("mode", out var trackMode) ? trackMode.GetString() : null,
                Block = element.TryGetProperty("embank", out var embank) ? embank.GetString() : null,
            },
            "wire" => new VisualStep
            {
                Op = "wire",
                Pos = ReadPos(element, index, "wire"),
                To = ReadVector(element, index, "wire", "to"),
                Block = element.TryGetProperty("item", out var wireItem) ? wireItem.GetString() : "copper_wire",
            },
            "charge" => new VisualStep
            {
                Op = "charge", Pos = ReadPos(element, index, "charge"), Scale = ReadOptionalFloat(element, "share") ?? 1f,
            },
            "cart" => new VisualStep
            {
                Op = "cart",
                Pos = ReadPos(element, index, "cart"),
                Mode = element.TryGetProperty("mode", out var cartMode) ? cartMode.GetString() : null,
            },
            "ride" => new VisualStep { Op = "ride" },
            "cartspeed" => new VisualStep { Op = "cartspeed", Scale = ReadOptionalFloat(element, "speed") ?? 0f },
            "railturn" => new VisualStep
            {
                Op = "railturn",
                Amount = element.TryGetProperty("steps", out var turnSteps) && turnSteps.TryGetInt32(out var notches)
                    ? notches
                    : throw new InvalidOperationException($"Step {index} (railturn) needs 'steps', the notches of the wheel."),
            },
            "setblock" => new VisualStep
            {
                Op = "setblock",
                Pos = ReadPos(element, index, "setblock"),
                Block = ReadGiveBlock(element, index),
                State = element.TryGetProperty("state", out var stateElement) && stateElement.TryGetInt32(out var st)
                        && st is >= 0 and <= 255
                    ? st
                    : 0,
            },
            "statue" => new VisualStep
            {
                Op = "statue",
                Statue = ScenarioStatues.Read(element, ReadPos(element, index, "statue"), ReadOptionalFloat(element, "yaw") ?? -90f, index),
                Block = element.TryGetProperty("item", out var gift) ? gift.GetString() : null,
            },
            "statuecrumble" => new VisualStep { Op = "statuecrumble" },
            "kiln" => new VisualStep
            {
                Op = "kiln",
                Pos = ReadPos(element, index, "kiln"),
                Block = ReadGiveBlock(element, index),
                State = ReadInt(element, "state"),
                Fuel = ReadInt(element, "fuel"),
                Bake = ReadInt(element, "bake"),
                On = element.TryGetProperty("lit", out var kilnLit) && kilnLit.ValueKind == JsonValueKind.True,
                Crucible = element.TryGetProperty("crucible", out var bowl) && bowl.ValueKind == JsonValueKind.True,
            },
            "bloomery" => new VisualStep
            {
                Op = "bloomery",
                Pos = ReadPos(element, index, "bloomery"),
                State = ReadInt(element, "state"),
                Ore = ReadInt(element, "ore"),
                Fuel = ReadInt(element, "fuel"),
                On = element.TryGetProperty("lit", out var lit) && lit.ValueKind == JsonValueKind.True,
                Heat = element.TryGetProperty("heat", out var heat) && heat.TryGetSingle(out var h) ? h : 0.5f,
                Bellows = element.TryGetProperty("bellows", out var bellows) && bellows.ValueKind == JsonValueKind.True,
            },
            "anvil" => new VisualStep
            {
                Op = "anvil",
                Pos = ReadPos(element, index, "anvil"),
                Block = element.TryGetProperty("block", out var station) ? station.GetString() : null,
                Hits = ReadInt(element, "hits"),
                Metal = element.TryGetProperty("metal", out var metal) ? metal.GetString() : null,
                Count = element.TryGetProperty("count", out var stack) && stack.TryGetInt32(out var units) ? units : 1,
                Select = element.TryGetProperty("select", out var select) ? select.GetString() : null,
            },
            "hammer" => new VisualStep { Op = "hammer", Pos = ReadPos(element, index, "hammer") },
            // A barrel: "contents" as a save writes them, {"liquids": {"water": 750}, "items": [{"name": "item/bark", "count": 2}],
            // "progress": 0.4}; without any it is empty
            "barrel" => new VisualStep
            {
                Op = "barrel",
                Pos = ReadPos(element, index, "barrel"),
                Barrel = element.TryGetProperty("contents", out var inside)
                    ? inside.Deserialize<StationSaveData.BarrelContentsData>(PlayerSaveCodec.Options)
                    : null,
            },
            // A drying rack ("block"): "count" of "item" (what it dries first without one) hung on it, the first "dry" of them
            // already dry, and "salt" units rubbed into the others, one piece after another
            "rack" => new VisualStep
            {
                Op = "rack",
                Pos = ReadPos(element, index, "rack"),
                Block = ReadGiveBlock(element, index),
                Count = ReadInt(element, "count"),
                Fuel = ReadInt(element, "dry"),
                Ore = ReadInt(element, "salt"),
                Metal = element.TryGetProperty("item", out var hung) ? hung.GetString() : null,
            },
            "chest" => ReadChest(element, index),
            "chestwobble" => new VisualStep { Op = "chestwobble", Pos = ReadPos(element, index, "chestwobble") },
            // Count of the item "block" names put into the chest at pos, as a hand would stack it
            "chestfill" => new VisualStep
            {
                Op = "chestfill",
                Pos = ReadPos(element, index, "chestfill"),
                Block = ReadGiveBlock(element, index),
                Count = ReadGiveCount(element, index),
            },
            // The magnifying glass's search term, as its screen's CONFIRM sets it ("" clears it)
            "glassfilter" => new VisualStep
            {
                Op = "glassfilter",
                Text = element.TryGetProperty("text", out var glassText) && glassText.ValueKind == JsonValueKind.String
                    ? glassText.GetString()!
                    : throw new InvalidOperationException($"Step {index} (glassfilter) needs a 'text' string."),
            },
            // Another player standing at pos (the eye), facing yaw: Block is what it holds ("block", optional), Parts the
            // gear it wears ("wear": item names) and Action what a client is told it did: "use" starts the held item's
            // timed use, "letgo" ends it early and "landed" is the use taking effect
            // "index" tells several stand-ins apart, "look" is their character (see "character"), "name" the first step's name
            // over the head ("" for none)
            "standin" => new VisualStep
            {
                Op = "standin",
                Slot = element.TryGetProperty("index", out var which) ? which.GetInt32() : 0,
                Look = ReadLook(element),
                Text = element.TryGetProperty("name", out var called) ? called.GetString() : null,
                Pos = ReadPos(element, index, "standin"),
                Yaw = ReadOptionalFloat(element, "yaw"),
                Pitch = ReadOptionalFloat(element, "pitch"),
                Block = element.TryGetProperty("block", out var carried) ? carried.GetString() : null,
                Action = element.TryGetProperty("action", out _) ? ReadChoice(element, index, "standin", "action", ["use", "letgo", "landed"]) : null,
                Parts = element.TryGetProperty("wear", out var wear) && wear.ValueKind == JsonValueKind.Array
                    ? [.. wear.EnumerateArray().Select(w => w.GetString() ?? "")]
                    : [],
            },
            // A stand-in rider in the first free seat behind the front of the nearest ridden mount of that kind
            "passenger" => new VisualStep
            {
                Op = "passenger",
                Entity = element.TryGetProperty("entity", out var carrier) ? carrier.GetString()
                    : throw new InvalidOperationException($"Step {index} (passenger) needs 'entity'."),
            },
            // On is the saddle here ("saddle", off by default), Mode "wild" picks only among untamed ones ("wild": true);
            // Pos (optional) is where the animal is put
            "tame" => new VisualStep
            {
                Op = "tame",
                Entity = element.TryGetProperty("entity", out var tamed) ? tamed.GetString()
                    : throw new InvalidOperationException($"Step {index} (tame) needs 'entity'."),
                On = element.TryGetProperty("saddle", out var saddle) && saddle.GetBoolean(),
                // The chests a mount can carry, put on it empty
                Count = element.TryGetProperty("chests", out var carried) && carried.GetBoolean() ? 1 : 0,
                Mode = element.TryGetProperty("wild", out var wild) && wild.GetBoolean() ? "wild" : null,
                Pos = element.TryGetProperty("pos", out _) ? ReadPos(element, index, "tame") : null,
            },
            "amount" => new VisualStep
            {
                Op = "amount",
                Action = ReadChoice(element, index, "amount", "action", ["take", "deposit", "throw", "type", "press", "wheel"]),
                // A 1-based row for take, deposit and throw; the notches for wheel
                Row = element.TryGetProperty("row", out var amountRow) && amountRow.TryGetInt32(out var ar) ? ar : 1,
                Text = element.TryGetProperty("text", out var amountText) ? amountText.GetString() : null,
            },
            "panelinput" => new VisualStep
            {
                Op = "panelinput",
                Action = ReadChoice(element, index, "panelinput", "action", ["press", "release", "click", "rightclick", "key", "delete"]),
                Mode = element.TryGetProperty("hold", out _) ? ReadChoice(element, index, "panelinput", "hold", ["shift", "ctrl"]) : null,
                Row = element.TryGetProperty("slot", out var keySlot) && keySlot.TryGetInt32(out var ks) && ks is >= 1 and <= 10 ? ks : 1,
            },
            "chestrow" => new VisualStep
            {
                Op = "chestrow",
                Row = element.TryGetProperty("row", out var chestRow) && chestRow.TryGetInt32(out var cr) && cr >= 1
                    ? cr
                    : throw new InvalidOperationException($"Step {index} (chestrow) needs 'row', a 1-based row of the chest list."),
                On = element.TryGetProperty("all", out var all) && all.ValueKind == JsonValueKind.True,
            },
            "waystone" => ReadWaystone(element, index),
            "forge" => ReadForge(element, index),
            "fish" => ReadFish(element, index),
            "book" => ReadBook(element, index),
            // The ghost of a big machine: "action" show (with "block", the machine: as its row in the crafting list) or
            // place (its building site goes where the player looks; the "place" op then brings parts to it)
            "site" => new VisualStep
            {
                Op = "site",
                Action = ReadChoice(element, index, "site", "action", ["show", "place"]),
                Text = element.TryGetProperty("block", out var machine) ? machine.GetString() : null,
            },
            "sideconfig" => ReadSideConfig(element, index),
            "stationtools" => ReadStationTools(element, index),
            "orbtable" => ReadOrbTable(element, index),
            "chat" => ReadChat(element, index),
            "quests" => ReadQuests(element, index),
            "map" => ReadMap(element, index),
            "waypoint" => ReadWaypoint(element, index),
            "compass" => ReadCompass(element, index),
            "menu" => new VisualStep
            {
                Op = "menu",
                Action = ReadChoice(element, index, "menu", "page", MenuPages),
                On = element.TryGetProperty("sample", out var sample) && sample.ValueKind == JsonValueKind.True,
                Mode = element.TryGetProperty("backdrop", out _)
                    ? ReadChoice(element, index, "menu", "backdrop", ["snapshot", "none"])
                    : null,
                Tab = element.TryGetProperty("tab", out _)
                    ? ReadChoice(element, index, "menu", "tab", MenuTabs)
                    : null,
                Progress = ReadOptionalFloat(element, "progress"),
                Character = element.TryGetProperty("character", out var character)
                    ? character.Deserialize<CharacterPageStep>(CharacterPageStep.Json)
                    : null,
            },
            // The GUI scale (0 = Auto, else one of the settings' scales) for this run only, never saved
            "guiscale" => new VisualStep
            {
                Op = "guiscale",
                Scale = element.TryGetProperty("scale", out var gui) ? gui.GetSingle() : 0f,
            },
            // How many times faster the random tick and the weather draw run (0 holds them still), for a snowfall shot
            "tickspeed" => new VisualStep
            {
                Op = "tickspeed",
                Scale = element.TryGetProperty("scale", out var speed) ? Math.Max(0f, speed.GetSingle()) : 1f,
            },
            "graphics" => new VisualStep
            {
                Op = "graphics",
                Action = ReadChoice(element, index, "graphics", "preset", ["low", "medium", "high", "ultra", "recommended"]),
            },
            "towerclear" => new VisualStep { Op = "towerclear", Floor = ReadInt(element, "floor") },
            "altar" => new VisualStep { Op = "altar", Pos = ReadPos(element, index, "altar") },
            "towerdefeat" => new VisualStep { Op = "towerdefeat" },
            "goblincamp" => ReadGoblinCamp(element, index),
            "mark" => new VisualStep
            {
                Op = "mark",
                ShotName = element.TryGetProperty("name", out var markName)
                           && markName.ValueKind == JsonValueKind.String
                           && !string.IsNullOrWhiteSpace(markName.GetString())
                    ? markName.GetString()!.Trim()
                    : throw new InvalidOperationException($"Step {index} (mark) needs 'name'."),
            },
            "channel" => new VisualStep
            {
                Op = "channel",
                Seconds = ReadSeconds(element, index),
                Yaw = ReadOptionalFloat(element, "yaw"),
                Pitch = ReadOptionalFloat(element, "pitch"),
                Parts = element.TryGetProperty("parts", out _) ? ReadCast(element, index).Parts : [],
                Text = element.TryGetProperty("circle", out var channelCircle) ? channelCircle.GetString() : null,
                Shots = Math.Max(0, ReadInt(element, "shots")),
                ShotAt = ReadOptionalFloat(element, "shotAt") ?? 0f,
                Charge = ReadOptionalFloat(element, "charge") ?? 0f,
                // A sneaking hold casts the circle on yourself, once per step (the press a player makes)
                On = element.TryGetProperty("sneak", out var channelSneak) && channelSneak.GetBoolean(),
                ShotName = element.TryGetProperty("name", out var channelName) ? channelName.GetString() ?? "shot" : "shot",
                HideHud = element.TryGetProperty("hideHud", out var channelHide) && channelHide.GetBoolean(),
            },
            "screenshot" => new VisualStep
            {
                Op = "screenshot",
                ShotName = element.TryGetProperty("name", out var name) ? name.GetString() ?? "shot" : "shot",
                HideHud = element.TryGetProperty("hideHud", out var hide) && hide.GetBoolean(),
            },
            _ => throw new InvalidOperationException(
                $"Step {index} has unknown op '{op}'; expected teleport, garden, gardenplay, look, wait, walk, mine, place, prime, fly, creative, give, drop, launch, spawn, grow, damage, effect, cast, channel, circle, learn, orb, bind, view, player, select, panel, tab, search, row, hover, setblock, statue, statuecrumble, kiln, bloomery, anvil, hammer, barrel, forge, stationtools, orbtable, chest, chestrow, amount, chestwobble, waystone, chat, quests, map, waypoint, compass, towerclear, altar, towerdefeat, goblincamp, mark, tickspeed or screenshot."),
        };
    }

    // The kind of puzzle a garden step looks for, or null for any
    private static string? ReadPuzzleKind(JsonElement element, int index, string op) =>
        element.TryGetProperty("kind", out _) ? ReadChoice(element, index, op, "kind", ScenarioGarden.Puzzles) : null;

    private static int ReadInt(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.TryGetInt32(out var n) ? n : 0;

    // chest opens the chest at "pos" [x, y, z] (the [E] list opens beside it), the nearest chest cart's with
    // "mode": "cart", the nearest tamed mount's with "mode": "mount", or closes it with "open": false.
    private static VisualStep ReadChest(JsonElement element, int index)
    {
        if (!ReadOpen(element)) return new VisualStep { Op = "chest", On = false };
        if (element.TryGetProperty("mode", out var mode) && mode.GetString() == "cart")
            return new VisualStep { Op = "chest", On = true, Mode = "cart" };
        if (mode.ValueKind == JsonValueKind.String && mode.GetString() == "mount")
            return new VisualStep { Op = "chest", On = true, Mode = "mount" };
        return new VisualStep { Op = "chest", On = true, Pos = ReadPos(element, index, "chest") };
    }

    // waystone drives the waystone screen like a player's clicks: "action" open (with "pos" [x, y, z], the waystone's
    // cell: a right-click there), confirm, rename, type (with "text", into the rename field or the list's search),
    // submit, back (Escape), close or teleport (with "row", 1-based).
    private static VisualStep ReadWaystone(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "waystone", "action",
            ["open", "confirm", "rename", "type", "submit", "back", "close", "teleport"]);
        return action switch
        {
            "open" => new VisualStep { Op = "waystone", Action = action, Pos = ReadPos(element, index, "waystone") },
            "type" => new VisualStep
            {
                Op = "waystone",
                Action = action,
                Text = element.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                    ? text.GetString()!
                    : throw new InvalidOperationException($"Step {index} (waystone type) needs a 'text' string."),
            },
            "teleport" => new VisualStep
            {
                Op = "waystone",
                Action = action,
                Row = element.TryGetProperty("row", out var rowElement) && rowElement.TryGetInt32(out var row) && row >= 1
                    ? row
                    : throw new InvalidOperationException($"Step {index} (waystone teleport) needs 'row', a 1-based row of the list."),
            },
            _ => new VisualStep { Op = "waystone", Action = action },
        };
    }

    // chat drives the chat input like a player's keys: "action" type (with "text", opening the chat first if needed),
    // tab and backtab (Tab and Shift+Tab, the command autocomplete), send (Enter) or close.
    private static VisualStep ReadChat(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "chat", "action", ["type", "tab", "backtab", "send", "close"]);
        if (action != "type") return new VisualStep { Op = "chat", Action = action };
        return new VisualStep
        {
            Op = "chat",
            Action = action,
            Text = element.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String
                ? text.GetString()!
                : throw new InvalidOperationException($"Step {index} (chat type) needs a 'text' string."),
        };
    }

    // quests drives the quest book: "action" open, close, page (with "page", a page id), select, click, complete, earn or
    // equip (with "quest", a quest id; click clicks the quest's node, which on a gateway opens its other page; earn also
    // completes every quest it depends on, as the creative Shift+click does), zoom (with "factor",
    // above 0, and an optional "at" [x, y] canvas point) or pan (with "by" [x, y], a drag's canvas travel). The page and quest ids are
    // checked only when the step runs, so parsing stays content-free.
    private static VisualStep ReadQuests(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "quests", "action",
            ["open", "close", "page", "select", "click", "complete", "earn", "equip", "zoom", "pan"]);
        switch (action)
        {
            case "page" or "select" or "click" or "complete" or "earn" or "equip":
                var named = action == "page" ? "page" : "quest";
                return new VisualStep
                {
                    Op = "quests",
                    Action = action,
                    Text = element.TryGetProperty(named, out var id) && id.ValueKind == JsonValueKind.String
                        ? id.GetString()!
                        : throw new InvalidOperationException($"Step {index} (quests {action}) needs a '{named}' id."),
                };
            case "zoom":
                return new VisualStep
                {
                    Op = "quests",
                    Action = action,
                    Scale = element.TryGetProperty("factor", out var factor) && factor.TryGetSingle(out var f) && f > 0f
                        ? f
                        : throw new InvalidOperationException($"Step {index} (quests zoom) needs a 'factor' above 0."),
                    Point = ReadPoint(element, "at", index),
                };
            case "pan":
                return new VisualStep
                {
                    Op = "quests",
                    Action = action,
                    Point = ReadPoint(element, "by", index)
                            ?? throw new InvalidOperationException($"Step {index} (quests pan) needs 'by': [x, y]."),
                };
            default:
                return new VisualStep { Op = "quests", Action = action };
        }
    }

    /// <summary>
    /// The pages the menu op shows: every main-menu page (over the world, as the menu draws them), the pause menu and its
    /// settings, the loading and saving screens, the loading screen's <c>reveal</c> over the world, and <c>close</c>,
    /// which puts the world back.
    /// </summary>
    public static readonly string[] MenuPages =
    [
        "main", "worlds", "create", "edit", "confirm-delete", "settings", "multiplayer", "add-server",
        "direct-connect", "confirm-delete-server", "host", "character", "pause", "pause-settings", "borderless-settings", "restart-prompt", "loading", "saving", "reveal", "close",
    ];

    /// <summary>The tabs the menu op opens: the settings page's two and the character page's categories.</summary>
    public static readonly string[] MenuTabs =
        ["general", "graphics", .. CharacterCategories.All.Select(category => category.ToString().ToLowerInvariant())];

    // map drives the [M] map screen: "action" open, close, center, square, round (the minimap's shape), zoom (with
    // "factor", above 0, and an optional "at" [x, y] canvas point), pan (with "by" [x, y], a drag's canvas travel) or
    // teleport (a creative right-click, with "at" [x, y])
    private static VisualStep ReadMap(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "map", "action", ["open", "close", "center", "square", "round", "zoom", "pan", "teleport", "group"]);
        return action switch
        {
            "zoom" => new VisualStep
            {
                Op = "map",
                Action = action,
                Scale = element.TryGetProperty("factor", out var factor) && factor.TryGetSingle(out var f) && f > 0f
                    ? f
                    : throw new InvalidOperationException($"Step {index} (map zoom) needs a 'factor' above 0."),
                Point = ReadPoint(element, "at", index),
            },
            "pan" => new VisualStep
            {
                Op = "map",
                Action = action,
                Point = ReadPoint(element, "by", index)
                        ?? throw new InvalidOperationException($"Step {index} (map pan) needs 'by': [x, y]."),
            },
            "teleport" => new VisualStep
            {
                Op = "map",
                Action = action,
                Point = ReadPoint(element, "at", index)
                        ?? throw new InvalidOperationException($"Step {index} (map teleport) needs 'at': [x, y]."),
            },
            _ => new VisualStep { Op = "map", Action = action },
        };
    }

    // waypoint drives the waypoint UI over the open map: "action" create (with an optional canvas point "at" [x, y]),
    // name or search (with "text"), color (with "row", the 1-based palette color), confirm, back, list, show, share, edit
    // or delete (with "row", 1-based: one click, so a waypoint goes on the second), or take (the newest card in the chat).
    private static VisualStep ReadWaypoint(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "waypoint", "action",
            ["create", "name", "color", "confirm", "back", "list", "search", "show", "share", "edit", "delete", "take"]);
        var row = ReadInt(element, "row");
        if (action is "color" or "show" or "share" or "edit" or "delete" && row < 1)
            throw new InvalidOperationException($"Step {index} (waypoint {action}) needs 'row', counted from 1.");
        if (action == "color" && row > WaypointPalette.Count)
            throw new InvalidOperationException($"Step {index} (waypoint color) has {WaypointPalette.Count} colors to pick from.");
        var text = element.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (action is "name" or "search" && text == null)
            throw new InvalidOperationException($"Step {index} (waypoint {action}) needs a 'text' string.");
        return new VisualStep { Op = "waypoint", Action = action, Text = text, Row = row, Point = ReadPoint(element, "at", index) };
    }

    // compass drives the compass's panel: "action" open, close, or toggle (with "kind", an icon kind's key)
    private static VisualStep ReadCompass(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "compass", "action", ["open", "toggle", "close"]);
        var kind = element.TryGetProperty("kind", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (action == "toggle" && string.IsNullOrWhiteSpace(kind))
            throw new InvalidOperationException($"Step {index} (compass toggle) needs a 'kind' string.");
        return new VisualStep { Op = "compass", Action = action, Text = kind };
    }

    // An optional [x, y] field
    private static Vector2? ReadPoint(JsonElement element, string field, int index)
    {
        if (!element.TryGetProperty(field, out var value)) return null;
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 2)
            throw new InvalidOperationException($"Step {index} needs '{field}' as [x, y].");
        return new Vector2((float)value[0].GetDouble(), (float)value[1].GetDouble());
    }

    // book drives the Codex Arcana or Field Guide in hand: "action" hold (the scan button held from now on), release (let go), menu (with
    // "page" aspects, study or spells: the book's menu opened on it), close, aspect (with "item", an aspect's id: chosen
    // on the aspects page), study (with "item", an item or block name: studied on the study page), rename (with "row",
    // 1-based, and "text": that spell of the spells page given the name) or discover (with "text", a spell circle's
    // text form: written into the study as a cast would, so the spells page has something to show). The Field Guide's pages,
    // in either book: guide (with "page" blocks, items, creatures or multiblocks, and "item" for one thing's page), search
    // (with "text"), layer (with "row", 1-based from the ground), notes (the structure's other side), show (the SHOW IN
    // WORLD button, which stops a structure shown before), fix (the right-click that fixes its corner on the block looked
    // at) and meet (with "item", an entity's name: noted as if hit).
    private static VisualStep ReadBook(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "book", "action",
            ["hold", "release", "menu", "close", "aspect", "study", "rename", "discover", "guide", "search", "layer", "turn", "notes", "show", "fix", "meet"]);
        string Need(string field) =>
            element.TryGetProperty(field, out var value) && value.GetString() is { Length: > 0 } text
                ? text
                : throw new InvalidOperationException($"Step {index} (book {action}) needs '{field}'.");
        return action switch
        {
            "menu" => new VisualStep { Op = "book", Action = action, Text = ReadChoice(element, index, "book menu", "page", ["aspects", "study", "spells"]) },
            "aspect" or "study" or "meet" => new VisualStep { Op = "book", Action = action, Text = Need("item") },
            "discover" or "search" => new VisualStep { Op = "book", Action = action, Text = Need("text") },
            "guide" => new VisualStep
            {
                Op = "book",
                Action = action,
                Tab = ReadChoice(element, index, "book guide", "page", ["blocks", "items", "creatures", "multiblocks"]),
                Text = element.TryGetProperty("item", out var thing) ? thing.GetString() : null,
            },
            "layer" or "turn" => new VisualStep { Op = "book", Action = action, Row = ReadInt(element, "row") },
            "rename" => new VisualStep
            {
                Op = "book",
                Action = action,
                Text = Need("text"),
                Row = element.TryGetProperty("row", out var rowElement) && rowElement.TryGetInt32(out var row) && row >= 1 ? row : 1,
            },
            _ => new VisualStep { Op = "book", Action = action },
        };
    }

    // fish drives the fishing rod in hand: "action" menu (the bait menu a crouched right-click opens), bait (with "item",
    // a bait item's file name: picked in that menu), cast (with "strength" 0..1, default 1: a wind-up let go), bite (the
    // nearest calm fish takes the floating lure at once), hold (with "side" left, right or none: the reel minigame's
    // buttons held from now on) or reel (the lure reeled in).
    private static VisualStep ReadFish(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "fish", "action", ["menu", "bait", "cast", "bite", "hold", "reel"]);
        return action switch
        {
            "bait" => new VisualStep
            {
                Op = "fish",
                Action = action,
                Text = element.TryGetProperty("item", out var item) && item.GetString() is { Length: > 0 } name
                    ? name
                    : throw new InvalidOperationException($"Step {index} (fish bait) needs 'item', a bait item's file name."),
            },
            "cast" => new VisualStep { Op = "fish", Action = action, Scale = ReadOptionalFloat(element, "strength") ?? 1f },
            "hold" => new VisualStep
            {
                Op = "fish", Action = action, Text = ReadChoice(element, index, "fish hold", "side", ["left", "right", "none"]),
            },
            _ => new VisualStep { Op = "fish", Action = action },
        };
    }

    // forge drives the anvil's recipe list like a player's clicks: "action" open (with "pos" [x, y, z], the anvil's cell:
    // a hammer's right-click there), pick (with "card", 1-based) or close.
    private static VisualStep ReadForge(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "forge", "action", ["open", "metals", "pick", "close"]);
        return action switch
        {
            "open" or "metals" => new VisualStep { Op = "forge", Action = action, Pos = ReadPos(element, index, "forge") },
            "pick" => new VisualStep
            {
                Op = "forge",
                Action = action,
                Row = element.TryGetProperty("card", out var cardElement) && cardElement.TryGetInt32(out var card) && card >= 1
                    ? card
                    : throw new InvalidOperationException($"Step {index} (forge pick) needs 'card', a 1-based recipe card."),
            },
            _ => new VisualStep { Op = "forge", Action = action },
        };
    }

    // sideconfig drives the wrench's side configuration like a player's clicks: "action" open (with "pos" [x, y, z], the
    // pipe's or machine's cell: a wrench's right-click there), set (with "side" north, south, west, east, up or down,
    // "role" pull, push, both or none, "linked", default true, and "port", a station port's name or "auto", default the
    // side's current port), recipes (a machine's recipe grid, "open" default true),
    // pick (with "recipe", a machine recipe's name, or "auto") or close.
    private static VisualStep ReadSideConfig(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "sideconfig", "action", ["open", "set", "recipes", "pick", "close"]);
        return action switch
        {
            "open" => new VisualStep { Op = "sideconfig", Action = action, Pos = ReadPos(element, index, "sideconfig") },
            "set" => new VisualStep
            {
                Op = "sideconfig",
                Action = action,
                Row = 1 + Array.IndexOf(SideNames, ReadChoice(element, index, "sideconfig", "side", SideNames)),
                Text = ReadChoice(element, index, "sideconfig", "role", ["pull", "push", "both", "none"]),
                On = !element.TryGetProperty("linked", out var linked) || linked.GetBoolean(),
                Select = element.TryGetProperty("port", out var port) ? port.GetString() : null,
            },
            "recipes" => new VisualStep { Op = "sideconfig", Action = action, On = ReadOpen(element) },
            "pick" => new VisualStep
            {
                Op = "sideconfig",
                Action = action,
                Text = element.TryGetProperty("recipe", out var recipe) && recipe.GetString() is { Length: > 0 } name
                    ? name
                    : throw new InvalidOperationException($"Step {index + 1}: sideconfig pick needs a \"recipe\" name or \"auto\"."),
            },
            _ => new VisualStep { Op = "sideconfig", Action = action },
        };
    }

    // stationtools drives a crafting station's window of tools like a player's clicks: "action" open (with "pos" [x, y, z],
    // a cell of the station), hover and take (with "slot", 1-based) or close.
    private static VisualStep ReadStationTools(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "stationtools", "action", ["open", "hover", "take", "close"]);
        return new VisualStep
        {
            Op = "stationtools",
            Action = action,
            Pos = action == "open" ? ReadPos(element, index, "stationtools") : null,
            Row = action is not ("hover" or "take") ? 1
                : element.TryGetProperty("slot", out var slot) && slot.TryGetInt32(out var s) && s >= 1 ? s
                : throw new InvalidOperationException($"Step {index} (stationtools) needs 'slot', a 1-based slot of the window."),
        };
    }

    // orbtable drives the orb table's screen like a player's clicks: "action" open (with "pos" [x, y, z], the table's cell),
    // pick (with "aspect", an aspect's id; without one the gas is cleared), infuse ("on" default true; false stops), put
    // (the first carried orb the table fills) and take (with "what" empties, filled or partial), both with "count" (default
    // 0, all of them), ask (the "how many?" popup on the table's empties) or close.
    private static VisualStep ReadOrbTable(JsonElement element, int index)
    {
        var action = ReadChoice(element, index, "orbtable", "action", ["open", "pick", "infuse", "put", "take", "ask", "close"]);
        var count = element.TryGetProperty("count", out var units) && units.TryGetInt32(out var n) && n > 0 ? n : 0;
        return action switch
        {
            "open" => new VisualStep { Op = "orbtable", Action = action, Pos = ReadPos(element, index, "orbtable") },
            "pick" => new VisualStep
            {
                Op = "orbtable",
                Action = action,
                Text = element.TryGetProperty("aspect", out var aspect) ? aspect.GetString() : null,
            },
            "infuse" => new VisualStep
            {
                Op = "orbtable",
                Action = action,
                Row = element.TryGetProperty("on", out var on) && !on.GetBoolean() ? 0 : 1,
            },
            "take" => new VisualStep
            {
                Op = "orbtable",
                Action = action,
                Text = ReadChoice(element, index, "orbtable", "what", ["empties", "filled", "partial"]),
                Row = count,
            },
            _ => new VisualStep { Op = "orbtable", Action = action, Row = count },
        };
    }

    // The sides in SideRoles.Faces order, as a sideconfig step names them
    private static readonly string[] SideNames = ["north", "south", "west", "east", "up", "down"];

    // "open" defaults to true, so a bare panel or circle step opens it.
    private static bool ReadOpen(JsonElement element) =>
        !element.TryGetProperty("open", out var open) || open.GetBoolean();

    // hover needs "pos": [x, y] in canvas units, or "clear": true to hand the pointer back to the mouse.
    private static VisualStep ReadHover(JsonElement element, int index)
    {
        if (element.TryGetProperty("clear", out var clear) && clear.ValueKind == JsonValueKind.True)
            return new VisualStep { Op = "hover" };
        var values = ReadPosValues(element, index, "hover", "[x, y]");
        if (values.Count != 2)
            throw new InvalidOperationException(
                $"Step {index} (hover) needs 'pos' with exactly 2 numbers, got {values.Count}.");
        return new VisualStep { Op = "hover", Point = new Vector2(values[0], values[1]) };
    }

    private static string ReadChoice(JsonElement element, int index, string op, string field, string[] choices)
    {
        var value = element.TryGetProperty(field, out var property) ? property.GetString()?.Trim().ToLowerInvariant() : null;
        if (value == null || Array.IndexOf(choices, value) < 0)
            throw new InvalidOperationException(
                $"Step {index} ({op}) needs '{field}' to be one of: {string.Join(", ", choices)}.");
        return value;
    }

    private static Vector3 ReadPos(JsonElement element, int index, string op) => ReadVector(element, index, op, "pos");

    private static Vector3 ReadVector(JsonElement element, int index, string op, string field)
    {
        var values = ReadPosValues(element, index, op, "[x, y, z]", field);
        if (values.Count != 3)
            throw new InvalidOperationException(
                $"Step {index} ({op}) needs '{field}' with exactly 3 numbers, got {values.Count}.");

        return new Vector3(values[0], values[1], values[2]);
    }

    private static List<float> ReadPosValues(JsonElement element, int index, string op, string shape, string field = "pos")
    {
        if (!element.TryGetProperty(field, out var pos) || pos.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException($"Step {index} ({op}) needs '{field}': {shape}.");

        var values = new List<float>();
        foreach (var value in pos.EnumerateArray())
            values.Add((float)value.GetDouble());
        return values;
    }

    /// <summary>A <c>spawn</c> step: <c>entity</c> names what to create (validated against the
    /// registry only when the step runs, so parsing stays content-free), <c>pos</c> is either
    /// <c>[x, z]</c> (feet snapped onto the terrain) or <c>[x, y, z]</c> (an exact feet position),
    /// the optional <c>size</c> (an integer from 1, default 1) is a slime's size and the optional
    /// <c>tier</c> (an integer from 0, default 0) a cave mob's depth tier.</summary>
    private static VisualStep ReadSpawn(JsonElement element, int index)
    {
        if (!element.TryGetProperty("entity", out var entity)
            || entity.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(entity.GetString()))
            throw new InvalidOperationException($"Step {index} (spawn) needs 'entity'.");

        var size = 1;
        if (element.TryGetProperty("size", out var sizeElement)
            && (sizeElement.ValueKind != JsonValueKind.Number || !sizeElement.TryGetInt32(out size) || size < 1))
            throw new InvalidOperationException($"Step {index} (spawn) needs 'size' to be an integer from 1.");

        var tier = 0;
        if (element.TryGetProperty("tier", out var tierElement)
            && (tierElement.ValueKind != JsonValueKind.Number || !tierElement.TryGetInt32(out tier) || tier < 0))
            throw new InvalidOperationException($"Step {index} (spawn) needs 'tier' to be an integer from 0.");

        var values = ReadPosValues(element, index, "spawn", "[x, z] or [x, y, z]");
        var (gridX, gridZ, spacing) = ReadGrid(element, index, "spawn");
        return values.Count switch
        {
            2 => new VisualStep
            {
                Op = "spawn", Entity = entity.GetString()!.Trim(), Size = size, Tier = tier,
                Pos = new Vector3(values[0], 0f, values[1]), SnapToGround = true,
                GridX = gridX, GridZ = gridZ, Spacing = spacing,
            },
            3 => new VisualStep
            {
                Op = "spawn", Entity = entity.GetString()!.Trim(), Size = size, Tier = tier,
                Pos = new Vector3(values[0], values[1], values[2]),
                GridX = gridX, GridZ = gridZ, Spacing = spacing,
            },
            _ => throw new InvalidOperationException(
                $"Step {index} (spawn) needs 'pos' with 2 or 3 numbers, got {values.Count}."),
        };
    }

    /// <summary>A <c>goblincamp</c> step: pitches a goblin camp at once on the ground of the <c>pos</c> column
    /// <c>[x, z]</c> (the fire on top of it, its goblins round it), night or not.</summary>
    private static VisualStep ReadGoblinCamp(JsonElement element, int index)
    {
        var values = ReadPosValues(element, index, "goblincamp", "[x, z]");
        if (values.Count != 2)
            throw new InvalidOperationException(
                $"Step {index} (goblincamp) needs 'pos' with exactly 2 numbers ([x, z]), got {values.Count}.");
        return new VisualStep { Op = "goblincamp", Pos = new Vector3(values[0], 0f, values[1]) };
    }

    /// <summary>A <c>grow</c> step: <c>species</c> names the tree (validated against the registry
    /// only when the step runs, so parsing stays content-free), <c>pos</c> is the <c>[x, z]</c>
    /// column (snapped onto the terrain there) and <c>steps</c> the growth pulses to run.</summary>
    private static VisualStep ReadGrow(JsonElement element, int index)
    {
        if (!element.TryGetProperty("species", out var species)
            || species.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(species.GetString()))
            throw new InvalidOperationException($"Step {index} (grow) needs 'species'.");

        var values = ReadPosValues(element, index, "grow", "[x, z]");
        if (values.Count != 2)
            throw new InvalidOperationException(
                $"Step {index} (grow) needs 'pos' with exactly 2 numbers ([x, z]), got {values.Count}.");

        if (!element.TryGetProperty("steps", out var stepsElement)
            || stepsElement.ValueKind != JsonValueKind.Number
            || !stepsElement.TryGetInt32(out var steps)
            || steps <= 0)
            throw new InvalidOperationException($"Step {index} (grow) needs 'steps' above 0.");

        var (gridX, gridZ, spacing) = ReadGrid(element, index, "grow");
        return new VisualStep
        {
            Op = "grow", Species = species.GetString()!.Trim(),
            Pos = new Vector3(values[0], 0f, values[1]), SnapToGround = true,
            GrowSteps = steps, GridX = gridX, GridZ = gridZ, Spacing = spacing,
        };
    }

    /// <summary>A <c>spawn</c> or <c>grow</c> step's optional repeat: <c>grid</c> is <c>[nx, nz]</c> (integers from
    /// 1; one step by default) and <c>spacing</c> the blocks between neighbors (above 0,
    /// <see cref="VisualStep.DefaultGridSpacing"/> by default).</summary>
    private static (int X, int Z, float Spacing) ReadGrid(JsonElement element, int index, string op)
    {
        var spacing = ReadOptionalFloat(element, "spacing") ?? VisualStep.DefaultGridSpacing;
        if (spacing <= 0f)
            throw new InvalidOperationException($"Step {index} ({op}) needs 'spacing' above 0.");
        if (!element.TryGetProperty("grid", out var grid)) return (1, 1, spacing);

        if (grid.ValueKind != JsonValueKind.Array || grid.GetArrayLength() != 2
            || grid[0].ValueKind != JsonValueKind.Number || grid[1].ValueKind != JsonValueKind.Number
            || !grid[0].TryGetInt32(out var nx) || !grid[1].TryGetInt32(out var nz) || nx < 1 || nz < 1)
            throw new InvalidOperationException($"Step {index} ({op}) needs 'grid' as [nx, nz], integers from 1.");
        return (nx, nz, spacing);
    }

    /// <summary>An <c>effect</c> step: <c>effect</c> names the status effect (validated against the
    /// registry only when the step runs, so parsing stays content-free), the optional <c>target</c>
    /// is <c>mobs</c> (the default) or <c>player</c>, and the optional <c>scale</c> (a number above 0,
    /// default 1) scales the effect's duration.</summary>
    private static VisualStep ReadEffect(JsonElement element, int index)
    {
        if (!element.TryGetProperty("effect", out var effect)
            || effect.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(effect.GetString()))
            throw new InvalidOperationException($"Step {index} (effect) needs 'effect'.");

        var scale = 1f;
        if (element.TryGetProperty("scale", out var scaleElement))
        {
            if (scaleElement.ValueKind != JsonValueKind.Number
                || !float.IsFinite(scale = (float)scaleElement.GetDouble())
                || scale <= 0f)
                throw new InvalidOperationException($"Step {index} (effect) needs 'scale' above 0.");
        }

        return new VisualStep
        {
            Op = "effect",
            Effect = effect.GetString()!.Trim(),
            Target = element.TryGetProperty("target", out _)
                ? ReadChoice(element, index, "effect", "target", ["mobs", "player"])
                : "mobs",
            Scale = scale,
        };
    }

    /// <summary>A <c>cast</c> step: <c>parts</c> is a non-empty array of spell part keys, fired from the
    /// player's eye along its aim with no staff or mana (validated against the registry only when the
    /// step runs, so parsing stays content-free).</summary>
    private static VisualStep ReadCast(JsonElement element, int index)
    {
        if (!element.TryGetProperty("parts", out var parts)
            || parts.ValueKind != JsonValueKind.Array
            || parts.GetArrayLength() == 0)
            throw new InvalidOperationException($"Step {index} (cast) needs 'parts'.");

        var keys = new string[parts.GetArrayLength()];
        var i = 0;
        foreach (var part in parts.EnumerateArray())
        {
            if (part.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(part.GetString()))
                throw new InvalidOperationException($"Step {index} (cast) needs 'parts'.");
            keys[i++] = part.GetString()!.Trim();
        }
        return new VisualStep { Op = "cast", Parts = keys };
    }

    private static PlayerLook? ReadLook(JsonElement element) =>
        element.TryGetProperty("look", out var look) ? PlayerLook.Load(look.Deserialize<Dictionary<string, string>>()) : null;

    private static float? ReadOptionalFloat(JsonElement element, string field) =>
        element.TryGetProperty(field, out var value) ? (float)value.GetDouble() : null;

    private static string ReadGiveBlock(JsonElement element, int index)
    {
        if (!element.TryGetProperty("block", out var block) || string.IsNullOrWhiteSpace(block.GetString()))
            throw new InvalidOperationException($"Step {index} (give) needs 'block'.");
        return block.GetString()!;
    }

    private static int ReadGiveCount(JsonElement element, int index)
    {
        var count = element.TryGetProperty("count", out var value) ? value.GetInt32() : 1;
        if (count <= 0)
            throw new InvalidOperationException($"Step {index} (give) needs 'count' above 0.");
        return count;
    }

    // The rarity a give step rolls its gear at (case-insensitive); null when the step names none
    private static Rarity? ReadGiveRarity(JsonElement element, int index)
    {
        if (!element.TryGetProperty("rarity", out var value)) return null;
        if (value.ValueKind == JsonValueKind.String && Rarities.TryParse(value.GetString(), out var rarity))
            return rarity;
        var names = string.Join(", ", Array.ConvertAll(Enum.GetNames<Rarity>(), n => n.ToLowerInvariant()));
        throw new InvalidOperationException($"Step {index} (give) has an unknown 'rarity'; expected one of {names}.");
    }

    private static float ReadSeconds(JsonElement element, int index)
    {
        var seconds = element.TryGetProperty("seconds", out var value) ? (float)value.GetDouble() : 0f;
        if (seconds <= 0f)
            throw new InvalidOperationException($"Step {index} needs 'seconds' above 0.");
        return seconds;
    }

    private static Key[] ReadKeys(JsonElement element, int index)
    {
        if (!element.TryGetProperty("keys", out var keys))
            return [];

        var parsed = new List<Key>();
        foreach (var key in keys.EnumerateArray())
        {
            var name = key.GetString() ?? "";
            if (!Enum.TryParse<Key>(name, ignoreCase: true, out var parsedKey))
                throw new InvalidOperationException($"Step {index} names unknown key '{name}'.");
            parsed.Add(parsedKey);
        }
        return parsed.ToArray();
    }
}
