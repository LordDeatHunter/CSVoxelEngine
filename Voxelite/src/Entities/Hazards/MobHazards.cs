using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Mires;
using VoxelEngine.Player;
using VoxelEngine.Status;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// What the world does to one mob's body each frame, in the authoritative simulation only (<see cref="Mob.UpdateHazards"/>):
/// lava, water to a kind it hurts, a head stuck in a block or under a mire and thorns, each only where <see cref="Mob.Harm"/> says it
/// hurts. All but the thorns cost a share of the mob's full health per tick spent in them, and leaving clears the partial
/// tick, so a brush never eats an instant hit.
/// </summary>
internal sealed class MobHazards(Mob mob)
{
    private readonly ContactTicker _contact = new();
    private float _lavaTimer;
    private float _waterTimer;
    private float _soakedTimer;
    private float _suffocationTimer;

    /// <summary>One frame of them. <paramref name="breathPoint"/> is the point that must be clear of blocks, for a body that
    /// <paramref name="suffocates"/>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, Vector3 breathPoint, bool suffocates)
    {
        var harm = mob.Harm;
        var living = !mob.IsDying;
        Bite(ref _lavaTimer, living && harm.Lava
                                    && MobLava.BodyInLava(mob.Position, mob.BodyHalfExtent, mob.BodyHalfHeight, chunks),
            deltaTime, MobConfig.MobLavaTickSeconds, MobConfig.MobLavaDamageShare);

        var inWater = living && harm.Water && MobWater.BodyInWater(mob.Position, mob.BodyHalfExtent, mob.BodyHalfHeight, chunks);
        Bite(ref _waterTimer, inWater, deltaTime, MobConfig.MobWaterTickSeconds, MobConfig.MobWaterDamageShare);
        // Dripping wet it hurts on, more gently; in the water the water itself is the hurt
        Bite(ref _soakedTimer, living && harm.Water && !inWater && MobWater.IsSoaked(mob), deltaTime,
            MobConfig.MobSoakedTickSeconds, MobConfig.MobSoakedDamageShare);

        Bite(ref _suffocationTimer, living && suffocates
                && (BodyCollision.HeadStuck(breathPoint, chunks) || harm.Mire && MireContact.Covers(breathPoint, chunks, out _)), deltaTime,
            MobConfig.MobSuffocationTickSeconds, MobConfig.MobSuffocationDamageShare);
        UpdateContact(deltaTime, chunks, living && harm.Thorns);
    }

    /// <summary>Health one tick costs a mob whose full health is <paramref name="maxHealth"/>: <paramref name="share"/> of
    /// it, at least 1.</summary>
    public static int DamagePerTick(int maxHealth, float share) => Math.Max(1, (int)MathF.Ceiling(maxHealth * share));

    private void Bite(ref float timer, bool hurts, float deltaTime, float tickSeconds, float share)
    {
        if (!hurts)
        {
            timer = 0f;
            return;
        }

        timer += deltaTime;
        while (timer >= tickSeconds && !mob.IsDead)
        {
            timer -= tickSeconds;
            mob.TakeDamage(DamagePerTick(mob.MaxHealth, share));
        }
    }

    private void UpdateContact(float deltaTime, ChunkManager chunks, bool pricked)
    {
        if (!pricked) return;
        var feet = mob.Position - new Vector3(0f, mob.BodyHalfHeight, 0f);
        var touch = ContactDamage.Touching(chunks, feet, mob.BodyHalfExtent, mob.BodyHalfHeight * 2f, mob: true);
        var damage = _contact.Tick(deltaTime, touch, feet, out var carrier);
        if (damage > 0) mob.TakeDamage(damage);
        if (carrier != null) StatusEffects.Apply(mob, carrier.Effect!, carrier.EffectScale);
    }
}
