using System;
using System.Numerics;
using Passarinho.Core.Dsp;

namespace Passarinho.App.Cena;

/// <summary>
/// Os últimos instantes do som capturado. O espectro só é calculado quando alguém desenha, então com a janela fechada não custa nada.
/// </summary>
public sealed class Ouvido
{
    private const int N = 2048;
    private readonly float[] _anel = new float[N];
    private int _pos;
    private readonly Complex[] _x = new Complex[N];
    private readonly double[] _liso = new double[N / 2];
    private static readonly double[] Janela = new double[N];
    private float _teto = 1;

    static Ouvido()
    {
        for (int i = 0; i < N; i++) Janela[i] = .42 - .5 * Math.Cos(2 * Math.PI * i / N) + .08 * Math.Cos(4 * Math.PI * i / N);
    }

    /// <summary>Chamado pela captura. Quem lê pode pegar um trecho pela metade: para desenhar, tanto faz.</summary>
    public void Ouvir(ReadOnlySpan<float> intercalado, int canais)
    {
        int p = _pos;
        for (int i = 0; i + canais <= intercalado.Length; i += canais)
        {
            float s = 0;
            for (int c = 0; c < canais; c++) s += intercalado[i + c];
            _anel[p] = s / canais;
            p = (p + 1) % N;
        }
        _pos = p;
    }

    /// <summary>O Windows não entrega nada quando ninguém toca som: sem isto, o último trecho ficaria preso na tela.</summary>
    public void Calar() => Array.Clear(_anel);

    /// <summary>64 faixas, do grave ao agudo, 0..1, na mesma curva do protótipo.</summary>
    public void Faixas(float[] o)
    {
        int p = _pos;
        for (int i = 0; i < N; i++) _x[i] = _anel[(p + i) % N] * Janela[i];
        Fft.Get(N).Transform(_x, inverse: false);
        for (int i = 0; i < N / 2; i++) _liso[i] = .5 * _liso[i] + .5 * _x[i].Magnitude / N;
        float maior = 0;
        for (int i = 0; i < 64; i++)
        {
            int de = (int)(2 * Math.Pow(380, i / 64.0)), ate = Math.Max(de + 1, (int)(2 * Math.Pow(380, (i + 1) / 64.0)));
            double s = 0;
            for (int k = de; k < ate && k < N / 2; k++) s = Math.Max(s, _liso[k]);
            double db = Math.Clamp((20 * Math.Log10(s + 1e-12) + 100) / 70, 0, 1);
            o[i] = (float)(Math.Pow(db, 1.7) * (.85 + i / 120.0));
            maior = Math.Max(maior, o[i]);
        }
        // música baixinha também mexe a cena: o teto acompanha o volume, subindo na hora e descendo devagar
        _teto = maior > _teto ? maior : _teto + (maior - _teto) * .008f;
        float ganho = .95f / Math.Clamp(_teto, .4f, .95f);
        for (int i = 0; i < 64; i++) o[i] = Math.Min(1, o[i] * ganho);
    }
}

/// <summary>O som que move a cena: o espectro da captura ou, no resultado (quando a escuta já parou), uma levada simulada e baixinha.</summary>
public sealed class Som
{
    public readonly float[] B = new float[64];
    public float Grave, Medio, Agudo, Batida;
    public double T;
    public Ouvido? Real;
    private readonly float[] _alvo = new float[64];

    /// <summary>Avança dt segundos. ganho: 0 calado, 1 cheio.</summary>
    public void Passo(double dt, double ganho)
    {
        T += dt;
        if (Real != null && ganho > .02) Real.Faixas(_alvo); else Levada(T, _alvo);
        double g = 0, m = 0, a = 0;
        for (int i = 0; i < 64; i++)
        {
            double v = _alvo[i] * ganho;
            // sobe na hora e cai com peso, como agulha de VU
            B[i] += (float)((v - B[i]) * (1 - Math.Exp(-dt * (v > B[i] ? 34 : 7 + i * .09))));
            if (i < 9) g += B[i] / 9; else if (i < 36) m += B[i] / 27; else a += B[i] / 28;
        }
        double pico = Math.Max(0, g - Grave) * 9;
        Batida = (float)Math.Max(Batida * Math.Exp(-dt * 6), Math.Min(1, pico));
        Grave = (float)g; Medio = (float)m; Agudo = (float)a;
    }

    private static readonly int[][] Acordes = { new[] { 13, 18, 22, 29 }, new[] { 12, 17, 24, 28 }, new[] { 15, 19, 22, 31 }, new[] { 11, 16, 23, 27 } };
    private static readonly int[] Notas = { 4, 4, 6, 3 }, Passos = { 0, 0, 2, 3 }, Bumbo = { 0, 7, 10 }, Caixa = { 4, 12 }, Chimbal = { 0, 2, 4, 6, 8, 10, 12, 14 }, Baixo = { 0, 3, 6, 8, 11, 14 };

    /// <summary>Bateria, baixo e acordes de faz de conta. Não é som: só o movimento de um.</summary>
    private static void Levada(double t, float[] o)
    {
        const double seg = 60 / 96.0 / 4;
        double pos = t / seg;
        int passo = (int)pos, n = passo % 16, comp = passo / 16;
        double Desde(int[] lista) { double d = 99; foreach (int s in lista) d = Math.Min(d, ((pos - s) % 16 + 16) % 16); return d * seg; }
        static double G(double i, double c, double l) => Math.Exp(-(i - c) * (i - c) / l);
        double cheio = comp % 8 == 7 ? .45 : 1;
        double bumbo = Math.Exp(-Desde(Bumbo) * 9) * cheio, caixa = Math.Exp(-Desde(Caixa) * 11) * cheio;
        double chimbal = Math.Exp(-Desde(Chimbal) * 26) * (n % 4 == 2 ? 1 : .6), baixo = Math.Exp(-Desde(Baixo) * 3.2);
        double nota = Notas[comp % 4] + Passos[n / 4], varre = 20 + 16 * Math.Sin(t * .42);
        var acorde = Acordes[comp % 4];
        for (int i = 0; i < 64; i++)
        {
            double v = bumbo * G(i, 1.5, 9) * .98 + baixo * G(i, nota, 5) * .74 + baixo * G(i, nota * 2 + 2, 6) * .3;
            v += caixa * (G(i, 17, 60) * .34 + G(i, 42, 260) * .42);
            double ac = 0;
            foreach (int c in acorde) ac += G(i, c, 1.6) * .5 + G(i, c * 1.7, 2.2) * .3;
            v += ac * (.62 + .38 * Math.Sin(t * 2.4 + i * .2)) * (.35 + .65 * (.5 + .5 * Math.Cos((i - varre) * .5)));
            v += chimbal * G(i, 53, 90) * .5;
            v += .05 + .05 * Math.Sin(i * 1.7 + t * 3.3) * Math.Sin(i * .6 - t * 2.1);
            o[i] = (float)Math.Clamp(v * 1.15, 0, 1);
        }
    }
}
