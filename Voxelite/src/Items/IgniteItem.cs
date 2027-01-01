using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Items;

/// <summary>
/// Strikes a spark at the aimed block: a dry explosive is lit, a fully built firepit, a fueled kiln or a covered
/// log pile lights, and any other block is struck itself: one that burns catches fire, one that does not gets a small
/// flame on the struck face that goes out by itself (<c>BlockFireManager.Strike</c>).
/// Every attempt spends one durability and starts the item's use delay, and is heard: the strike itself from the
/// striker (the item's use sound), then at the target either what caught or the sparks fizzling out
/// (<see cref="IItemUseWorld.StrikeFizzled"/>). Aiming at nothing, at a block already burning or at a structure that cannot be lit now
/// does nothing (and its timed use never starts charging there, <see cref="HasUseTarget"/>).
/// Never morphs — ignite items wear out instead of swapping. One without durability (an ember shard) burns up
/// instead (<see cref="SpendsItself"/>): it stacks, always catches and spends one unit per fire (the small flame on a
/// block that does not burn costs it nothing).
/// The targets are separate virtuals so a per-item class can narrow them (a spark that
/// lights piles but never lights an explosive overrides <see cref="CanLightExplosives"/> to false).
/// </summary>
public class IgniteItem : Item
{
    internal IgniteItem(ItemFactory.ItemSpec spec) : base(spec)
    {
    }

    /// <summary>Whether this item may light explosive blocks.</summary>
    protected virtual bool CanLightExplosives => true;

    /// <summary>Whether this item may light firepit piles.</summary>
    protected virtual bool CanLightPile => true;

    /// <summary>Whether this item may light a fueled kiln or a loaded bloomery.</summary>
    protected virtual bool CanLightKiln => true;

    /// <summary>Whether lighting something spends one unit of the stack instead of wearing a tool: an ignite item
    /// that declares no durability, which the loader only allows with a certain spark.</summary>
    public bool SpendsItself => MaxDurability == 0;

    /// <summary>The wait before another strike after a spark that did not catch: a fraction of the full use delay.</summary>
    public float FailedStrikeDelaySeconds => UseDelaySeconds * IgniteConfig.FailedStrikeDelayFraction;

    // What a strike at the aimed cell would act on
    private enum Target
    {
        None,
        Explosive,
        Kiln,
        Pile,
        Block,
    }

    /// <inheritdoc />
    public override bool HasUseTarget(ItemUseContext ctx) =>
        IsReady(ctx.World) && FindTarget(ctx, out _, out _, out _, out _, out _) != Target.None;

    public override ItemUseResult OnUse(ItemUseContext ctx, ItemStack? stack)
    {
        var world = ctx.World;
        if (!IsReady(world))
            return ItemUseResult.Ignored;
        var target = FindTarget(ctx, out var hx, out var hy, out var hz, out var hitId, out var normal);
        if (target == Target.None)
            return ItemUseResult.Ignored;

        // A fire is what a shard is spent on: the small flame on a block that does not burn is free
        var fire = target != Target.Block || world.BurnsBlock(hitId);
        if (world.DefersChance)
            return DeferredStrike(world, fire);

        switch (target)
        {
            case Target.Explosive:
            {
                var primed = !world.IsCellSubmerged(hx, hy, hz)
                    && world.NextUseRoll() < UseChance;
                if (primed)
                {
                    var cell = new System.Numerics.Vector3(hx, hy, hz);
                    if (world.RemoveCellForPrime(cell))
                    {
                        world.SpawnPrimed(cell, hitId);
                        world.ScheduleFluidAround(cell);
                    }
                    else
                    {
                        primed = false;
                    }
                }
                return Struck(world, primed, hx, hy, hz);
            }
            case Target.Kiln:
            {
                var kindled = world.NextUseRoll() < UseChance && world.IgniteKiln(hx, hy, hz);
                return Struck(world, kindled, hx, hy, hz);
            }
            case Target.Block:
            {
                var lit = world.NextUseRoll() < UseChance && world.StrikeFire(hx, hy, hz, normal);
                return Struck(world, lit, hx, hy, hz, spends: fire);
            }
            default:
            {
                var lit = world.NextUseRoll() < UseChance && world.IgniteCampfire(hx, hy, hz);
                return Struck(world, lit, hx, hy, hz);
            }
        }
    }

