using System;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace VoxelEngine.Core;

/// <summary>
/// The worldgen's 3D OpenSimplex2 noise (<see cref="FastNoiseLite"/> with <c>NoiseType.OpenSimplex2</c>, the default
/// rotation, one octave or FBm at the default lacunarity, gain and weighted strength), evaluated eight points at a
/// time with AVX2 (PERF G17). A batch is a GL-free twin of the vendored scalar code: every lane runs the same float and
/// integer operations in the same order (<c>SingleOpenSimplex2</c>'s two lattices, <c>GradCoord</c>'s hash and dot,
/// <c>GenFractalFBm</c>'s sum), taking both of a branch's sides and keeping the one the scalar code takes, so each
/// result is bit for bit <see cref="GetNoise(float, float, float)"/> at that point (<c>OpenSimplex2BatchTests</c>).
/// Without AVX2, and for the tail of a batch, the scalar noise itself runs. <see cref="CreateScalar"/> is the one place
/// the configuration is written, so the scalar noise and its twin cannot drift apart.
/// </summary>
public sealed unsafe class OpenSimplex2Batch
{
    private const int PrimeX = 501125321;
    private const int PrimeY = 1136930381;
    private const int PrimeZ = 1720413743;
    private const int HashMultiplier = 0x27d4eb2d;
    private const float Rotation3 = (float)(2.0 / 3.0);
    private const float Normalizer = 32.69428253173828125f;
    private const float Lacunarity = 2.0f;
    private const float Gain = 0.5f;
    private const float WeightedStrength = 0.0f;

    /// <summary>The lanes of one AVX2 evaluation.</summary>
    public const int Lanes = 8;

    // FastNoiseLite's Gradients3D, copied because the vendored file keeps it private; pinned for the gathers
    private static readonly float[] Gradients = CreateGradients();

    private readonly FastNoiseLite _scalar;
    private readonly int _seed;
    private readonly float _frequency;
    private readonly int _octaves;
    private readonly float _bounding;

    /// <summary>The noise for <paramref name="seed"/>, <paramref name="frequency"/> and <paramref name="octaves"/>
    /// (FBm above one), scalar and batched.</summary>
    public OpenSimplex2Batch(int seed, float frequency, int octaves)
    {
        _scalar = CreateScalar(seed, frequency, octaves);
        _seed = seed;
        _frequency = frequency;
        _octaves = Math.Max(1, octaves);
        _bounding = FractalBounding(_octaves);
    }

    /// <summary>
    /// The scalar noise for these parameters: OpenSimplex2 at <paramref name="frequency"/>, FBm over
    /// <paramref name="octaves"/> when there is more than one. Every worldgen OpenSimplex2 noise is built here.
    /// </summary>
    public static FastNoiseLite CreateScalar(int seed, float frequency, int octaves)
    {
        var noise = new FastNoiseLite(seed);
        noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
        noise.SetFrequency(frequency);

        if (octaves > 1)
        {
            noise.SetFractalType(FastNoiseLite.FractalType.FBm);
            noise.SetFractalOctaves(octaves);
        }

        return noise;
    }

    /// <summary>Whether the batched path runs on this machine (AVX2); otherwise every point takes the scalar noise.</summary>
    public static bool IsAccelerated => Avx2.IsSupported;

    /// <summary>The noise at one point: the scalar <see cref="FastNoiseLite.GetNoise(float, float, float)"/>.</summary>
    public float GetNoise(float x, float y, float z) => _scalar.GetNoise(x, y, z);

    /// <summary>
    /// The noise at every point (<paramref name="xs"/>[i], <paramref name="ys"/>[i], <paramref name="zs"/>[i]) into
    /// <paramref name="results"/>[i], each equal to <see cref="GetNoise(float, float, float)"/> at that point.
    /// </summary>
    public void GetNoise(ReadOnlySpan<float> xs, ReadOnlySpan<float> ys, ReadOnlySpan<float> zs, Span<float> results)
    {
        var count = results.Length;
        if (xs.Length < count || ys.Length < count || zs.Length < count)
            throw new ArgumentException("every coordinate span must cover the results");

        var i = 0;
        if (Avx2.IsSupported)
        {
            fixed (float* grads = Gradients)
            fixed (float* px = xs)
            fixed (float* py = ys)
            fixed (float* pz = zs)
            fixed (float* pr = results)
            {
                for (; i + Lanes <= count; i += Lanes)
                    Avx.Store(pr + i, Noise8(Avx.LoadVector256(px + i), Avx.LoadVector256(py + i),
                        Avx.LoadVector256(pz + i), grads));
            }
        }

        for (; i < count; i++)
            results[i] = _scalar.GetNoise(xs[i], ys[i], zs[i]);
    }

