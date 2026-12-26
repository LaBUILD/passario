using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Passarinho.App.Services;

namespace Passarinho.App;

/// <summary>Os três temas do app. Waves é o padrão.</summary>
public static class ThemeService
{
    public static readonly string[] Names = { "Waves", "Horizon", "Minimum" };
    public const string CorPadrao = "F5A623";

    public static string Current { get; private set; } = "Waves";
    public static bool IsWaves => Current == "Waves";
    public static bool IsHorizon => Current == "Horizon";
    public static bool IsMinimum => Current == "Minimum";

    public static string Normalize(string? name) => Names.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? "Waves";

    /// <summary>
    /// Troca as cores, fontes e cantos. As telas abertas guardam os valores antigos,
    /// então quem chama recria as janelas depois (App.ApplyThemeLive).
    /// </summary>
    public static void Apply(string? name)
    {
        Current = Normalize(name);
        var merged = Application.Current.Resources.MergedDictionaries;
        merged.Clear();
        // o tema primeiro: os estilos (Theme.xaml) procuram as cores dele
        merged.Add(Proprios());
        merged.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/{Current}.xaml", UriKind.Absolute) });
        merged.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml", UriKind.Absolute) });
    }

    private static FontFamily Fonte(string nomes) => new(new Uri("pack://application:,,,/"), nomes);

    /// <summary>O que o XAML não sabe dizer: fontes que vêm no app com reserva do Windows, e os degradês em volta do Waves.</summary>
    private static ResourceDictionary Proprios()
    {
        const string segoe = "Segoe UI Variable Display, Segoe UI";
        var d = new ResourceDictionary();
        var corpo = Fonte(Current switch { "Horizon" => "Segoe UI Variable Text, Segoe UI", "Minimum" => "./Assets/Fonts/#Inter, Segoe UI", _ => "./Assets/Fonts/#PassarIO Waves, " + segoe });
        d["BodyFont"] = corpo;
        // Horizon: "TituloFont" é a letra de cartaz; as outras seções usam a do corpo
        d["TituloFont"] = Current switch { "Horizon" => Fonte("./Assets/Fonts/#PassarIO Horizon, " + segoe), "Minimum" => Fonte("./Assets/Fonts/#Inter Display, ./Assets/Fonts/#Inter, Segoe UI"), _ => corpo };
        d["DisplayFont"] = d["TituloFont"];
        if (IsWaves)
        {
            (double, Color) P(double em, string c) => (em, Tinta.Css(c));
            d["Metal"] = d["FonteAro"] = d["MetalApagado"] = Tinta.Volta(96, 200, new[] { P(0, "#1d2833"), P(.11, "#93a3b1"), P(.25, "#3c4a57"), P(.44, "#18222c"), P(.62, "#74848f"), P(.78, "#222e39"), P(1, "#1d2833") });
            d["MetalClaro"] = Tinta.Volta(64, 200, new[] { P(0, "#6f7e8c"), P(.11, "#d3dce4"), P(.28, "#8593a1"), P(.46, "#6f7e8c"), P(.62, "#b9c5cf"), P(1, "#6f7e8c") });
            foreach (var (nome, cor) in new[] { ("Laminas", "#4a5a69"), ("LaminasAcesas", "#f6b23e") })
                d[nome] = Tinta.Volta(224, -2.5, new[] { P(0, cor), P(.5, cor), P(.5, cor + "00"), P(1, cor + "00") }, .845, 1, 36);
        }
        return d;
    }

    // ---------- luz das cenas ----------

    /// <summary>A luz da casa de cada tema: principal, segunda e terceira cor.</summary>
    public static Color[] Luz => Current switch
    {
        "Horizon" => new[] { Tinta.Css("#ffbf78"), Tinta.Css("#4653a0"), Tinta.Css("#e2695f") },
        "Minimum" => new[] { CorMinimum, Tinta.Css("#56565a"), CorMinimum },
        _ => new[] { Tinta.Css("#f6b23e"), Tinta.Css("#2f5872"), Tinta.Css("#b8701f") },
    };
    private static Color CorMinimum => Acender(LerCor(AppServices.Settings?.MinimumColor ?? "") ?? CorPadrao);

    /// <summary>Como cada tema chama o núcleo.</summary>
    public static string Alvo => Current switch { "Horizon" => T("sol"), "Minimum" => T("botão"), _ => T("núcleo") };

    // ---------- cor livre do Minimum ----------

    /// <summary>Aceita RRGGBB com ou sem #, e a forma curta (F90). Devolve null se não for uma cor.</summary>
    public static string? LerCor(string v)
    {
        v = v.Trim().TrimStart('#');
        if (!v.All(Uri.IsHexDigit)) return null;
        return v.Length switch { 6 => v.ToUpperInvariant(), 3 => string.Concat(v.Select(c => $"{c}{c}")).ToUpperInvariant(), _ => null };
    }

    /// <summary>A luz da cor escolhida: as quase pretas sobem até dar para ver a linha.</summary>
    public static Color Acender(string h)
    {
        int n = int.Parse(h, NumberStyles.HexNumber), r = n >> 16, g = n >> 8 & 255, b = n & 255, m = Math.Max(r, Math.Max(g, b));
        byte S(int x) => (byte)Math.Round(m >= 150 ? x : m > 0 ? x * 150.0 / m : 150);
        return Color.FromRgb(S(r), S(g), S(b));
    }

    public static Color DeHsv(double m, double s, double v)
    {
        byte F(double n) { double k = (n + m / 60) % 6; return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(k, Math.Min(4 - k, 1))))); }
        return Color.FromRgb(F(5), F(3), F(1));
    }

    /// <summary>Cinza não tem matiz, e preto não tem saturação: aí valem os que já estavam no painel.</summary>
    public static (double M, double S, double V) ParaHsv(Color c, double matizAtual = 0, double saturacaoAtual = 1)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, v = Math.Max(r, Math.Max(g, b)), d = v - Math.Min(r, Math.Min(g, b));
        double m = d == 0 ? matizAtual : v == r ? (g - b) / d * 60 : v == g ? 120 + (b - r) / d * 60 : 240 + (r - g) / d * 60;
        return ((m + 360) % 360, v > 0 ? d / v : saturacaoAtual, v);
    }
}