    // The use delay belongs to a tool instance; a stack of shards has none and is always ready
    private bool IsReady(IItemUseWorld world) => SpendsItself || world.ToolReady();

    // What a strike costs: a tool wears whether or not the spark caught, a shard is spent only on a fire it lit
    private void Spend(IItemUseWorld world, bool caught)
    {
        if (!SpendsItself)
            world.DamageTool();
        else if (caught && !world.IsCreative)
            world.ConsumeSelected();
    }

    // The end of every strike that had a target: the strike is paid for, and a spark that did not catch fizzles at the cell
    // (what did catch makes its own sound there: the fire's whoomp, the fuse)
    private ItemUseResult Struck(IItemUseWorld world, bool caught, int x, int y, int z, bool spends = true)
    {
        Spend(world, caught && spends);
        world.MarkToolUsed(caught ? UseDelaySeconds : FailedStrikeDelaySeconds);
        if (caught) return ItemUseResult.Succeed(null);
        world.StrikeFizzled(x, y, z);
        return ItemUseResult.Failed;
    }

    // The aimed cell and what a strike there would act on: a dry explosive, a fueled kiln (or a bloomery with ore and
    // fuel) from any of its cells, or a full, unlit branch pile. Anything else (an unfinished pile, a kiln that is not
    // ready) is struck as the block it is. A block already burning is no target at all, so a strike against it spends
    // neither durability nor the use delay
    private Target FindTarget(ItemUseContext ctx, out int hx, out int hy, out int hz, out ushort hitId,
        out System.Numerics.Vector3 normal)
    {
        var world = ctx.World;
        hx = hy = hz = 0;
        hitId = 0;
        if (!world.RaycastSolid(ctx.MaxDistance, out var hit, out normal))
            return Target.None;

        hx = (int)hit.X;
        hy = (int)hit.Y;
        hz = (int)hit.Z;
        if (!world.TryGetCell(hx, hy, hz, out hitId, out var hitState))
            return Target.None;

        // A wet fuse never catches: a tool may still wear itself out on it, but a shard is never wasted there
        if (CanLightExplosives && world.IsExplosive(hx, hy, hz))
            return SpendsItself && world.IsCellSubmerged(hx, hy, hz) ? Target.None : Target.Explosive;
        if (CanLightKiln && world.CanIgniteKiln(hx, hy, hz))
            return Target.Kiln;

        var pile = BlockType.ById[UseBlockId];
        if (CanLightPile && pile != null && hitId == UseBlockId
            && world.PileCountFor(UseBlockId, hx, hy, hz, hitState) >= pile.StackMax)
            return world.IsCampfireLit(hx, hy, hz) ? Target.None : Target.Pile;
        return world.CanStrikeFire(hx, hy, hz) ? Target.Block : Target.None;
    }

    // A connected client's strike: the server rolls the spark, so this side lights and primes nothing itself (the
    // server's station snapshot or primed block shows what caught) and only claims the attempt, which wears the tool
    // (or spends the shard) and sends the Use the server replays
    private ItemUseResult DeferredStrike(IItemUseWorld world, bool fire)
    {
        // The server rolls the spark and this side cannot tell a miss from a catch, so it waits the miss's short delay
        // (a catch leaves no target to strike again anyway)
        world.MarkToolUsed(FailedStrikeDelaySeconds);
        Spend(world, caught: fire);
        return ItemUseResult.Succeed(null);
    }
}
