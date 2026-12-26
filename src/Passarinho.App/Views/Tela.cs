using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Passarinho.App.Cena;
using Passarinho.Core.Recognition;

namespace Passarinho.App.Views;

/// <summary>
/// Uma tela do app. A cena fica atrás de todas e pertence à janela: a tela só reserva o lugar do núcleo e diz o humor dele.
/// As medidas são as do protótipo (Redesign-Nucleo/estilo.css), em relação ao tamanho da janela.
/// </summary>
public abstract class Tela : Grid, IDisposable
{
    protected readonly MainWindow Main;
    /// <summary>Tamanho da janela inteira e se há espaço para o histórico ao lado.</summary>
    protected double W { get; private set; }
    protected double H { get; private set; }
    protected bool Larga { get; private set; }
    /// <summary>Estreita e baixa: as telas economizam altura.</summary>
    protected bool Baixa => !Larga && H <= 730;
    protected double Margem => Larga ? Math.Clamp(W * .044, 36, 76) : 24;

    public Nicho Nucleo { get; } = new();
    public Button? BotaoNucleo { get; private set; }
    protected bool Sobre => BotaoNucleo?.IsMouseOver == true;

    protected Tela(MainWindow main) => Main = main;

    /// <summary>O que a cena mostra nesta tela.</summary>
    public virtual Humor Humor => new() { Luz = .9f, Tilt = .3f };
    /// <summary>A música que veste o núcleo com a capa e as cores dela.</summary>
    public virtual RecognitionResult? Musica => null;
    /// <summary>Para onde o Voltar leva (null: não tem Voltar).</summary>
    public virtual Action? Voltar => Main.ShowHome;
    protected abstract void Arruma();
    public virtual void Focar() { }
    /// <summary>O histórico mudou.</summary>
    public virtual void Atualizar() { }
    public virtual void Dispose() { }

    public void Arrumar(double w, double h, bool larga)
    {
        W = w; H = h; Larga = larga;
        Arruma();
    }

    /// <summary>Tudo menos o núcleo e os fundos entra subindo.</summary>
    public void Entrar() { foreach (var e in Children.OfType<FrameworkElement>()) if (e != Nucleo && e is not Fundo) Anim.Chega(e); }

    protected Button Tocavel(string nome, Action faz)
    {
        BotaoNucleo = Ui.Botao("BotaoNucleo", new Grid(), nome, () => { Main.Cena.Tocar(); faz(); });
        BotaoNucleo.ToolTip = nome;
        BotaoNucleo.IsMouseDirectlyOverChanged += (_, _) => Main.Animar();
        BotaoNucleo.MouseEnter += (_, _) => Main.Animar();
        BotaoNucleo.MouseLeave += (_, _) => Main.Animar();
        Nucleo.Child = BotaoNucleo;
        return BotaoNucleo;
    }

    protected void Linhas(params GridLength[] l) { RowDefinitions.Clear(); foreach (var x in l) RowDefinitions.Add(new() { Height = x }); }
    protected void Colunas(params GridLength[] l) { ColumnDefinitions.Clear(); foreach (var x in l) ColumnDefinitions.Add(new() { Width = x }); }
    protected static T Todo<T>(T e) where T : UIElement { SetRowSpan(e, 9); SetColumnSpan(e, 9); return e; }
}

/// <summary>Uma sombra de leitura entre a cena e o texto.</summary>
public sealed class Fundo : Border { public Fundo() => IsHitTestVisible = false; }

/// <summary>Início, escuta e fim: o núcleo ocupa o palco e o texto fica na base.</summary>
public abstract class CenaView : Tela
{
    protected readonly StackPanel Fala = new();
    protected readonly Grid Base = new();
    private readonly Fundo _sombra = new();
    protected FrameworkElement? Lateral, Recentes;

    protected CenaView(MainWindow main) : base(main)
    {
        Children.Add(Todo(_sombra));
        Children.Add(Nucleo);
        Children.Add(Base);
        Base.Children.Add(Fala);
    }

