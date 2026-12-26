using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Passarinho.App.Services;

namespace Passarinho.App;

/// <summary>Uma capa pronta para a cena: os pixels (BGRA) e as três cores tiradas dela.</summary>
public sealed record Capa((byte[] Px, int W, int H) Imagem, Color[] Luz);

/// <summary>Baixa as capas grandes e descobre as cores delas. Guarda só as últimas.</summary>
public static class Capas
{
    private static readonly List<(string Url, Task<Capa?> Capa)> Recentes = new();

    public static Task<Capa?> Pegar(string? url)
    {
        if (string.IsNullOrEmpty(url)) return Task.FromResult<Capa?>(null);
        var ja = Recentes.FirstOrDefault(x => x.Url == url && !(x.Capa.IsCompletedSuccessfully && x.Capa.Result == null));
        if (ja.Capa != null) return ja.Capa;
        var t = Baixar(url);
        Recentes.RemoveAll(x => x.Url == url);
        Recentes.Add((url, t));
        if (Recentes.Count > 4) Recentes.RemoveAt(0);
        return t;
    }

    private static async Task<Capa?> Baixar(string url)
    {
        try
        {
            var uri = new Uri(url);
            var dados = uri.IsFile ? await File.ReadAllBytesAsync(uri.LocalPath) : await AppServices.Http.GetByteArrayAsync(uri);
            return await Task.Run(() => Abrir(dados));
        }
        catch
        {
            return null; // sem internet ou endereço que sumiu: a cena usa a luz do tema
        }
    }

    private static Capa Abrir(byte[] dados)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.StreamSource = new MemoryStream(dados);
        img.DecodePixelWidth = 600;
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.EndInit();
        var f = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
        int w = f.PixelWidth, h = f.PixelHeight;
        var px = new byte[w * h * 4];
        f.CopyPixels(px, w * 4, 0);
        return new((px, w, h), Paleta(px, w, h));
    }

    /// <summary>A cor mais viva da capa, clareada para virar luz; uma segunda bem diferente, mais escura; e uma terceira.</summary>
    public static Color[] Paleta(byte[] px, int w, int h)
    {
        const int N = 40, K = 7;
        var p = new double[N * N][];
        for (int i = 0; i < p.Length; i++)
        {
            int o = (h * (i / N) / N * w + w * (i % N) / N) * 4;
            p[i] = new double[] { px[o + 2], px[o + 1], px[o] };
        }
        // agrupa as cores parecidas (k-means), partindo de tons espalhados do escuro ao claro
        var ordem = p.OrderBy(c => c[0] * .3 + c[1] * .6 + c[2] * .1).ToArray();
        var centro = Enumerable.Range(0, K).Select(k => (double[])ordem[(int)((k + .5) / K * ordem.Length)].Clone()).ToArray();
        var conta = new int[K];
        static double Dist(double[] a, double[] b) => Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
        for (int volta = 0; volta < 10; volta++)
        {
            var soma = Enumerable.Range(0, K).Select(_ => new double[3]).ToArray();
            Array.Clear(conta);
            foreach (var c in p)
            {
                int m = 0;
                for (int k = 1; k < K; k++) if (Dist(c, centro[k]) < Dist(c, centro[m])) m = k;
                conta[m]++;
                for (int j = 0; j < 3; j++) soma[m][j] += c[j];
            }
            for (int k = 0; k < K; k++) if (conta[k] > 0) centro[k] = soma[k].Select(v => v / conta[k]).ToArray();
        }
        static double V(double[] c) => c.Max() / 255;
        static double Sat(double[] c) => c.Max() < 1 ? 0 : (c.Max() - c.Min()) / c.Max();
        var vivos = Enumerable.Range(0, K).Where(k => conta[k] > 0).ToList();
        int a = vivos.MaxBy(k => Math.Pow(conta[k], .45) * (.12 + Sat(centro[k]) * V(centro[k])) * (.25 + V(centro[k])));
        var resto = vivos.Where(k => k != a).DefaultIfEmpty(a).ToList();
        int b = resto.MaxBy(k => Dist(centro[k], centro[a]) * Math.Pow(conta[k], .25) * (.3 + Sat(centro[k])) * (.15 + V(centro[k])));
        var fim = resto.Where(k => k != b).DefaultIfEmpty(b).ToList();
        int d = fim.MaxBy(k => Math.Min(Dist(centro[k], centro[a]), Dist(centro[k], centro[b])) * (.3 + Sat(centro[k])) * (.2 + V(centro[k])));
        static Color Luz(double[] c, double min, double max)
        {
            double v = Math.Max(V(c), .02), f = Math.Clamp(v, min, max) / v;
            return Color.FromRgb((byte)Math.Min(255, c[0] * f), (byte)Math.Min(255, c[1] * f), (byte)Math.Min(255, c[2] * f));
        }
        return new[] { Luz(centro[a], .92, 1), Luz(centro[b], .5, .72), Luz(centro[d], .66, .86) };
    }
}
