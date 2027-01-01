using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Water.Shores;

/// <summary>
/// Rolls shore forms from a lake's hash. Each is drawn in the frame of the shore point it is set at: "out" runs into the
/// lake, "along" follows the shore, both in shares of the form's own length.
/// </summary>
internal static class ShoreFormLayout
{
    /// <summary>A point of a lake's shore: its place, the unit direction into the lake and how far a form may run out.</summary>
    internal readonly record struct Anchor(float X, float Z, float OutX, float OutZ, float Length);

    // Shares of the forms rolled where the shore is not calm
    private static readonly (ShoreFormKind Kind, float Share)[] Shares =
    [
        (ShoreFormKind.Knob, 0.22f), (ShoreFormKind.Tongue, 0.17f), (ShoreFormKind.Hook, 0.14f),
        (ShoreFormKind.Headland, 0.2f), (ShoreFormKind.Bay, 0.13f), (ShoreFormKind.Inlet, 0.07f), (ShoreFormKind.Islands, 0.07f),
    ];

    /// <summary>The form a slot holds: calm with <see cref="GrandLakeConfig.CalmChance"/>, never the slot before's.</summary>
    internal static ShoreFormKind KindOf(ulong slot, ShoreFormKind before)
    {
        if (SplitMix64.Unit(slot, 0) < GrandLakeConfig.CalmChance && before != ShoreFormKind.Calm) return ShoreFormKind.Calm;
        var roll = SplitMix64.Unit(slot, 1);
        for (var k = 0; k < Shares.Length; k++)
        {
            roll -= Shares[k].Share;
            if (roll >= 0f && k < Shares.Length - 1) continue;
            return Shares[k].Kind != before ? Shares[k].Kind : Shares[(k + 1) % Shares.Length].Kind;
        }
        return ShoreFormKind.Calm;
    }

