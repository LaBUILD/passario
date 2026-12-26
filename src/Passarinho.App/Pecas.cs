using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Passarinho.App;

/// <summary>Sombras escritas como no protótipo (box-shadow do CSS): "inset 0 1px 0 #ffffff2b, 0 3px 6px -1px #000000a6".</summary>
[TypeConverter(typeof(SombrasConverter))]
public sealed class Sombras
{
    public readonly record struct Sombra(bool Dentro, double X, double Y, double Borrao, double Cresce, Color Cor);
    public IReadOnlyList<Sombra> Itens { get; }

    public Sombras(string css)
    {
        var lista = new List<Sombra>();
        foreach (var parte in css.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var n = Regex.Matches(Regex.Replace(parte, "#[0-9a-fA-F]+", ""), @"-?\d*\.?\d+").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
            lista.Add(new(parte.Contains("inset"), n[0], n[1], n.Length > 2 ? n[2] : 0, n.Length > 3 ? n[3] : 0, Tinta.Css(Regex.Match(parte, "#[0-9a-fA-F]+").Value)));
        }
        Itens = lista;
    }
}

public sealed class SombrasConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? c, Type t) => t == typeof(string);
    public override object ConvertFrom(ITypeDescriptorContext? c, CultureInfo? k, object v) => new Sombras((string)v);
}

/// <summary>Cores e pincéis.</summary>
public static class Tinta
{
    /// <summary>Cor no formato do CSS: #rrggbb ou #rrggbbaa (o WPF põe a transparência na frente).</summary>
    public static Color Css(string h)
    {
        byte B(int i) => Convert.ToByte(h.Substring(i, 2), 16);
        return Color.FromArgb(h.Length > 7 ? B(7) : (byte)255, B(1), B(3), B(5));
    }

    public static SolidColorBrush Lisa(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static SolidColorBrush Lisa(string css) => Lisa(Css(css));
    public static Color Com(Color c, double alfa) => Color.FromArgb((byte)Math.Round(Math.Clamp(alfa, 0, 1) * 255), c.R, c.G, c.B);
    public static Color Mistura(Color a, Color b, double t) =>
        Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static LinearGradientBrush Degrade(double x1, double y1, double x2, double y2, params (double Em, string Cor)[] p)
    {
        var b = new LinearGradientBrush(new GradientStopCollection(p.Select(s => new GradientStop(Css(s.Cor), s.Em))), new Point(x1, y1), new Point(x2, y2));
        b.Freeze();
        return b;
    }

    /// <summary>Uma cor com a transparência variando nas duas direções (x e y de 0 a 1), que nenhum degradê do WPF faz.</summary>
    public static ImageBrush Campo(Color c, Func<double, double, double> alfa)
    {
        const int N = 96;
        var px = new byte[N * N * 4];
        for (int i = 0; i < N * N; i++)
        {
            double a = Math.Clamp(alfa((i % N + .5) / N, (i / N + .5) / N), 0, 1);
            px[i * 4] = (byte)(c.B * a); px[i * 4 + 1] = (byte)(c.G * a); px[i * 4 + 2] = (byte)(c.R * a); px[i * 4 + 3] = (byte)(255 * a);
        }
        var b = new ImageBrush(BitmapSource.Create(N, N, 96, 96, PixelFormats.Pbgra32, null, px, N * 4)) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.Linear);
        b.Freeze();
        return b;
    }

