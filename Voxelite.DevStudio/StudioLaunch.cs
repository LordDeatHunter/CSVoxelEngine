using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The <c>DEV_STUDIO_*</c> environment variables that set the studio up for a scripted capture. <c>SELECT</c> opens the
/// section that has the name (<see cref="StudioSections.SelectByName"/>; <c>quest/</c> plus an id selects a quest, and bare
/// opens QUESTS with nothing selected), <c>SEARCH</c> types into its search field, <c>SECTIONS=1</c> drops the section list
/// down and <c>POINTER=x,y</c> holds the pointer at a canvas position (a tooltip). <c>PLAYER_ANIM</c> and <c>ANIM</c> pick
/// a mode, <c>SPEED</c> and <c>LOOP</c> set the timelines, <c>FACING</c> the machine's shape, <c>STATUE=yaw,pitch,arms</c> the
/// statue's pose, <c>TREE_SEED</c> and <c>TREE_STEP</c> (a step or <c>mature</c>) the tree, <c>BAIT</c> what a held rod's
/// hook carries, and <c>VIEW=first</c>, <c>ORBIT=yaw,pitch[,distance]</c> and <c>LOOK=yaw,pitch</c> the camera. A value that
/// means nothing is warned about and left out.
/// </summary>
internal static class StudioLaunch
{
    private const string Prefix = "DEV_STUDIO_";
    private const string QuestPrefix = "quest/";

    /// <summary>The value of <c>DEV_STUDIO_</c> plus <paramref name="name"/>, or null when it is unset or blank.</summary>
    internal static string? Value(string name) =>
        Environment.GetEnvironmentVariable(Prefix + name)?.Trim() is { Length: > 0 } value ? value : null;

    /// <summary>The canvas position <c>POINTER</c> holds the pointer at, or null to follow the mouse.</summary>
    internal static Vector2? Pointer() =>
        Value("POINTER") is { } text && Numbers("POINTER", text, 2, 2, "x,y") is { } at ? new Vector2(at[0], at[1]) : null;

    /// <summary>Applies every variable but the capture's own.</summary>
    /// <param name="canvas">The size of the UI's canvas, which a selected quest is framed in.</param>
    internal static void Apply(StudioSections sections, StudioCamera camera, DebugSceneRenderer scene,
        QuestEditorPage quests, Vector2 canvas)
    {
        if (Value("SELECT") is { } select) Select(sections, quests, canvas, select);
        if (Value("BAIT") is { } bait)
        {
            if (ItemRegistry.FindByFileName(bait) is { Bait: not null } item) scene.RodBait = item.Id;
            else Warn("BAIT", $"'{bait}' is not a bait item");
        }
        ApplyTree(sections.Trees);
        ApplyModes(sections);
        ApplyCamera(camera);
        // Last, so it searches the section the others opened
        if (Value("SEARCH") is { } query) sections.SetQuery(query);
    }

    private static void Select(StudioSections sections, QuestEditorPage quests, Vector2 canvas, string select)
    {
        if (!select.StartsWith(QuestPrefix, StringComparison.OrdinalIgnoreCase))
        {
            if (!sections.SelectByName(select)) Warn("SELECT", $"nothing is named '{select}'");
            return;
        }
        var id = select[QuestPrefix.Length..];
        if (id.Length > 0 && quests.State.Find(id) == null)
        {
            Warn("SELECT", $"no quest with id '{id}'");
            return;
        }
        sections.Tab = StudioTab.Quests;
        if (id.Length == 0) return;
        quests.State.Select(id);
        quests.Frame(canvas, id);
    }

