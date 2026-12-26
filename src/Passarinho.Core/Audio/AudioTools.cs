namespace Passarinho.Core.Audio;

/// <summary>Conversões de áudio: mistura de canais, troca de taxa de amostragem e WAV.</summary>
public static class AudioTools
{
    /// <summary>Separa áudio intercalado em canais. Mais de 2 canais vira estéreo (esquerdo/direito).</summary>
    public static (float[] left, float[] right) ToStereo(ReadOnlySpan<float> interleaved, int channels)
    {
        int frames = interleaved.Length / channels;
        var l = new float[frames];
        var r = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            l[i] = interleaved[i * channels];
            r[i] = channels > 1 ? interleaved[i * channels + 1] : l[i];
        }
        return (l, r);
    }

    public static float[] ToMono(ReadOnlySpan<float> interleaved, int channels)
    {
        int frames = interleaved.Length / channels;
        var m = new float[frames];
        for (int i = 0; i < frames; i++)
        {
            float s = 0;
            for (int c = 0; c < channels; c++) s += interleaved[i * channels + c];
            m[i] = s / channels;
        }
        return m;
    }

    /// <summary>Troca a taxa de amostragem com filtro sinc (janela de Blackman). Boa qualidade e rápido o suficiente para trechos curtos.</summary>
    public static float[] Resample(float[] input, int fromRate, int toRate)
    {
        if (fromRate == toRate) return (float[])input.Clone();
        double ratio = (double)toRate / fromRate;
        int outLen = (int)Math.Floor(input.Length * ratio);
        var output = new float[outLen];
        double cutoff = Math.Min(1.0, ratio) * 0.95; // relativo à Nyquist da entrada
        const int halfTaps = 24;
        double scale = Math.Min(1.0, ratio);
        int support = (int)Math.Ceiling(halfTaps / scale);

        for (int i = 0; i < outLen; i++)
        {
            double center = i / ratio;
            int c0 = (int)Math.Floor(center);
            double acc = 0, wsum = 0;
            for (int j = c0 - support + 1; j <= c0 + support; j++)
            {
                if (j < 0 || j >= input.Length) continue;
                double x = (j - center) * cutoff;
                double sinc = Math.Abs(x) < 1e-9 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
                double t = (j - center) / (support + 1);
                double win = Math.Abs(t) >= 1 ? 0 : 0.42 + 0.5 * Math.Cos(Math.PI * t) + 0.08 * Math.Cos(2 * Math.PI * t);
                double w = sinc * win;
                acc += input[j] * w;
                wsum += w;
            }
            output[i] = wsum != 0 ? (float)(acc / wsum) : 0f;
        }
        return output;
    }

    public static float Peak(ReadOnlySpan<float> data)
    {
        float p = 0;
        foreach (var v in data) p = Math.Max(p, Math.Abs(v));
        return p;
    }

    public static float Rms(ReadOnlySpan<float> data)
    {
        if (data.Length == 0) return 0;
        double s = 0;
        foreach (var v in data) s += v * v;
        return (float)Math.Sqrt(s / data.Length);
    }
}

public static class Wav
{
    /// <summary>WAV PCM 16 bits a partir de amostras intercaladas.</summary>
    public static byte[] Encode16(ReadOnlySpan<float> interleaved, int sampleRate, int channels)
    {
        using var ms = new MemoryStream(44 + interleaved.Length * 2);
        using var w = new BinaryWriter(ms);
        int dataLen = interleaved.Length * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataLen); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)channels);
        w.Write(sampleRate); w.Write(sampleRate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataLen);
        foreach (var f in interleaved)
            w.Write((short)Math.Clamp(MathF.Round(f * 32767f), short.MinValue, short.MaxValue));
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Lê WAV PCM 16 bits ou float 32 bits. Usado nos testes.</summary>
    public static (float[] data, int sampleRate, int channels) Read(byte[] bytes)
    {
        using var r = new BinaryReader(new MemoryStream(bytes));
        r.ReadBytes(12);
        int sr = 0, ch = 0, bits = 0, fmt = 0;
        while (r.BaseStream.Position < r.BaseStream.Length - 8)
        {
            var id = new string(r.ReadChars(4));
            int len = r.ReadInt32();
            if (id == "fmt ")
            {
                fmt = r.ReadInt16(); ch = r.ReadInt16(); sr = r.ReadInt32(); r.ReadInt32(); r.ReadInt16(); bits = r.ReadInt16();
                r.ReadBytes(len - 16);
            }
            else if (id == "data")
            {
                int n = len / (bits / 8);
                var d = new float[n];
                for (int i = 0; i < n; i++)
                    d[i] = bits == 16 ? r.ReadInt16() / 32768f : (fmt == 3 ? r.ReadSingle() : r.ReadInt32() / 2147483648f);
                return (d, sr, ch);
            }
            else r.ReadBytes(len + (len & 1));
        }
        throw new InvalidDataException("WAV sem dados");
    }
}

/// <summary>Guarda os últimos N segundos de áudio que chegam da captura. Seguro entre threads.</summary>
public sealed class AudioRingBuffer
{
    private readonly object _lock = new();
    private float[] _buffer;
    private int _write;
    private long _total;

    public int SampleRate { get; }
    public int Channels { get; }

    public AudioRingBuffer(int sampleRate, int channels, double seconds)
    {
        SampleRate = sampleRate;
        Channels = channels;
        _buffer = new float[(int)(sampleRate * seconds) * channels];
    }

    public void Write(ReadOnlySpan<float> interleaved)
    {
        lock (_lock)
        {
            foreach (var v in interleaved)
            {
                _buffer[_write] = v;
                _write = (_write + 1) % _buffer.Length;
            }
            _total += interleaved.Length;
        }
    }

    /// <summary>Segundos de áudio recebidos desde o início.</summary>
    public double SecondsReceived
    {
        get { lock (_lock) return (double)_total / Channels / SampleRate; }
    }

    /// <summary>Cópia dos últimos <paramref name="seconds"/> (ou menos, se ainda não chegou tanto).</summary>
    public float[] Snapshot(double seconds)
    {
        lock (_lock)
        {
            long available = Math.Min(_total, _buffer.Length);
            long wanted = Math.Min(available, (long)(seconds * SampleRate) * Channels);
            wanted -= wanted % Channels;
            var result = new float[wanted];
            long start = (_write - wanted + _buffer.Length) % _buffer.Length;
            for (long i = 0; i < wanted; i++) result[i] = _buffer[(start + i) % _buffer.Length];
            return result;
        }
    }
}