    // GetNoise: TransformNoiseCoordinate (frequency, then the DefaultOpenSimplex2 rotation), then the single noise or FBm
    private Vector256<float> Noise8(Vector256<float> x, Vector256<float> y, Vector256<float> z, float* grads)
    {
        var frequency = Vector256.Create(_frequency);
        x = Avx.Multiply(x, frequency);
        y = Avx.Multiply(y, frequency);
        z = Avx.Multiply(z, frequency);

        var r = Avx.Multiply(Avx.Add(Avx.Add(x, y), z), Vector256.Create(Rotation3));
        x = Avx.Subtract(r, x);
        y = Avx.Subtract(r, y);
        z = Avx.Subtract(r, z);

        if (_octaves == 1) return Single(_seed, x, y, z, grads);

        // GenFractalFBm
        var sum = Vector256<float>.Zero;
        var amp = Vector256.Create(_bounding);
        var one = Vector256.Create(1.0f);
        var half = Vector256.Create(0.5f);
        var weighted = Vector256.Create(WeightedStrength);
        var lacunarity = Vector256.Create(Lacunarity);
        var gain = Vector256.Create(Gain);
        var seed = _seed;
        for (var octave = 0; octave < _octaves; octave++)
        {
            var noise = Single(seed++, x, y, z, grads);
            sum = Avx.Add(sum, Avx.Multiply(noise, amp));
            // Lerp(1, (noise + 1) * 0.5, weightedStrength) = a + t * (b - a)
            var b = Avx.Multiply(Avx.Add(noise, one), half);
            amp = Avx.Multiply(amp, Avx.Add(one, Avx.Multiply(weighted, Avx.Subtract(b, one))));

            x = Avx.Multiply(x, lacunarity);
            y = Avx.Multiply(y, lacunarity);
            z = Avx.Multiply(z, lacunarity);
            amp = Avx.Multiply(amp, gain);
        }

        return sum;
    }