    /// <summary>O degradê em volta (conic-gradient), que o WPF não tem: vira uma imagem. dentro/fora são raios de 0 a 1.</summary>
    public static ImageBrush Volta(int lado, double de, (double Em, Color Cor)[] p, double dentro = 0, double fora = 1, int repete = 1)
    {
        const int N = 3;
        var px = new byte[lado * lado * 4];
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                for (int k = 0; k < N * N; k++)
                {
                    double dx = (x + (k % N + .5) / N) / lado * 2 - 1, dy = (y + (k / N + .5) / N) / lado * 2 - 1, raio = Math.Sqrt(dx * dx + dy * dy);
                    if (raio < dentro || raio > fora) continue;
                    double t = ((Math.Atan2(dx, -dy) * 180 / Math.PI - de) % 360 + 360) % 360 / 360 * repete % 1;
                    int i = 1;
                    while (i < p.Length - 1 && p[i].Em < t) i++;
                    double vao = p[i].Em - p[i - 1].Em;
                    var c = Mistura(p[i - 1].Cor, p[i].Cor, vao <= 0 ? 1 : Math.Clamp((t - p[i - 1].Em) / vao, 0, 1));
                    double w = c.A / 255.0;
                    r += c.R * w; g += c.G * w; b += c.B * w; a += w;
                }
                int o = (y * lado + x) * 4;
                double f = 1.0 / (N * N);
                px[o] = (byte)(b * f); px[o + 1] = (byte)(g * f); px[o + 2] = (byte)(r * f); px[o + 3] = (byte)(a * f * 255);
            }
        var img = new ImageBrush(BitmapSource.Create(lado, lado, 96, 96, PixelFormats.Pbgra32, null, px, lado * 4)) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        img.Freeze();
        return img;
    }
}

