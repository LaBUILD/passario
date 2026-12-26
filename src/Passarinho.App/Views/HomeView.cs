using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Passarinho.App.Audio;
using Passarinho.App.Cena;
using Passarinho.App.Services;

namespace Passarinho.App.Views;

/// <summary>Desligado ou em espera. O núcleo liga e, ligado, escuta com a última escolha de fonte e tempo.</summary>
public sealed class HomeView : CenaView
{
    private readonly Letra _titulo, _frase;
    private readonly Peca _mesa;
    private readonly DockPanel _linha = new();
    private readonly StackPanel _recentes = new();
    private UniformGrid? _prateleira;

    /// <summary>A fonte escolhida por último. Um programa só vale no Windows que sabe escutar programas.</summary>
    public static bool Pc => AppServices.Settings is var s && (s.LastSource == "pc" || !AudioEnvironment.SupportsProcessCapture || string.IsNullOrEmpty(s.LastProcessName));
    private static string Nome => Pc ? T("o PC inteiro") : T("o ") + AppServices.Settings.LastSource;

    public HomeView(MainWindow main) : base(main)
    {
        Tocavel("", Tocar);
        Fala.Children.Add(_titulo = Ui.Titulo("", 48));
        Fala.Children.Add(_frase = Ui.Paragrafo("").Em(0, 8));
        _mesa = new Peca { CornerRadius = Ui.Rec<CornerRadius>("RMesa"), Padding = Ui.Rec<Thickness>("MesaDentro"), Child = _linha };
        if (!ThemeService.IsMinimum) { _mesa.Background = Ui.Cor("Poco"); _mesa.Sombra = Ui.Rec<Sombras>("BordaPoco"); }
        Lateral = _mesa;
        Recentes = _recentes;
        Base.Children.Add(_mesa);
        Base.Children.Add(_recentes);
        Pintar();
        Atualizar();
    }

    public override Action? Voltar => null;
    public override void Focar() => BotaoNucleo!.Focus();

    public override Humor Humor => !MainWindow.Ligado ? new() { Lig = 0, Ic = 1 } : new() { Ic = 1, Brilho = Sobre ? 1.7f : 1 };

    /// <summary>Textos e botões de ligado ou desligado.</summary>
    public void Pintar()
    {
        bool on = MainWindow.Ligado;
        _titulo.Texto = on ? T("Em espera") : T("Desligado");
        _frase.Texto = on ? F($"Toque no {ThemeService.Alvo} para escutar {Nome}.") : F($"Toque no {ThemeService.Alvo} para ligar.");
        var nome = on ? F($"Escutar {Nome}") : F($"Ligar o {AppInfo.Name}");
        System.Windows.Automation.AutomationProperties.SetName(BotaoNucleo!, nome);
        BotaoNucleo!.ToolTip = nome;

        _linha.Children.Clear();
        if (on)
        {
            var energia = Ui.Botao("Energia", new Ico { Data = Ui.Rec<System.Windows.Media.Geometry>("IcoPower"), Width = 18, Height = 18, Thickness = 2 }, T("Desligar"), Main.Desligar);
            energia.ToolTip = T("Desligar"); energia.Margin = new(8, 0, 0, 0);
            DockPanel.SetDock(energia, Dock.Right);
            _linha.Children.Add(energia);
        }
        int seg = AppServices.Settings.DefaultSeconds;
        var texto = Ui.Pilha(Ui.Linha(Pc ? T("PC inteiro") : AppServices.Settings.LastSource, 16, true), Ui.Linha(seg == 0 ? T("até encontrar") : F($"por até {seg} s"), 14, false, "TextSoft").Em(0, 1));
        texto.VerticalAlignment = VerticalAlignment.Center;
        var d = new DockPanel();
        var aro = Ui.Aro(Pc ? "IcoMonitor" : "IcoWave", 36, on);
        aro.VerticalAlignment = VerticalAlignment.Center;
        var muda = Ui.Icone("IcoChoose");
        DockPanel.SetDock(muda, Dock.Right);
        d.Children.Add(aro); d.Children.Add(muda); d.Children.Add(texto.Em(12, 0, 8));
        var fonte = Ui.Botao("GhostButton", d, T("Mudar fonte ou tempo"), Main.ShowSource);
        fonte.MinHeight = 56; fonte.Padding = new(10, 0, 14, 0);
        fonte.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Ui.SetCanto(fonte, Ui.Rec<CornerRadius>("RFonteAtual"));
        _linha.Children.Add(fonte);
        if (W > 0) Arruma();
    }

    public override void Atualizar()
    {
        _recentes.Children.Clear();
        var todas = AppServices.History.Items;
        var topo = new DockPanel { MinHeight = 36, LastChildFill = false };
        var t = Ui.Linha(T("Últimas encontradas"), 16, true);
        t.VerticalAlignment = VerticalAlignment.Center;
        topo.Children.Add(t);
        _recentes.Children.Add(topo);
        _prateleira = null;
        if (todas.Count == 0) { _recentes.Children.Add(Ui.Nota(F($"As músicas que o {AppInfo.Name} encontrar aparecem aqui."))); return; }
        var ver = Ui.Botao("Quieto", new TextBlock { Text = T("Ver todas") }, T("Ver todas as encontradas"), Main.ShowHistory).Em(0, 0, -10);
        ver.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(ver, Dock.Right);
        topo.Children.Add(ver);
        _prateleira = new UniformGrid { Columns = 5, Margin = new(-5, 4, -5, 0) };
        foreach (var r in todas.Take(5))
        {
            var b = Ui.Botao("CapaBotao", Ui.Cover(r.CoverUrl, double.NaN), $"{r.Title}, {r.Artist}", () => Main.ShowResultFromHome(r));
            b.ToolTip = $"{r.Title}, {r.Artist}"; b.Margin = new(5, 0, 5, 0);
            _prateleira.Children.Add(b);
        }
        _recentes.Children.Add(_prateleira);
        if (W > 0) Arruma();
    }

    protected override void Arruma()
    {
        _titulo.Tamanho = TamanhoTitulo(W, Larga);
        _frase.MaxWidth = LarguraFrase;
        base.Arruma();
        _mesa.MaxWidth = Larga ? double.PositiveInfinity : 440;
        double fonte = !Larga ? double.NaN : ThemeService.IsWaves ? Math.Clamp(W * .19, 200, 250) : ThemeService.IsMinimum ? Math.Min(250, LarguraBase - 64) : 250;
        ((Button)_linha.Children[^1]).Width = fonte;
        if (_prateleira != null) _prateleira.Height = (Math.Min(W, 5000) - 2 * Margem - 40) / 5;
    }

    /// <summary>O núcleo faz sempre a próxima coisa óbvia: liga, e depois escuta.</summary>
    private void Tocar() { if (MainWindow.Ligado) Main.TentarDeNovo(); else Main.Ligar(); }
}
