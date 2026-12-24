using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Self;

/// <summary>
/// The effects several hearts and traits share on yourself, one rule each: the lasting effects' names, cooling and
/// warming the body, wetting it, feeding it from the plants around, the ping and the storm's danger. A heart and its
/// own trait read the same on yourself (storm and chain, light and glow), so both call the rule here.
/// </summary>
internal static class SelfEffects
{
    public const string StoneSkin = "stone_skin";
    public const string IronSkin = "iron_skin";
    public const string Weightless = "weightless";
    public const string Sinking = "sinking";
    public const string Anchored = "anchored";
    public const string StaticCharge = "static_charge";
    public const string Radiant = "radiant";
    public const string Verdant = "verdant";
    public const string Quickened = "quickened";
    public const string Soaked = "soaked";
    public const string Hidden = "hidden";
    public const string IceShell = "ice_shell";
    public const string SpiritBond = "spirit_bond";
    public const string MirrorWard = "mirror_ward";
    public const string Burning = "burning";
    public const string Frostburn = "frostburn";
    public const string Featherfall = "featherfall";

    /// <summary>Frost on yourself: the burning ends, the fires at the feet go out and the heat gauge cools, at a
    /// little cold.</summary>
    public static void Cool(SelfCast cast)
    {
        cast.Remove(Burning);
        cast.World.Douse(cast.Feet);
        if (cast.Target.Health is not { } health || cast.Body == null) return;
        var exposure = health.Exposure;
        exposure.Set(exposure.Heat * SelfCastConfig.CoolHeatShare,
            Math.Min(1f, exposure.Cold + SelfCastConfig.CoolColdAdded));
        cast.World.MarkStatus(cast.Target);
    }

    /// <summary>Warmth on yourself: the frostburn ends, the body dries and the cold gauge falls, at the price of a
    /// little heat and health.</summary>
    public static void Warm(SelfCast cast)
    {
        cast.Remove(Frostburn);
        cast.Remove(Soaked);
        if (cast.Target.Health is not { } health || cast.Body == null) return;
        var exposure = health.Exposure;
        exposure.Set(Math.Min(1f, exposure.Heat + SelfCastConfig.WarmHeatAdded),
            exposure.Cold * SelfCastConfig.WarmColdShare);
        cast.World.Backlash(cast.Target, SelfCastConfig.WarmHealthPrice, "warmed themself too well");
    }

    /// <summary>Water on yourself: wet through, the burning and the fires at the feet put out.</summary>
    public static void Soak(SelfCast cast, int strength)
    {
        cast.Remove(Burning);
        cast.World.Douse(cast.Feet);
        cast.Apply(Soaked, strength);
    }

    /// <summary>Storm on yourself: a static crackle; standing in water or soaked, it shocks its own body too.</summary>
    public static void Charge(SelfCast cast, int strength)
    {
        cast.Apply(StaticCharge, strength);
        if (!ConductsToSelf(cast)) return;
        cast.World.Backlash(cast.Target, SelfCastConfig.StormSelfShock * strength, "was struck by their own storm");
        cast.World.Show(SpellFx.Ring(cast.Eye - Vector3.UnitY * 0.8f, 0.9f, SpellLook.ColorOf(cast.Reading)));
    }

    /// <summary>Whether storm reaches the target's own body: it stands in water or is soaked.</summary>
    public static bool ConductsToSelf(SelfCast cast) => cast.World.Wades(cast.Eye) || cast.Has(Soaked);

    /// <summary>
    /// Hunger on yourself: eats from the wild plants within <see cref="SelfCastConfig.HungerReach"/> (a plant is
    /// grazed, never removed) and heals for each, up to <see cref="SelfCastConfig.HungerMaxPlants"/> a point of
    /// strength; with nothing to eat it turns on its caster and bites. Returns the plants eaten.
    /// </summary>
    public static int Graze(SelfCast cast, int strength)
    {
        var plants = cast.World.PlantsNear(cast.Feet, SelfCastConfig.HungerReach,
            SelfCastConfig.HungerMaxPlants * strength, out var last);
        if (plants == 0)
        {
            cast.World.Backlash(cast.Target, SelfCastConfig.HungerStarvedBite, "was eaten by their own hunger");
            cast.World.Show(SpellFx.Impact(cast.Eye - Vector3.UnitY * 0.5f, SpellLook.ColorOf(cast.Reading))
                with { Sprite = SpellLook.SpriteOf(cast.Reading), Size = 1f });
            return 0;
        }
        cast.World.Heal(cast.Target, plants * SelfCastConfig.HungerHealthPerPlant);
        cast.World.Show(SpellFx.Line(last + new Vector3(0.5f, 0.5f, 0.5f), cast.Eye - Vector3.UnitY * 0.6f,
            SpellLook.ColorOf(cast.Reading)));
        return plants;
    }