/// <summary>Um Border com as sombras do CSS: para fora (relevo) e para dentro (cavidade).</summary>
public class Peca : Border
{
    public static readonly DependencyProperty SombraProperty = DependencyProperty.Register(nameof(Sombra), typeof(Sombras), typeof(Peca),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Sombras? Sombra { get => (Sombras?)GetValue(SombraProperty); set => SetValue(SombraProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = RenderSize.Width, h = RenderSize.Height, raio = Math.Min(CornerRadius.TopLeft, Math.Min(w, h) / 2);
        if (Sombra != null && w > 0 && h > 0)
            foreach (var s in Sombra.Itens.Reverse()) if (!s.Dentro) Fora(dc, s, w, h, raio);
        base.OnRender(dc);
        if (Sombra != null && w > 0 && h > 0)
            foreach (var s in Sombra.Itens.Reverse()) if (s.Dentro) Dentro(dc, s, w, h, raio);
    }

    private static RectangleGeometry Forma(double w, double h, double raio, double x, double y, double d)
    {
        double r = raio <= 0 ? 0 : Math.Max(0, raio + d);
        return new(new Rect(x - d, y - d, Math.Max(0, w + 2 * d), Math.Max(0, h + 2 * d)), r, r);
    }

    /// <summary>O borrão em camadas: quanto cobrir (0..1) a cada distância da borda.</summary>
    private static IEnumerable<(double D, double Alfa)> Camadas(double b, double alfa, int max)
    {
        int n = (int)Math.Clamp(b, 3, max);
        double ja = 0;
        for (int i = 0; i < n; i++)
        {
            double z = 1 - (i + .5) * 2 / n, quer = alfa / (1 + Math.Exp(3.4 * z)), a = (quer - ja) / (1 - ja);
            ja = quer;
            yield return (z * b, a);
        }
    }

    private static void Fora(DrawingContext dc, Sombras.Sombra s, double w, double h, double raio)
    {
        if (s.Borrao == 0)
        {
            var g = Geometry.Combine(Forma(w, h, raio, s.X, s.Y, s.Cresce), Forma(w, h, raio, 0, 0, 0), GeometryCombineMode.Exclude, null, .02, ToleranceType.Absolute);
            dc.DrawGeometry(Tinta.Lisa(s.Cor), null, g);
            return;
        }
        foreach (var (d, a) in Camadas(s.Borrao, s.Cor.A / 255.0, 16))
        {
            var f = Forma(w, h, raio, s.X, s.Y, s.Cresce + d);
            dc.DrawRoundedRectangle(Tinta.Lisa(Tinta.Com(s.Cor, a)), null, f.Rect, Math.Max(f.RadiusX, d), Math.Max(f.RadiusY, d));
        }
    }

    private static void Dentro(DrawingContext dc, Sombras.Sombra s, double w, double h, double raio)
    {
        var tudo = Forma(w, h, raio, 0, 0, 0);
        void Anel(double d, double a) => dc.DrawGeometry(Tinta.Lisa(Tinta.Com(s.Cor, a)), null,
            Geometry.Combine(tudo, Forma(w, h, raio, s.X, s.Y, d), GeometryCombineMode.Exclude, null, .02, ToleranceType.Absolute));
        if (s.Borrao == 0) { Anel(-s.Cresce, s.Cor.A / 255.0); return; }
        foreach (var (d, a) in Camadas(s.Borrao, s.Cor.A / 255.0, 8)) Anel(-s.Cresce - d, a);
    }
}

/// <summary>O detalhe do botão principal. Waves: as lâminas do núcleo gravadas nas pontas. Horizon: o reflexo do sol na água.</summary>
public sealed class Enfeite : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        // até onde as lâminas chegam vem no Tag do botão: na mini janela ele é pequeno
        double w = ActualWidth, h = ActualHeight, faixa = double.TryParse(Tag as string, out var f) ? f : 72;
        if (ThemeService.IsWaves)
        {
            Color escura = Tinta.Css("#7a4a0a70"), clara = Tinta.Css("#fff1cc80");
            for (double x = 5; x + 2 < w; x += 7)
            {
                double borda = Math.Min(x, w - x - 2), a = 1 - borda / faixa;
                if (a <= 0) continue;
                // nas curvas da ponta a lâmina é mais curta
                double y = borda >= 13 ? 0 : 13 - Math.Sqrt(169 - (13 - borda) * (13 - borda));
                dc.DrawRectangle(Tinta.Lisa(Tinta.Com(escura, escura.A / 255.0 * a)), null, new Rect(x, y, 1, h - 2 * y));
                dc.DrawRectangle(Tinta.Lisa(Tinta.Com(clara, clara.A / 255.0 * a)), null, new Rect(x + 1, y, 1, h - 2 * y));
            }
        }
        else if (ThemeService.IsHorizon)
        {
            var luz = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new(w / 2, h), GradientOrigin = new(w / 2, h), RadiusX = w * .58, RadiusY = h * .78 };
            luz.GradientStops.Add(new(Tinta.Css("#fff6df"), .1));
            luz.GradientStops.Add(new(Tinta.Css("#fff6df00"), 1));
            luz.Freeze();
            for (double y = h - 1; y > 0; y -= 4) dc.DrawRectangle(luz, null, new Rect(12, y, Math.Max(0, w - 24), 1));
        }
    }
}

/// <summary>
/// Texto desenhado com o que o TextBlock não tem: espaço entre letras, linhas equilibradas e algarismos em casas fixas.
/// </summary>
public sealed class Letra : FrameworkElement
{
    private string _texto = "";
    private double _tamanho = 16;
    /// <summary>O tamanho usado no desenho: o pedido, ou menor se uma palavra não couber.</summary>
    private double _corpo = 16;
    private readonly List<(string T, double L)> _linhas = new();

    public string Texto { get => _texto; set { if (_texto == value) return; _texto = value; AutomationProperties.SetName(this, value); InvalidateMeasure(); InvalidateVisual(); } }
    public double Tamanho { get => _tamanho; set { if (_tamanho == value) return; _tamanho = value; InvalidateMeasure(); InvalidateVisual(); } }
    public FontFamily Familia { get; set; } = SystemFonts.MessageFontFamily;
    public FontWeight Peso { get; set; } = FontWeights.Normal;
    public FontStretch Largura { get; set; } = FontStretches.Normal;
    public Brush Cor { get; set; } = Brushes.White;
    /// <summary>Espaço entre letras, em relação ao tamanho (letter-spacing).</summary>
    public double Espaco { get; set; }
    public double Entrelinha { get; set; } = 1.45;
    public bool Equilibra { get; set; } = true;
    /// <summary>Relógio: cada algarismo na sua casa, para os números não tremerem.</summary>
    public bool Casas { get; set; }
    private TextAlignment _alinha = TextAlignment.Left;
    public TextAlignment Alinha { get => _alinha; set { if (_alinha == value) return; _alinha = value; InvalidateVisual(); } }

