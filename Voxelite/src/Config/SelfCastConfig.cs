namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the self casts (sneak + right-click: <c>Magic/Arcana/Casting/Self</c>). What a lasting effect does is
/// data (<c>assets/data/effects</c>, its <c>ward</c> block); these are the constants of the instant effects, how
/// strength and a charge stretch them, and the bodies a self cast leaves. First guesses.
/// </summary>
public static class SelfCastConfig
{
    /// <summary>What each point of strength past the first adds to a lasting effect's duration (doubles last longer,
    /// they never stack).</summary>
    public const float DurationPerStrength = 0.35f;

    /// <summary>What a full charge adds to a lasting effect's duration.</summary>
    public const float ChargeDurationShare = 0.6f;

    // --- Air: the high jump ---

    /// <summary>The upward speed the air heart throws the caster with, blocks a second, and what each point adds.</summary>
    public const float AirLiftSpeed = 15f;
    public const float AirLiftPerStrength = 3f;

    /// <summary>The little forward push the high jump keeps along the look, blocks a second.</summary>
    public const float AirForwardSpeed = 3f;

    /// <summary>The featherfall that lets the high jump land unhurt, as a share of the effect's own duration.</summary>
    public const float AirFeatherShare = 0.08f;

    // --- Push: the wind at your back ---

    /// <summary>The speed the push trait throws the caster backward with, blocks a second, per point, and its lift.</summary>
    public const float PushSpeed = 9f;
    public const float PushLift = 4f;

    // --- Blood and leech: health and mana ---

    /// <summary>The mana the blood heart gives back per point of strength (it was paid for in health).</summary>
    public const float BloodManaPerStrength = 18f;

    /// <summary>The mana the leech trait spends per point and the health each of those mana points buys.</summary>
    public const float LeechManaPerStrength = 12f;
    public const float LeechHealthPerMana = 0.5f;

    // --- Fire and frost: warmth and cool ---

    /// <summary>What the fire heart leaves of the cold gauge, and what it adds to the heat gauge (its price, with the
    /// health below).</summary>
    public const float WarmColdShare = 0.2f;
    public const float WarmHeatAdded = 0.15f;
    public const int WarmHealthPrice = 2;

    /// <summary>What the frost heart leaves of the heat gauge, and the cold it adds.</summary>
    public const float CoolHeatShare = 0.2f;
    public const float CoolColdAdded = 0.1f;

    /// <summary>The burning a non-held burn on yourself sets, as a share of the effect's duration.</summary>
    public const float BurnSelfShare = 0.35f;

    // --- Storm: the crackle and its danger ---

    /// <summary>The shock a storm self cast deals its own caster standing in water or soaked, per point.</summary>
    public const int StormSelfShock = 6;

    /// <summary>How far the static crackle reaches for the mob that hit, blocks, and the damage it deals per point.</summary>
    public const float StaticReach = 4.5f;
    public const int StaticDamage = 6;

    // --- Wither: burning away a harm ---

    /// <summary>The health the wither trait takes for each harmful effect it burns away.</summary>
    public const int WitherHealthPrice = 2;

    // --- Hunger and devour: feeding from the plants around ---

    /// <summary>How far the hunger heart looks for plants, blocks; the health each plant gives, and the most plants
    /// one cast eats.</summary>
    public const int HungerReach = 3;
    public const int HungerHealthPerPlant = 2;
    public const int HungerMaxPlants = 5;

    /// <summary>What a hunger heart that found nothing to eat bites its caster for.</summary>
    public const int HungerStarvedBite = 4;

    // --- Void and pull: drops drawn in ---

    /// <summary>How far the drops are drawn from, blocks, how hard, blocks a second squared (it has to beat the ground's
    /// friction), how much of a lift rides with the pull, so a drop skims instead of dragging, and how long, seconds.</summary>
    public const float DrawReach = 10f;
    public const float DrawSpeed = 26f;
    public const float DrawLift = 0.35f;
    public const float DrawSeconds = 2.5f;

    // --- Echo and phase: the ping ---

    /// <summary>How far the ping outlines ores and mobs behind stone, blocks, per point (the first point's included),
    /// and how long the outlines stay, seconds.</summary>
    public const float PingReachPerStrength = 12f;
    public const float PingSeconds = 3.5f;

    /// <summary>The farthest a ping's outline scan reaches on the client, in blocks, whatever its strength: the scan
    /// runs once on the main thread.</summary>
    public const int PingScanCap = 28;

    /// <summary>How many ore cells one ping outlines at most (the nearest first).</summary>
    public const int PingMaxOres = 160;

    // --- Repeat, split, skyfall ---

    /// <summary>The gap before the self effect fires again, seconds.</summary>
    public const float RepeatDelaySeconds = 0.9f;

    /// <summary>How far a split copy looks for the nearest ally, blocks.</summary>
    public const float SplitReach = 12f;

    /// <summary>How far the skyfall looks for the mob to strike, blocks.</summary>
    public const float SkyfallReach = 10f;

    // --- The bodies a self cast leaves ---

    /// <summary>How long the helper spirit stays at strength 1, seconds, and how far it reaches for what hurt you.</summary>
    public const float SpiritSeconds = 20f;
    public const float SpiritReach = 6f;

    /// <summary>The guard pane: how far in front of the eye it floats, how far to the offhand side and how far below the
    /// eye (low and aside, so it never walls off the first-person view), its drawn half width, the reach around it that
    /// still returns a missile (the whole front of the body), and how long it stands at strength 1, seconds.</summary>
    public const float PaneDistance = 0.9f;
    public const float PaneSideOffset = 0.6f;
    public const float PaneDrop = 0.75f;
    public const float PaneHalfWidth = 0.45f;
    public const float PaneCatchRadius = 1.2f;
    public const float PaneSeconds = 8f;

    /// <summary>The radius and seconds of the cloud and the patch a self cast leaves around the caster.</summary>
    public const float ZoneRadius = 2.6f;
    public const float ZoneSeconds = 5f;

    // --- How it looks ---

    /// <summary>How long the wrap of the aspect's strip winds around the caster, seconds.</summary>
    public const float WrapSeconds = 1.1f;

    /// <summary>How strong the light a radiant body sheds is (a glowing spell mote's is 1.6).</summary>
    public const float RadiantLight = 2.2f;

    /// <summary>How far from the body's axis a wrap's strip winds, in blocks.</summary>
    public const float WrapRadius = 0.6f;

    /// <summary>In the viewer's own first-person view a wrap keeps its low turns, and above the chest only the pieces
    /// that pass beside the view (between <see cref="WrapAimClearCos"/> and <see cref="WrapSideCos"/> of the facing,
    /// the screen's lower corners) up to <see cref="WrapFirstPersonTop"/> blocks over the feet, a little under the
    /// eye, so it crosses the corners and never the aim.</summary>
    public const float WrapFirstPersonChest = 1.0f;
    public const float WrapFirstPersonTop = 1.42f;
    public const float WrapAimClearCos = 0.82f;
    public const float WrapSideCos = 0.17f;

    /// <summary>How many sprites a wrap's strip is made of at strength 1, and how many more each strength adds.</summary>
    public const int WrapSprites = 10;
    public const int WrapSpritesPerStrength = 3;

    /// <summary>How long the staff stays turned toward the body after a self cast, seconds.</summary>
    public const float PoseSeconds = 0.55f;
}
