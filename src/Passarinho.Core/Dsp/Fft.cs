using System.Numerics;

namespace Passarinho.Core.Dsp;

/// <summary>
/// Transformada de Fourier para qualquer tamanho.
/// Potências de 2 usam radix-2; os outros tamanhos usam o algoritmo de Bluestein.
/// Os planos são guardados em cache por tamanho e são seguros entre threads (somente leitura).
/// </summary>
public sealed class Fft
{
    private static readonly Dictionary<int, Fft> Cache = new();
    private static readonly object CacheLock = new();

    public int Size { get; }

    // radix-2
    private readonly Complex[]? _twiddles;
    private readonly int[]? _bitReverse;

    // Bluestein
    private readonly Fft? _inner;
    private readonly Complex[]? _chirp;
    private readonly Complex[]? _chirpFft;

    public static Fft Get(int size)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(size, out var plan))
            {
                plan = new Fft(size);
                Cache[size] = plan;
            }
            return plan;
        }
    }

    private Fft(int size)
    {
        if (size < 1) throw new ArgumentOutOfRangeException(nameof(size));
        Size = size;
        if (IsPowerOfTwo(size))
        {
            _twiddles = new Complex[Math.Max(1, size / 2)];
            for (int i = 0; i < size / 2; i++)
            {
                double a = -2 * Math.PI * i / size;
                _twiddles[i] = new Complex(Math.Cos(a), Math.Sin(a));
            }
            _bitReverse = new int[size];
            int bits = (int)Math.Log2(size);
            for (int i = 0; i < size; i++)
            {
                int r = 0;
                for (int b = 0; b < bits; b++) r |= ((i >> b) & 1) << (bits - 1 - b);
                _bitReverse[i] = r;
            }
        }
        else
        {
            int m = 1;
            while (m < 2 * size - 1) m <<= 1;
            _inner = Get(m);
            _chirp = new Complex[size];
            for (int k = 0; k < size; k++)
            {
                // k^2 mod 2N evita perda de precisão com k grande
                long k2 = (long)k * k % (2L * size);
                double a = Math.PI * k2 / size;
                _chirp[k] = new Complex(Math.Cos(a), -Math.Sin(a));
            }
            var b = new Complex[m];
            b[0] = Complex.Conjugate(_chirp[0]);
            for (int k = 1; k < size; k++)
            {
                b[k] = Complex.Conjugate(_chirp[k]);
                b[m - k] = Complex.Conjugate(_chirp[k]);
            }
            _inner.Transform(b, inverse: false);
            _chirpFft = b;
        }
    }

    private static bool IsPowerOfTwo(int n) => (n & (n - 1)) == 0;

    /// <summary>Transformada no próprio vetor. A inversa já divide por N.</summary>
    public void Transform(Complex[] data, bool inverse)
    {
        if (data.Length != Size) throw new ArgumentException("Tamanho incorreto", nameof(data));
        if (inverse)
        {
            for (int i = 0; i < Size; i++) data[i] = Complex.Conjugate(data[i]);
            Forward(data);
            double inv = 1.0 / Size;
            for (int i = 0; i < Size; i++) data[i] = Complex.Conjugate(data[i]) * inv;
        }
        else
        {
            Forward(data);
        }
    }

    private void Forward(Complex[] data)
    {
        if (_twiddles != null) Radix2(data);
        else BluesteinForward(data);
    }

    private void Radix2(Complex[] data)
    {
        int n = Size;
        var rev = _bitReverse!;
        for (int i = 0; i < n; i++)
        {
            int j = rev[i];
            if (j > i) (data[i], data[j]) = (data[j], data[i]);
        }
        var tw = _twiddles!;
        for (int len = 2; len <= n; len <<= 1)
        {
            int half = len >> 1;
            int step = n / len;
            for (int start = 0; start < n; start += len)
            {
                for (int k = 0; k < half; k++)
                {
                    var t = tw[k * step] * data[start + k + half];
                    var u = data[start + k];
                    data[start + k] = u + t;
                    data[start + k + half] = u - t;
                }
            }
        }
    }

    private void BluesteinForward(Complex[] data)
    {
        int n = Size;
        int m = _inner!.Size;
        var a = new Complex[m];
        for (int k = 0; k < n; k++) a[k] = data[k] * _chirp![k];
        _inner.Transform(a, inverse: false);
        for (int i = 0; i < m; i++) a[i] *= _chirpFft![i];
        _inner.Transform(a, inverse: true);
        for (int k = 0; k < n; k++) data[k] = a[k] * _chirp![k];
    }
}