    private FormattedText Ft(string s) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Familia, FontStyles.Normal, Peso, Largura), _corpo, Cor, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    private double Mede(string s) => Ft(s).WidthIncludingTrailingWhitespace;

    // letras que se ligam umas às outras (árabe, hindi, tailandês…) não podem ser separadas
    private bool Separa(string s) => Espaco != 0 && !s.Any(c => c >= 0x0590 && c <= 0x109F);
    private static string[] Partes(string s) { var e = StringInfo.GetTextElementEnumerator(s); var l = new List<string>(); while (e.MoveNext()) l.Add((string)e.Current); return l.ToArray(); }
    private double Casa(string c) => _corpo * (c == ":" ? .3 : .66);

    private double Comprimento(string s) =>
        Casas ? Partes(s).Sum(Casa) : Mede(s) + (Separa(s) ? (Partes(s).Length - 1) * Espaco * _corpo : 0);

    private List<(string, double)> Quebra(double max)
    {
        var linhas = new List<(string, double)>();
        string atual = "";
        foreach (var p in Texto.Split(' '))
        {
            var palavra = p;
            var junto = atual.Length == 0 ? palavra : atual + " " + palavra;
            if (Comprimento(junto) <= max + .5) { atual = junto; continue; }
            if (atual.Length > 0) linhas.Add((atual, Comprimento(atual)));
            // palavra maior que a linha: corta onde der
            while (Comprimento(palavra) > max + .5 && palavra.Length > 1)
            {
                var e = Partes(palavra); int n = e.Length - 1;
                while (n > 1 && Comprimento(string.Concat(e.Take(n))) > max) n--;
                if (n < 1) break;
                var pedaco = string.Concat(e.Take(n));
                linhas.Add((pedaco, Comprimento(pedaco)));
                palavra = string.Concat(e.Skip(n));
            }
            atual = palavra;
        }
        linhas.Add((atual, Comprimento(atual)));
        return linhas;
    }

    protected override Size MeasureOverride(Size s)
    {
        _linhas.Clear();
        if (_texto.Length == 0) return new(0, 0);
        double max = double.IsInfinity(s.Width) ? 1e6 : Math.Max(20, s.Width);
        // a maior palavra não cabe na linha: a letra diminui (até 60 %) em vez de partir a palavra
        _corpo = Tamanho;
        double maior = Texto.Split(' ').Max(Comprimento);
        if (maior > max) _corpo = Tamanho * Math.Max(.6, max / maior);
        var l = Quebra(max);
        if (Equilibra && l.Count is > 1 and < 6)
        {
            // nunca mais estreito que a maior palavra, senão ela seria partida
            double b = max, a = Math.Min(max, Math.Max(max / 2, Texto.Split(' ').Max(Comprimento)));
            if (Quebra(a).Count <= l.Count) b = a;
            for (int i = 0; i < 7; i++) { double m = (a + b) / 2; if (Quebra(m).Count > l.Count) a = m; else b = m; }
            l = Quebra(b);
        }
        _linhas.AddRange(l);
        return new(Math.Min(max, Math.Ceiling(_linhas.Max(x => x.L))), Math.Round(_linhas.Count * _corpo * Entrelinha));
    }

    protected override void OnRender(DrawingContext dc)
    {
        double y = 0, alt = _corpo * Entrelinha;
        foreach (var (t, l) in _linhas)
        {
            double x = Alinha == TextAlignment.Center ? (ActualWidth - l) / 2 : Alinha == TextAlignment.Right ? ActualWidth - l : 0;
            if (t.Length > 0)
            {
                var ft = Ft(t);
                double topo = y + (alt - ft.Height) / 2;
                if (Casas) foreach (var c in Partes(t)) { var f = Ft(c); dc.DrawText(f, new(x + (Casa(c) - f.WidthIncludingTrailingWhitespace) / 2, topo)); x += Casa(c); }
                else if (!Separa(t)) dc.DrawText(ft, new(x, topo));
                else
                {
                    var e = Partes(t);
                    for (int i = 0; i < e.Length; i++)
                    {
                        dc.DrawText(Ft(e[i]), new(x, topo));
                        // a largura do par menos a da próxima letra guarda o ajuste fino da fonte (kerning)
                        if (i + 1 < e.Length) x += Mede(e[i] + e[i + 1]) - Mede(e[i + 1]) + Espaco * _corpo;
                    }
                }
            }
            y += alt;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Leitor(this);
    private sealed class Leitor(Letra l) : FrameworkElementAutomationPeer(l)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetNameCore() => ((Letra)Owner).Texto;
        protected override bool IsControlElementCore() => true;
    }
}