    /// <summary>Tamanho do núcleo na janela estreita e na larga, em relação à largura e à altura.</summary>
    protected virtual (double, double) Estreito => (.43, .25);
    protected virtual (double, double) NaLarga => ThemeService.IsHorizon ? (.25, .36) : ThemeService.IsMinimum ? (.22, .42) : (.27, .34);
    protected virtual double Sobe => 0;
    /// <summary>Até onde sobe a sombra do Horizon estreito: o texto precisa ler por cima do reflexo.</summary>
    protected virtual double SombraEstreita => .62;
    /// <summary>Quanto sobra para os controles na coluna da direita (Minimum largo).</summary>
    protected double LarguraBase { get; private set; }
    /// <summary>Largura dos controles: 270, ou a coluna inteira quando ela é mais estreita (Minimum em 940 px).</summary>
    protected double LarguraLateral => !Larga ? double.NaN : ThemeService.IsMinimum ? Math.Min(270, LarguraBase) : 270;
    protected virtual double VaoLateral => 48;

    protected override void Arruma()
    {
        bool minimo = ThemeService.IsMinimum, sol = ThemeService.IsHorizon;
        var (nw, nh) = Larga ? NaLarga : Baixa ? (.41, .235) : Estreito;
        Nucleo.Lado = Math.Min(W * nw, H * nh);
        Nucleo.Desvio = Larga && sol ? new(W * .15, H * Sobe) : new();
        Nucleo.Margin = new(0, 40, 0, 0);

        Base.RowDefinitions.Clear(); Base.ColumnDefinitions.Clear();
        if (Larga && !minimo && !sol)
        {
            // texto na base, controles no canto
            Base.ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
            Base.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            Fala.Na(); Fala.VerticalAlignment = VerticalAlignment.Bottom;
            if (Lateral != null) { Lateral.Na(0, 1).Em(40); Lateral.VerticalAlignment = VerticalAlignment.Bottom; }
        }
        else
        {
            for (int i = 0; i < 3; i++) Base.RowDefinitions.Add(new() { Height = GridLength.Auto });
            double vao = Larga ? sol ? 32 : VaoLateral : Baixa ? 16 : 24;
            Fala.Na(); Lateral?.Na(1).Em(0, vao);
            Recentes?.Na(2).Em(0, vao);
        }
        if (Recentes != null) Recentes.Visibility = Larga ? Visibility.Collapsed : Visibility.Visible;
        if (Lateral != null) Lateral.HorizontalAlignment = Larga ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;

        if (Larga && minimo)
        {
            // a mesma divisão em todas as telas: botão à esquerda, texto à direita
            Linhas(Ui.Estrela());
            Colunas(Ui.Estrela(1.12), new(Math.Clamp(W * .07, 40, 110)), Ui.Estrela());
            ColumnDefinitions[2].MinWidth = 290;
            LarguraBase = Math.Max(290, (W - 304 - ColumnDefinitions[1].Width.Value) / 2.12) - Margem;
            Nucleo.Na(); Nucleo.Margin = new(Margem, 40, 0, 0);
            Base.Na(0, 2); Base.VerticalAlignment = VerticalAlignment.Center; Base.Margin = new(0, 40, Margem, 24);
        }
        else
        {
            Linhas(Ui.Estrela(), GridLength.Auto);
            Colunas(Ui.Estrela());
            Nucleo.Na(); Base.Na(1);
            Base.VerticalAlignment = VerticalAlignment.Bottom;
            Base.Margin = new(Margem, 0, Margem, Larga ? Math.Clamp(H * .05, 28, 56) : Baixa ? 16 : 24);
        }
        Base.MaxWidth = Larga && sol ? 600 : double.PositiveInfinity;
        Base.HorizontalAlignment = Larga && sol ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;

        foreach (var e in Fala.Children.OfType<Letra>())
        {
            e.Alinha = Larga ? TextAlignment.Left : TextAlignment.Center;
            e.HorizontalAlignment = Larga ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        }
        Sombrear();
    }

    private void Sombrear()
    {
        _sombra.Margin = new(0); _sombra.HorizontalAlignment = HorizontalAlignment.Stretch; _sombra.VerticalAlignment = VerticalAlignment.Bottom;
        _sombra.Width = double.NaN;
        if (ThemeService.IsMinimum) { _sombra.Background = null; return; }
        if (ThemeService.IsWaves)
        {
            _sombra.Height = H * (Larga ? .46 : .62);
            _sombra.Background = Larga ? Tinta.Degrade(0, 1, 0, 0, (0, "#070e16d9"), (1, "#070e1600")) : Tinta.Degrade(0, 1, 0, 0, (.22, "#070e16f2"), (.55, "#070e16bf"), (1, "#070e1600"));
        }
        else if (!Larga)
        {
            _sombra.Height = H * SombraEstreita;
            _sombra.Background = Tinta.Degrade(0, 1, 0, 0, (.2, "#0e1428f0"), (.58, "#0e1428c4"), (.8, "#1c143173"), (1, "#2a163800"));
        }
        else
        {
            _sombra.Height = H; _sombra.HorizontalAlignment = HorizontalAlignment.Left; _sombra.Width = Math.Max(1, (W - 304) * .62);
            _sombra.Background = SombraNaAgua;
        }
    }