    // The seed before the step, so "mature" follows it
    private static void ApplyTree(TreePreviewState trees)
    {
        if (Value("TREE_SEED") is { } seedText)
        {
            if (int.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed)) trees.SetSeed(seed);
            else Warn("TREE_SEED", $"'{seedText}' is not an integer");
        }
        if (Value("TREE_STEP") is not { } stepText) return;
        if (string.Equals(stepText, "mature", StringComparison.OrdinalIgnoreCase)) trees.Mature();
        else if (int.TryParse(stepText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var step)) trees.SetStep(step);
        else Warn("TREE_STEP", $"'{stepText}' is neither an integer step nor 'mature'");
    }

    private static void ApplyModes(StudioSections sections)
    {
        // A player animation (slice, throw, swim, ...) opens the ITEMS section
        if (Value("PLAYER_ANIM") is { } playerAnim)
        {
            if (sections.Player.SetMode(playerAnim)) sections.Tab = StudioTab.Items;
            else WarnMode("PLAYER_ANIM", playerAnim, PlayerPreviewState.AllModes);
        }

        var machine = sections.Machines.Shown;
        if (Value("FACING") is { } facing)
        {
            if (int.TryParse(facing, NumberStyles.Integer, CultureInfo.InvariantCulture, out var shape)) machine.SetShape(shape);
            else Warn("FACING", $"'{facing}' is not a shape index");
        }
        if (Value("STATUE") is { } statue && Numbers("STATUE", statue, 3, 3, "yaw,pitch,arms") is { } pose)
            (sections.Statues.HeadYaw, sections.Statues.HeadPitch, sections.Statues.Arms) = (pose[0], pose[1], pose[2]);

        // A mode of the shown machine, else a clip of the selected entity or "hurt"
        if (Value("ANIM") is { } anim)
        {
            if (sections.Tab == StudioTab.Machines)
            {
                if (!machine.SetMode(anim)) WarnMode("ANIM", anim, machine.Modes);
            }
            else if (!sections.Entities.SetMode(anim)) WarnMode("ANIM", anim, sections.Entities.Modes);
        }

        if (Value("SPEED") is { } speed && Numbers("SPEED", speed, 1, 1, "a number") is { } rate)
            foreach (var clock in sections.Clocks)
                clock.Speed = rate[0];
        if (Value("LOOP") is "0" or "1")
            foreach (var clock in sections.Clocks)
                clock.Loop = Value("LOOP") == "1";
        // The modes may have been picked above: start every timeline from its beginning
        foreach (var clock in sections.Clocks) clock.Reset();
    }

    // The orbit's yaw 0 looks at the player's back (the model faces -Z), 90 from its right side and 180 from the front
    private static void ApplyCamera(StudioCamera camera)
    {
        if (string.Equals(Value("VIEW"), "first", StringComparison.OrdinalIgnoreCase)) camera.FirstPerson = true;
        if (Value("ORBIT") is { } orbit && Numbers("ORBIT", orbit, 2, 3, "yaw,pitch[,distance]") is { } at)
            camera.SetOrbit(at[0], at[1], at.Length > 2 ? at[2] : camera.Distance);
        if (Value("LOOK") is { } look && Numbers("LOOK", look, 2, 2, "yaw,pitch") is { } angles)
            (camera.LookYaw, camera.LookPitch) = (angles[0], angles[1]);
    }

    /// <summary>The comma-separated numbers of <paramref name="text"/>, or null when they are not all numbers or not
    /// <paramref name="least"/> to <paramref name="most"/> of them.</summary>
    internal static float[]? ParseNumbers(string text, int least, int most)
    {
        var parts = text.Split(',');
        if (parts.Length < least || parts.Length > most) return null;
        var numbers = new float[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
                return null;
        return numbers;
    }

    private static float[]? Numbers(string name, string text, int least, int most, string form)
    {
        var numbers = ParseNumbers(text, least, most);
        if (numbers == null) Warn(name, $"'{text}' is not {form}");
        return numbers;
    }

    private static void WarnMode(string name, string mode, IEnumerable<string> modes) =>
        Warn(name, $"'{mode}' is not a mode ({string.Join(", ", modes)})");

    private static void Warn(string name, string problem) => Log.Warn($"{Prefix}{name}: {problem}.");
}