    /// <summary>Adds the forms of one slot at <paramref name="at"/>; <paramref name="headland"/> scales a headland's
    /// height.</summary>
    internal static void Add(List<ShoreForm> into, ShoreFormKind kind, ulong slot, in Anchor at, float headland)
    {
        if (kind == ShoreFormKind.Calm) return;
        // The form leans off the straight line out by up to a third of a right angle
        var pen = new Pen(at, (SplitMix64.Unit(slot, 2) - 0.5f) * 1f, SplitMix64.Unit(slot, 3) < 0.5f ? -1f : 1f);
        var bend = MathUtils.Lerp(0.05f, 0.3f, SplitMix64.Unit(slot, 4));
        var fat = MathUtils.Lerp(0.85f, 1.2f, SplitMix64.Unit(slot, 5));
        const float low = GrandLakeConfig.LowCrest;
        const float open = GrandLakeConfig.NeckWood;
        var flora = LakeHeads.WoodlandAt(at.X + at.OutX * 0.5f * at.Length, at.Z + at.OutZ * 0.5f * at.Length);
        switch (kind)
        {
            case ShoreFormKind.Knob:
                var knob = LakeHeads.Roll(slot, 12, 0.25f * fat * at.Length);
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(-0.12f, 0f, 0.3f * fat, low + 1f, open), pen.Node(0.2f, bend * 0.15f, 0.17f * fat, low, open),
                    pen.Node(0.45f, bend * 0.5f, 0.065f * fat, low - 1f, open),
                    pen.Node(0.56f, bend * 0.75f, 0.15f * fat, 0.6f * GrandLakeConfig.KnobCrest, knob),
                    pen.Node(0.74f, bend, 0.25f * fat, GrandLakeConfig.KnobCrest, knob),
                ], flora));
                break;
            case ShoreFormKind.Tongue:
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(-0.1f, 0f, 0.2f * fat, low, open), pen.Node(0.25f, bend * 0.2f, 0.09f * fat, low, open),
                    pen.Node(0.6f, bend * 0.7f, 0.055f * fat, low - 1f, open),
                    pen.Node(0.85f, bend * 1.3f, 0.045f * fat, low - 1.5f, open),
                ], flora));
                AddChain(into, pen, slot, flora, 0.97f, bend * 1.6f);
                break;
            case ShoreFormKind.Hook:
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(-0.1f, 0f, 0.2f * fat, low, open), pen.Node(0.3f, 0.02f, 0.085f * fat, low, open),
                    pen.Node(0.58f, 0.14f, 0.06f * fat, low - 1f, open), pen.Node(0.7f, 0.38f, 0.06f * fat, low - 1f, open),
                    pen.Node(0.62f, 0.64f, 0.075f * fat, low, open), pen.Node(0.45f, 0.78f, 0.06f * fat, low - 1f, open),
                ], flora));
                break;
            case ShoreFormKind.Headland:
                var crest = headland * MathUtils.Lerp(GrandLakeConfig.HeadlandMinCrest, GrandLakeConfig.HeadlandMaxCrest,
                    SplitMix64.Unit(slot, 6));
                var top = LakeHeads.Roll(slot, 12, 0.3f * fat * at.Length);
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(-0.25f, 0f, 0.34f * fat, 0.55f * crest, top), pen.Node(0.15f, bend * 0.3f, 0.32f * fat, crest, top),
                    pen.Node(0.42f, bend * 0.6f, 0.23f * fat, 0.8f * crest, top),
                ], flora));
                break;
            case ShoreFormKind.Bay:
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(-0.48f, bend * 0.4f, 0.36f * fat), pen.Node(0.05f, 0f, 0.2f * fat),
                ], flora));
                break;
            case ShoreFormKind.Inlet:
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(0.1f, 0f, 0.13f * fat), pen.Node(-0.35f, bend * 0.6f, 0.08f * fat),
                    pen.Node(-0.75f, bend * 0.2f, 0.06f * fat), pen.Node(-1.05f, bend * 1.2f, 0.04f * fat),
                ], flora));
                break;
            case ShoreFormKind.Islands:
                var island = LakeHeads.Roll(slot, 12, 0.15f * fat * at.Length);
                into.Add(new ShoreForm(kind,
                [
                    pen.Node(0.62f, -0.1f, 0.13f * fat, GrandLakeConfig.KnobCrest, island),
                    pen.Node(0.72f, 0.12f, 0.1f * fat, 0.6f * GrandLakeConfig.KnobCrest, island),
                ], flora));
                AddChain(into, pen, slot, flora, 0.8f, 0.36f);
                break;
        }
    }

    // Up to three islets, smaller and smaller, leading on from a tip
    private static void AddChain(List<ShoreForm> into, in Pen pen, ulong slot, Biome flora, float outward, float along)
    {
        var count = (int)(SplitMix64.Unit(slot, 7) * 4f);
        for (var k = 0; k < count; k++)
        {
            var step = 0.13f * (k + 1);
            var radius = MathUtils.Lerp(0.055f, 0.03f, k / 4f);
            into.Add(new ShoreForm(ShoreFormKind.Islands,
            [
                pen.Node(outward + step * 0.55f, along + step * (0.5f + SplitMix64.Unit(slot, 8 + k)),
                    radius, GrandLakeConfig.LowCrest, LakeHeads.Roll(slot, 14 + 2 * k, radius * pen.Length)),
            ], flora));
        }
    }

    // Turns shares of the form's length, out and along, into world nodes
    private readonly struct Pen
    {
        private readonly Anchor _at;
        private readonly float _outX, _outZ, _alongX, _alongZ;

        internal Pen(in Anchor at, float lean, float side)
        {
            _at = at;
            var (sin, cos) = MathF.SinCos(lean);
            (_outX, _outZ) = (at.OutX * cos - at.OutZ * sin, at.OutX * sin + at.OutZ * cos);
            (_alongX, _alongZ) = (-_outZ * side, _outX * side);
        }

        internal float Length => _at.Length;

        internal ShoreNode Node(float outward, float along, float radius, float crest = 0f, float wood = 0f) => new(
            _at.X + (_outX * outward + _alongX * along) * _at.Length,
            _at.Z + (_outZ * outward + _alongZ * along) * _at.Length,
            MathF.Max(GrandLakeConfig.MinNeckRadius, radius * _at.Length), crest, wood);
    }
}