    /// <summary>Escura à esquerda e embaixo, sumindo para o sol e para o céu.</summary>
    private static readonly Brush SombraNaAgua = Tinta.Campo(Tinta.Css("#15132c"), (x, y) =>
    {
        double a = x < .45 ? .82 + (.72 - .82) * x / .45 : x < .75 ? .72 + (.32 - .72) * (x - .45) / .3 : .32 * (1 - (x - .75) / .25);
        return a * Math.Clamp((y - .4) / .18, 0, 1);
    });

    protected static double TamanhoTitulo(double w, bool larga) => !larga ? Math.Clamp(w * .114, 38, 48) : ThemeService.IsMinimum ? Math.Clamp(w * .046, 44, 88) : Math.Clamp(w * .06, 50, 104);
    protected double LarguraFrase => Larga ? ThemeService.IsHorizon ? 400 : 390 : 330;
}

/// <summary>Fonte, encontradas e configurações: uma folha quase opaca, com a cena aparecendo no topo.</summary>
public abstract class FolhaView : Tela
{
    protected readonly Grid Cabeca = new() { MaxWidth = 1120 };
    protected readonly Letra Nome;
    protected readonly ScrollViewer Rola = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    private readonly Fundo _folha = new();

    protected FolhaView(MainWindow main, string titulo) : base(main)
    {
        Nome = Ui.Secao(titulo, 32);
        Children.Add(Todo(_folha));
        Children.Add(Cabeca);
        Children.Add(Nucleo.Na());
        Nome.VerticalAlignment = VerticalAlignment.Center;
        Nome.HorizontalAlignment = HorizontalAlignment.Left;
        Cabeca.Children.Add(Nome);
        Nucleo.Child = new Border();
        Nucleo.HorizontalAlignment = HorizontalAlignment.Left;
        Nucleo.VerticalAlignment = VerticalAlignment.Top;
    }

    protected override void Arruma()
    {
        double alt = Larga ? 170 : Baixa ? 104 : 120, lado = Larga ? 118 : 60, m = Margem;
        Linhas(new(40 + alt), Ui.Estrela(), GridLength.Auto);
        Nome.Tamanho = Larga ? 40 : 32;
        Nome.MaxWidth = Nome.Tamanho * (Larga ? 13 : 7.6);
        Cabeca.Margin = new(m, 40, m, 0);
        Cabeca.Width = Math.Min(1120, Principal - 2 * m); Cabeca.HorizontalAlignment = HorizontalAlignment.Left;
        // o núcleo fica solto na grade (e não dentro da cabeça) para não entrar junto com o texto
        double dir = m + Cabeca.Width - (Larga ? 44 : 22);
        Nucleo.Lado = lado; Nucleo.Width = Nucleo.Height = lado;
        Nucleo.Margin = new(dir - lado, 40 + (alt - lado) / 2, 0, 0);
        _folha.Background = Fundo;
    }

    protected double Principal => Larga ? W - 304 : W;

    private Brush Fundo
    {
        get
        {
            double p(double y) => Math.Min(1, y / H);
            if (ThemeService.IsHorizon) return Tinta.Degrade(0, 0, 0, 1, (0, "#2a163880"), (p(110), "#20183aad"), (p(210), "#141b32f2"));
            // mistura por #0b0c0c: por #0b0b0c a soma com a cena cai em #0D0B0C, que o WPF deixa transparente
            if (ThemeService.IsMinimum) return Larga ? Tinta.Degrade(0, 0, 0, 1, (p(200), "#0b0c0c00"), (p(240), "#0b0c0c"), (p(250), "#0b0b0c")) : Tinta.Degrade(0, 0, 0, 1, (p(150), "#0b0c0c00"), (p(200), "#0b0c0c"), (p(210), "#0b0b0c"));
            return Tinta.Degrade(0, 0, 0, 1, (p(60), "#0b141d33"), (p(190), "#0b141deb"));
        }
    }
}