/// <summary>Guarda o lugar do núcleo na tela: um quadrado no meio do espaço que sobra, no máximo com o lado pedido.</summary>
public sealed class Nicho : Decorator
{
    public static readonly DependencyProperty LadoProperty = DependencyProperty.Register(nameof(Lado), typeof(double), typeof(Nicho), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double Lado { get => (double)GetValue(LadoProperty); set => SetValue(LadoProperty, value); }
    /// <summary>Deslocamento a partir do meio.</summary>
    public Vector Desvio { get; set; }
    private double Cabe(Size s) => Math.Max(40, Math.Min(Lado, Math.Min(s.Width, s.Height)));

    protected override Size MeasureOverride(Size s)
    {
        double n = Cabe(s);
        Child?.Measure(new(n, n));
        return new(double.IsInfinity(s.Width) ? n : 0, double.IsInfinity(s.Height) ? n : 0);
    }

    protected override Size ArrangeOverride(Size s)
    {
        double n = Cabe(s);
        Child?.Arrange(new((s.Width - n) / 2 + Desvio.X, (s.Height - n) / 2 + Desvio.Y, n, n));
        return s;
    }
}

/// <summary>Movimentos curtos da interface. Com as animações do Windows desligadas, tudo vai direto para o fim.</summary>
public static class Anim
{
    public static bool Ligadas { get; set; } = SystemParameters.ClientAreaAnimation;
    public static readonly IEasingFunction Sai = Congela(new PowerEase { EasingMode = EasingMode.EaseOut, Power = 3.4 });
    private static IEasingFunction Congela(EasingFunctionBase e) { e.Freeze(); return e; }

    public static void Vai(this IAnimatable alvo, DependencyProperty p, double de, double para, double seg, double espera = 0, Action? fim = null, IEasingFunction? curva = null)
    {
        if (!Ligadas) { seg = .001; espera = 0; }
        var a = new DoubleAnimation(de, para, TimeSpan.FromSeconds(seg)) { BeginTime = TimeSpan.FromSeconds(espera), EasingFunction = curva ?? Sai };
        if (fim != null) a.Completed += (_, _) => fim();
        alvo.BeginAnimation(p, a);
    }

    /// <summary>A entrada de cada parte da tela: sobe 10 px enquanto aparece.</summary>
    public static void Chega(UIElement e, double seg = .5, double espera = .05)
    {
        if (!Ligadas) return;
        var t = new TranslateTransform(0, 10);
        e.RenderTransform = t;
        e.Opacity = 0;
        t.Vai(TranslateTransform.YProperty, 10, 0, seg, espera);
        e.Vai(UIElement.OpacityProperty, 0, 1, seg, espera, () => { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 1; e.RenderTransform = Transform.Identity; });
    }
}
