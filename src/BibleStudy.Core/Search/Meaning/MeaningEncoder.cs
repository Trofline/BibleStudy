using System.Numerics;
using System.Runtime.InteropServices;

namespace BibleStudy.Core.Search.Meaning;

/// <summary>
/// Turns a sentence into a row of numbers that stands for its meaning: a transformer of the BERT kind, computed right here in C# (a question has
/// a dozen or two word pieces, so no library with native code is needed, which would have to be there for every system). The weights stay whole
/// numbers of one byte with a scale per row, as they are in the file.
/// </summary>
public sealed class MeaningEncoder
{
    sealed record Linear(string Weights, float[] Scale, float[] Bias);
    sealed record Layer(Linear Q, Linear K, Linear V, Linear O, Linear Up, Linear Down, float[] Norm1, float[] Norm2);

    readonly MeaningPack _pack;
    readonly int _dim, _heads;
    readonly float _eps;
    readonly float[] _positions, _embScale, _embNorm;
    readonly Layer[] _layers;

    public MeaningEncoder(MeaningPack pack)
    {
        _pack = pack;
        var h = pack.Info;
        (_dim, _heads, _eps) = (h.Dim, h.Heads, h.NormEps);
        _positions = pack.Floats("pos"); _embScale = pack.Floats("emb.s"); _embNorm = pack.Floats("embnorm");
        Linear L(int i, string name) => new($"{i}.{name}.w", pack.Floats($"{i}.{name}.s"), pack.Floats($"{i}.{name}.b"));
        _layers = [.. Enumerable.Range(0, h.Layers).Select(i => new Layer(L(i, "q"), L(i, "k"), L(i, "v"), L(i, "o"), L(i, "up"), L(i, "down"), pack.Floats($"{i}.norm1"), pack.Floats($"{i}.norm2")))];
    }

    /// <summary>The meaning of the word pieces: a vector of length 1.</summary>
    public float[] Encode(IReadOnlyList<int> tokens)
    {
        var n = tokens.Count;
        var x = new float[n * _dim];
        var emb = _pack.SBytes("emb");
        for (var t = 0; t < n; t++)
            for (var d = 0; d < _dim; d++)
                x[t * _dim + d] = emb[tokens[t] * _dim + d] * _embScale[tokens[t]] + _positions[t * _dim + d];
        Normalize(x, _embNorm);

        foreach (var layer in _layers)
        {
            Add(x, Apply(Attend(Apply(x, layer.Q), Apply(x, layer.K), Apply(x, layer.V), n), layer.O));
            Normalize(x, layer.Norm1);
            var up = Apply(x, layer.Up);
            for (var i = 0; i < up.Length; i++) up[i] = Gelu(up[i]);
            Add(x, Apply(up, layer.Down));
            Normalize(x, layer.Norm2);
        }

        // the mean of all pieces
        var v = new float[_dim];
        for (var t = 0; t < n; t++) for (var d = 0; d < _dim; d++) v[d] += x[t * _dim + d];
        ToLengthOne(v);
        return v;
    }

    float[] Attend(float[] q, float[] k, float[] v, int n)
    {
        var size = _dim / _heads;
        var root = 1 / MathF.Sqrt(size);
        var y = new float[n * _dim];
        var w = new float[n];
        for (var h = 0; h < _heads; h++)
            for (var t = 0; t < n; t++)
            {
                var qt = q.AsSpan(t * _dim + h * size, size);
                var max = float.NegativeInfinity;
                for (var o = 0; o < n; o++) max = Math.Max(max, w[o] = Dot(qt, k.AsSpan(o * _dim + h * size, size)) * root);
                var sum = 0f;
                for (var o = 0; o < n; o++) sum += w[o] = MathF.Exp(w[o] - max);
                var yt = y.AsSpan(t * _dim + h * size, size);
                for (var o = 0; o < n; o++)
                {
                    var share = w[o] / sum;
                    var vo = v.AsSpan(o * _dim + h * size, size);
                    for (var d = 0; d < size; d++) yt[d] += share * vo[d];
                }
            }
        return y;
    }

    /// <summary>x · W + b for every row of x.</summary>
    float[] Apply(float[] x, Linear m)
    {
        var weights = _pack.SBytes(m.Weights);
        var outs = m.Bias.Length;
        var ins = weights.Length / outs;
        var rows = x.Length / ins;
        var y = new float[rows * outs];
        for (var o = 0; o < outs; o++)
        {
            var w = weights.Slice(o * ins, ins);
            for (var r = 0; r < rows; r++) y[r * outs + o] = Dot(x.AsSpan(r * ins, ins), w) * m.Scale[o] + m.Bias[o];
        }
        return y;
    }

    static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var va = MemoryMarshal.Cast<float, Vector<float>>(a); var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
        var acc = Vector<float>.Zero;
        for (var i = 0; i < va.Length; i++) acc += va[i] * vb[i];
        var sum = Vector.Sum(acc);
        for (var i = va.Length * Vector<float>.Count; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    /// <summary>The same with one-byte weights, widened on the way.</summary>
    internal static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<sbyte> b)
    {
        var va = MemoryMarshal.Cast<float, Vector<float>>(a); var vb = MemoryMarshal.Cast<sbyte, Vector<sbyte>>(b);
        Vector<float> s0 = default, s1 = default, s2 = default, s3 = default;
        for (var i = 0; i < vb.Length; i++)
        {
            Vector.Widen(vb[i], out var low, out var high);
            Vector.Widen(low, out var i0, out var i1); Vector.Widen(high, out var i2, out var i3);
            s0 += va[i * 4] * Vector.ConvertToSingle(i0); s1 += va[i * 4 + 1] * Vector.ConvertToSingle(i1);
            s2 += va[i * 4 + 2] * Vector.ConvertToSingle(i2); s3 += va[i * 4 + 3] * Vector.ConvertToSingle(i3);
        }
        var sum = Vector.Sum(s0 + s1 + s2 + s3);
        for (var i = vb.Length * Vector<sbyte>.Count; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    static void Add(float[] x, float[] y) { for (var i = 0; i < x.Length; i++) x[i] += y[i]; }

    /// <summary>Layer norm: every row to mean 0 and spread 1, then stretched and moved (first half of <paramref name="norm"/>: factors, second half: offsets).</summary>
    void Normalize(float[] x, float[] norm)
    {
        for (var at = 0; at < x.Length; at += _dim)
        {
            var row = x.AsSpan(at, _dim);
            float mean = 0, spread = 0;
            foreach (var f in row) mean += f;
            mean /= _dim;
            foreach (var f in row) spread += (f - mean) * (f - mean);
            var scale = 1 / MathF.Sqrt(spread / _dim + _eps);
            for (var d = 0; d < _dim; d++) row[d] = (row[d] - mean) * scale * norm[d] + norm[_dim + d];
        }
    }

    static void ToLengthOne(float[] v)
    {
        var length = MathF.Sqrt(Dot(v, (ReadOnlySpan<float>)v));
        if (length > 0) for (var d = 0; d < v.Length; d++) v[d] /= length;
    }

    /// <summary>x · Φ(x), with the error function after Abramowitz and Stegun 7.1.26 (exact to 1.5e-7).</summary>
    static float Gelu(float x)
    {
        var z = MathF.Abs(x) * 0.70710678f;
        var t = 1 / (1 + 0.3275911f * z);
        var erf = 1 - ((((1.061405429f * t - 1.453152027f) * t + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * MathF.Exp(-z * z);
        return 0.5f * x * (1 + (x < 0 ? -erf : erf));
    }
}