    // SingleOpenSimplex2 (3D): two offset rotated cube grids. Each lane adds the same terms in the same order as the
    // scalar code; a term the scalar code skips adds +0, which leaves the sum unchanged (it is never -0)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Single(int seedValue, Vector256<float> x, Vector256<float> y, Vector256<float> z,
        float* grads)
    {
        var zero = Vector256<float>.Zero;
        var signBit = Vector256.Create(-0.0f);
        var half = Vector256.Create(0.5f);
        var negHalf = Vector256.Create(-0.5f);
        var minusOne = Vector256.Create(-1.0f);
        var one = Vector256.Create(1.0f);
        var oneInt = Vector256.Create(1);
        var primeX = Vector256.Create(PrimeX);
        var primeY = Vector256.Create(PrimeY);
        var primeZ = Vector256.Create(PrimeZ);
        var seed = Vector256.Create(seedValue);

        // FastRound: f >= 0 ? (int)(f + 0.5f) : (int)(f - 0.5f), and f - 0.5f is f + -0.5f exactly
        var i = Avx.ConvertToVector256Int32WithTruncation(
            Avx.Add(x, Avx.BlendVariable(negHalf, half, Avx.CompareGreaterThanOrEqual(x, zero))));
        var j = Avx.ConvertToVector256Int32WithTruncation(
            Avx.Add(y, Avx.BlendVariable(negHalf, half, Avx.CompareGreaterThanOrEqual(y, zero))));
        var k = Avx.ConvertToVector256Int32WithTruncation(
            Avx.Add(z, Avx.BlendVariable(negHalf, half, Avx.CompareGreaterThanOrEqual(z, zero))));
        var x0 = Avx.Subtract(x, Avx.ConvertToVector256Single(i));
        var y0 = Avx.Subtract(y, Avx.ConvertToVector256Single(j));
        var z0 = Avx.Subtract(z, Avx.ConvertToVector256Single(k));

        var xNSign = Avx2.Or(Avx.ConvertToVector256Int32WithTruncation(Avx.Subtract(minusOne, x0)), oneInt);
        var yNSign = Avx2.Or(Avx.ConvertToVector256Int32WithTruncation(Avx.Subtract(minusOne, y0)), oneInt);
        var zNSign = Avx2.Or(Avx.ConvertToVector256Int32WithTruncation(Avx.Subtract(minusOne, z0)), oneInt);

        var ax0 = Avx.Multiply(Avx.ConvertToVector256Single(xNSign), Avx.Xor(x0, signBit));
        var ay0 = Avx.Multiply(Avx.ConvertToVector256Single(yNSign), Avx.Xor(y0, signBit));
        var az0 = Avx.Multiply(Avx.ConvertToVector256Single(zNSign), Avx.Xor(z0, signBit));

        i = Avx2.MultiplyLow(i, primeX);
        j = Avx2.MultiplyLow(j, primeY);
        k = Avx2.MultiplyLow(k, primeZ);

        var value = zero;
        var a = Avx.Subtract(Avx.Subtract(Vector256.Create(0.6f), Avx.Multiply(x0, x0)),
            Avx.Add(Avx.Multiply(y0, y0), Avx.Multiply(z0, z0)));

        for (var l = 0; ; l++)
        {
            // if (a > 0) value += (a * a) * (a * a) * GradCoord(seed, i, j, k, x0, y0, z0)
            var aa = Avx.Multiply(a, a);
            var center = Avx.Multiply(Avx.Multiply(aa, aa), GradCoord(seed, i, j, k, x0, y0, z0, grads));
            value = Avx.Add(value, Avx.And(center, Avx.CompareGreaterThan(a, zero)));

            // The one axis the scalar branch picks: x when ax0 >= ay0 and ax0 >= az0, else y when ay0 > ax0 and
            // ay0 >= az0, else z
            var onX = Avx.And(Avx.CompareGreaterThanOrEqual(ax0, ay0), Avx.CompareGreaterThanOrEqual(ax0, az0));
            var onY = Avx.AndNot(onX,
                Avx.And(Avx.CompareGreaterThan(ay0, ax0), Avx.CompareGreaterThanOrEqual(ay0, az0)));
            var onZ = Avx.AndNot(Avx.Or(onX, onY), Avx.CompareEqual(zero, zero));
            var reach = Avx.BlendVariable(Avx.BlendVariable(az0, ay0, onY), ax0, onX);
            var b = Avx.Add(Avx.Add(a, reach), reach);
            var bIn = Avx.CompareGreaterThan(b, one);
            b = Avx.Subtract(b, one);

            var bi = Avx2.Subtract(i, Avx2.And(Avx2.MultiplyLow(xNSign, primeX), onX.AsInt32()));
            var bj = Avx2.Subtract(j, Avx2.And(Avx2.MultiplyLow(yNSign, primeY), onY.AsInt32()));
            var bk = Avx2.Subtract(k, Avx2.And(Avx2.MultiplyLow(zNSign, primeZ), onZ.AsInt32()));
            var bx = Avx.BlendVariable(x0, Avx.Add(x0, Avx.ConvertToVector256Single(xNSign)), onX);
            var by = Avx.BlendVariable(y0, Avx.Add(y0, Avx.ConvertToVector256Single(yNSign)), onY);
            var bz = Avx.BlendVariable(z0, Avx.Add(z0, Avx.ConvertToVector256Single(zNSign)), onZ);
            var bb = Avx.Multiply(b, b);
            var side = Avx.Multiply(Avx.Multiply(bb, bb), GradCoord(seed, bi, bj, bk, bx, by, bz, grads));
            value = Avx.Add(value, Avx.And(side, bIn));

            if (l == 1) break;

            ax0 = Avx.Subtract(half, ax0);
            ay0 = Avx.Subtract(half, ay0);
            az0 = Avx.Subtract(half, az0);

            x0 = Avx.Multiply(Avx.ConvertToVector256Single(xNSign), ax0);
            y0 = Avx.Multiply(Avx.ConvertToVector256Single(yNSign), ay0);
            z0 = Avx.Multiply(Avx.ConvertToVector256Single(zNSign), az0);

            a = Avx.Add(a, Avx.Subtract(Avx.Subtract(Vector256.Create(0.75f), ax0), Avx.Add(ay0, az0)));

            i = Avx2.Add(i, Avx2.And(Avx2.ShiftRightArithmetic(xNSign, 1), primeX));
            j = Avx2.Add(j, Avx2.And(Avx2.ShiftRightArithmetic(yNSign, 1), primeY));
            k = Avx2.Add(k, Avx2.And(Avx2.ShiftRightArithmetic(zNSign, 1), primeZ));

            xNSign = Avx2.Subtract(Vector256<int>.Zero, xNSign);
            yNSign = Avx2.Subtract(Vector256<int>.Zero, yNSign);
            zNSign = Avx2.Subtract(Vector256<int>.Zero, zNSign);

            seed = Avx2.Xor(seed, Vector256<int>.AllBitsSet);
        }

        return Avx.Multiply(value, Vector256.Create(Normalizer));
    }

    // GradCoord: Hash (seed ^ x ^ y ^ z, times the multiplier), folded and masked to a gradient, dotted with (xd, yd, zd)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> GradCoord(Vector256<int> seed, Vector256<int> xPrimed, Vector256<int> yPrimed,
        Vector256<int> zPrimed, Vector256<float> xd, Vector256<float> yd, Vector256<float> zd, float* grads)
    {
        var hash = Avx2.Xor(Avx2.Xor(Avx2.Xor(seed, xPrimed), yPrimed), zPrimed);
        hash = Avx2.MultiplyLow(hash, Vector256.Create(HashMultiplier));
        hash = Avx2.Xor(hash, Avx2.ShiftRightArithmetic(hash, 15));
        hash = Avx2.And(hash, Vector256.Create(63 << 2));

        var xg = Avx2.GatherVector256(grads, hash, 4);
        var yg = Avx2.GatherVector256(grads + 1, hash, 4);
        var zg = Avx2.GatherVector256(grads + 2, hash, 4);
        return Avx.Add(Avx.Add(Avx.Multiply(xd, xg), Avx.Multiply(yd, yg)), Avx.Multiply(zd, zg));
    }

    // CalculateFractalBounding at the default gain
    private static float FractalBounding(int octaves)
    {
        var gain = MathF.Abs(Gain);
        var amp = gain;
        var ampFractal = 1.0f;
        for (var i = 1; i < octaves; i++)
        {
            ampFractal += amp;
            amp *= gain;
        }
        return 1 / ampFractal;
    }

    private static float[] CreateGradients()
    {
        float[] values =
        [
            0, 1, 1, 0,  0,-1, 1, 0,  0, 1,-1, 0,  0,-1,-1, 0,
            1, 0, 1, 0, -1, 0, 1, 0,  1, 0,-1, 0, -1, 0,-1, 0,
            1, 1, 0, 0, -1, 1, 0, 0,  1,-1, 0, 0, -1,-1, 0, 0,
            0, 1, 1, 0,  0,-1, 1, 0,  0, 1,-1, 0,  0,-1,-1, 0,
            1, 0, 1, 0, -1, 0, 1, 0,  1, 0,-1, 0, -1, 0,-1, 0,
            1, 1, 0, 0, -1, 1, 0, 0,  1,-1, 0, 0, -1,-1, 0, 0,
            0, 1, 1, 0,  0,-1, 1, 0,  0, 1,-1, 0,  0,-1,-1, 0,
            1, 0, 1, 0, -1, 0, 1, 0,  1, 0,-1, 0, -1, 0,-1, 0,
            1, 1, 0, 0, -1, 1, 0, 0,  1,-1, 0, 0, -1,-1, 0, 0,
            0, 1, 1, 0,  0,-1, 1, 0,  0, 1,-1, 0,  0,-1,-1, 0,
            1, 0, 1, 0, -1, 0, 1, 0,  1, 0,-1, 0, -1, 0,-1, 0,
            1, 1, 0, 0, -1, 1, 0, 0,  1,-1, 0, 0, -1,-1, 0, 0,
            0, 1, 1, 0,  0,-1, 1, 0,  0, 1,-1, 0,  0,-1,-1, 0,
            1, 0, 1, 0, -1, 0, 1, 0,  1, 0,-1, 0, -1, 0,-1, 0,
            1, 1, 0, 0, -1, 1, 0, 0,  1,-1, 0, 0, -1,-1, 0, 0,
            1, 1, 0, 0,  0,-1, 1, 0, -1, 1, 0, 0,  0,-1,-1, 0
        ];
        var pinned = GC.AllocateArray<float>(values.Length, pinned: true);
        values.CopyTo(pinned, 0);
        return pinned;
    }
}