    /// <summary>Echo on yourself: a ping that outlines the ores and mobs behind stone around the target for a moment,
    /// shown to the target alone (the others see the ring go out).</summary>
    public static void Ping(SelfCast cast, int strength)
    {
        cast.World.Show(SpellFx.Ping(cast.Eye, SelfCastConfig.PingReachPerStrength * strength,
            SpellLook.ColorOf(cast.Reading), SpellLook.SpriteOf(cast.Reading), cast.Target.PlayerId));
        cast.World.Sound(SfxLibrary.SpellImpactGroup, cast.Eye);
    }

    /// <summary>Void and pull on yourself: the drops around are drawn to the target for a moment.</summary>
    public static void DrawDrops(SelfCast cast, int strength) =>
        cast.World.Launch(new DropDrawBody(cast, SelfCastConfig.DrawSeconds * cast.DurationScale(strength)));

    /// <summary>Burns away the worst harmful effect on the target (the one that hurts most, else the one that slows
    /// most), at a little health; whether one went (with none, it costs nothing).</summary>
    public static bool Cleanse(SelfCast cast)
    {
        if (cast.Target.Health is not { } health || cast.Body == null) return false;
        StatusEffect? worst = null;
        foreach (var effect in StatusEffectRegistry.All)
        {
            if (!health.Effects.IsActive(effect) || !IsHarmful(effect)) continue;
            if (worst == null || Harm(effect) > Harm(worst)) worst = effect;
        }
        if (worst == null) return false;
        health.Effects.Remove(worst);
        cast.World.Backlash(cast.Target, SelfCastConfig.WitherHealthPrice, "burned away too much of themself");
        cast.World.MarkStatus(cast.Target);
        return true;

        static float Harm(StatusEffect effect) => effect.DamageShare * 10f + (1f - effect.MoveFactor) + (1f - effect.AttackFactor);
    }

    /// <summary>Whether <paramref name="effect"/> harms its target: it deals damage or slows it, and is no ward of
    /// a self cast (a stone skin's slowness is the skin's own).</summary>
    public static bool IsHarmful(StatusEffect effect) =>
        !effect.Ward.DoesSomething && (effect.DamageShare > 0f || effect.MoveFactor < 1f || effect.AttackFactor < 1f);

    /// <summary>The helper spirit: bonded for the effect's time, one per caster (a new one sends the old one home).</summary>
    public static void CallSpirit(SelfCast cast, int strength)
    {
        if (!cast.Apply(SpiritBond, strength)) return;
        cast.World.Launch(new WardSpiritBody(cast, SelfCastConfig.SpiritSeconds * cast.DurationScale(strength)));
    }

    /// <summary>The guard pane that turns with the target and returns arrows and enemy spells.</summary>
    public static void RaisePane(SelfCast cast, int strength)
    {
        if (!cast.Apply(MirrorWard, strength)) return;
        cast.World.Launch(new WardPaneBody(cast, SelfCastConfig.PaneSeconds * cast.DurationScale(strength)));
    }

    /// <summary>The flat ground or cloud of the element around the target (linger, cloud): a zone that hurts mobs
    /// with the spell's traits and never touches a player.</summary>
    public static void Zone(SelfCast cast, int strength, bool flat)
    {
        var at = flat ? cast.World.GroundUnder(cast.Feet + Vector3.UnitY * 0.5f, 3) + Vector3.UnitY * 0.05f
            : cast.Eye - Vector3.UnitY * 0.5f;
        cast.World.Launch(new Traits.ZoneBody(cast.Form.SentOn(at, Vector3.UnitY, 1f), at,
            SelfCastConfig.ZoneRadius * (1f + 0.25f * (strength - 1)), SelfCastConfig.ZoneSeconds * cast.DurationScale(strength), flat));
    }
}
