using System.Numerics;
using Passarinho.Core.Dsp;

namespace Passarinho.Core.Separation;

/// <summary>
/// Isola o instrumental (a música) de uma gravação com voz por cima, usando o modelo
/// UVR-MDX-NET-Inst_HQ_3 (formato ONNX). Este arquivo faz toda a parte de sinal
/// (STFT, divisão em blocos, junção); a execução do modelo em si é passada como função,
/// para que o app use o ONNX Runtime e os testes possam usar outra coisa.
/// Mesmo processamento do projeto audio-separator (MIT).
/// </summary>
public sealed class MdxSeparator
{
    public const int SampleRate = 44100;
    public const int NFft = 6144;
    public const int Hop = 1024;
    public const int DimF = 3072;
    public const int DimT = 256;
    public const int Trim = NFft / 2;
    public const int ChunkSize = Hop * (DimT - 1);          // 261120
    public const int GenSize = ChunkSize - 2 * Trim;        // 254976

    /// <summary>Formato do tensor de entrada e saída do modelo: [1, 4, 3072, 256].</summary>
    public static readonly int[] TensorShape = { 1, 4, DimF, DimT };

    private readonly Func<float[], float[]> _runModel;
    private static readonly double[] PeriodicHann = Enumerable.Range(0, NFft)
        .Select(i => 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / NFft)).ToArray();

    /// <param name="runModel">Recebe o tensor [1,4,3072,256] achatado e devolve outro do mesmo tamanho.</param>
    public MdxSeparator(Func<float[], float[]> runModel) => _runModel = runModel;

    /// <summary>Sobreposição entre blocos. 0,25 é o padrão do UVR; 0 é mais rápido (bom para reconhecimento).</summary>
    public double Overlap { get; init; } = 0.25;

    /// <summary>Recebe estéreo a 44,1 kHz e devolve o instrumental estéreo do mesmo tamanho.</summary>
    public (float[] left, float[] right) Separate(float[] left, float[] right, CancellationToken ct = default)
    {
        int len = left.Length;
        double peak = Math.Max(Core.Audio.AudioTools.Peak(left), Core.Audio.AudioTools.Peak(right));
        double gain = peak > 0.9 ? 0.9 / peak : 1.0;

        int pad = GenSize + Trim - (len % GenSize);
        int total = Trim + len + pad;
        var mix = new double[2][] { new double[total], new double[total] };
        for (int i = 0; i < len; i++)
        {
            mix[0][Trim + i] = left[i] * gain;
            mix[1][Trim + i] = right[i] * gain;
        }

        var result = new double[2][] { new double[total], new double[total] };
        var divider = new double[total];
        int step = (int)((1 - Overlap) * ChunkSize);

        for (int start = 0; start < total; start += step)
        {
            ct.ThrowIfCancellationRequested();
            int end = Math.Min(start + ChunkSize, total);
            int actual = end - start;
            var part = new double[2][] { new double[ChunkSize], new double[ChunkSize] };
            for (int c = 0; c < 2; c++) Array.Copy(mix[c], start, part[c], 0, actual);

            var outWave = RunChunk(part);
            for (int k = 0; k < actual; k++)
            {
                double w = Overlap == 0 || actual == 1 ? 1.0 : 0.5 - 0.5 * Math.Cos(2 * Math.PI * k / (actual - 1)); // np.hanning
                divider[start + k] += w;
                result[0][start + k] += outWave[0][k] * w;
                result[1][start + k] += outWave[1][k] * w;
            }
        }

        var outL = new float[len];
        var outR = new float[len];
        for (int i = 0; i < len; i++)
        {
            int j = Trim + i;
            double d = divider[j] == 0 ? 1 : divider[j];
            outL[i] = (float)(result[0][j] / d);
            outR[i] = (float)(result[1][j] / d);
        }
        return (outL, outR);
    }

    /// <summary>Um bloco: STFT dos dois canais, modelo, STFT inversa.</summary>
    internal double[][] RunChunk(double[][] part)
    {
        var tensor = BuildInput(part);
        var output = _runModel(tensor);
        if (output.Length != tensor.Length) throw new InvalidOperationException("Saída do modelo com tamanho inesperado.");
        return Inverse(output);
    }

    internal static float[] BuildInput(double[][] part)
    {
        var tensor = new float[4 * DimF * DimT];
        var fft = Fft.Get(NFft);
        var frame = new Complex[NFft];
        for (int c = 0; c < 2; c++)
        {
            var padded = ReflectPad(part[c], NFft / 2);
            for (int t = 0; t < DimT; t++)
            {
                int off = t * Hop;
                for (int n = 0; n < NFft; n++) frame[n] = new Complex(padded[off + n] * PeriodicHann[n], 0);
                fft.Transform(frame, inverse: false);
                for (int f = 3; f < DimF; f++) // as 3 primeiras faixas ficam zeradas
                {
                    tensor[Index(2 * c, f, t)] = (float)frame[f].Real;
                    tensor[Index(2 * c + 1, f, t)] = (float)frame[f].Imaginary;
                }
            }
        }
        return tensor;
    }

    internal static double[][] Inverse(float[] tensor)
    {
        var fft = Fft.Get(NFft);
        var outp = new double[2][];
        var frame = new Complex[NFft];
        int full = NFft + Hop * (DimT - 1);
        for (int c = 0; c < 2; c++)
        {
            var acc = new double[full];
            var env = new double[full];
            for (int t = 0; t < DimT; t++)
            {
                Array.Clear(frame);
                for (int f = 0; f < DimF; f++)
                    frame[f] = new Complex(tensor[Index(2 * c, f, t)], tensor[Index(2 * c + 1, f, t)]);
                // espectro hermitiano para a transformada inversa real (bin 3072 = Nyquist fica zero)
                for (int f = 1; f < NFft / 2; f++) frame[NFft - f] = Complex.Conjugate(frame[f]);
                frame[0] = new Complex(frame[0].Real, 0);
                fft.Transform(frame, inverse: true);
                int off = t * Hop;
                for (int n = 0; n < NFft; n++)
                {
                    acc[off + n] += frame[n].Real * PeriodicHann[n];
                    env[off + n] += PeriodicHann[n] * PeriodicHann[n];
                }
            }
            var o = new double[ChunkSize];
            for (int i = 0; i < ChunkSize; i++)
            {
                double e = env[NFft / 2 + i];
                o[i] = e > 1e-11 ? acc[NFft / 2 + i] / e : acc[NFft / 2 + i];
            }
            outp[c] = o;
        }
        return outp;
    }

    private static int Index(int ch, int f, int t) => (ch * DimF + f) * DimT + t;

    private static double[] ReflectPad(double[] x, int p)
    {
        var y = new double[x.Length + 2 * p];
        Array.Copy(x, 0, y, p, x.Length);
        for (int i = 0; i < p; i++)
        {
            y[p - 1 - i] = x[i + 1];
            y[p + x.Length + i] = x[x.Length - 2 - i];
        }
        return y;
    }
}
