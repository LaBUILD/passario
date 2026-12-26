using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Passarinho.App.Cena;
using Passarinho.App.Services;

namespace Passarinho.App.Views;

/// <summary>A apresentação da primeira vez: escolher o tema e três passos sobre a cena do início. Dá para pular.</summary>
public sealed class IntroView : CenaView
{
    private const int Ultimo = 3;
    private readonly int _passo;
    private readonly Letra _titulo, _frase;
    private readonly Button _segue;

    public IntroView(MainWindow main, int passo) : base(main)
    {
        _passo = passo;
        var (titulo, frase) = passo switch
        {
            0 => (T("Qual tema é a sua cara?"), ThemeService.IsWaves ? T("Metal e vidro, com ondas que seguem o som.")
                : ThemeService.IsHorizon ? T("O sol sobre o mar, com movimento calmo.")
                : T("Metal preto e uma linha de luz, na cor que você quiser.")),
            1 => (T("Que som é esse?"), F($"Toque no {ThemeService.Alvo} para descobrir a música que está tocando no PC, mesmo com gente falando por cima.")),
            2 => (T("Músicas salvas"), T("Em Encontradas você ouve um trecho, favorita e abre a música no Spotify, no Deezer ou no YouTube.")),
            _ => (T("Atalho para escutar"), F($"{AppServices.Settings.Shortcut.Describe()} escuta a qualquer momento. Para isso, o {AppInfo.Name} continua na bandeja quando você fecha a janela.")),
        };
        // no último, a escolha é só dos botões: o núcleo não liga nada sem avisar
        if (passo < Ultimo) Tocavel(T("Continuar"), () => Main.ShowIntro(passo + 1)); else Nucleo.Child = new Border();

        Fala.Children.Add(_titulo = Ui.Titulo(titulo, 48));
        Fala.Children.Add(_frase = Ui.Paragrafo(frase).Em(0, 8));

        _segue = passo < Ultimo
            ? Ui.Botao("PrimaryButton", null, passo == 0 ? F($"Usar o {ThemeService.Current}") : T("Continuar"), () => Main.ShowIntro(passo + 1))
            : Ui.Botao("PrimaryButton", null, T("Ativar o atalho"), AtivarAtalho);
        var pula = Ui.Botao("Quieto", null, passo < Ultimo ? T("Pular apresentação") : T("Agora não"), Main.FimDaApresentacao).Em(0, 8);
        pula.HorizontalAlignment = HorizontalAlignment.Center;
        var botoes = Ui.Pilha(_segue, pula, Passos().Em(0, 16));
        Lateral = passo == 0 ? Ui.Pilha(Temas(), botoes.Em(0, 24))
            : passo == 2 ? Ui.Pilha(new VolumeDoTrecho(), Ui.Nota(T("Mexa na barra para ouvir o volume e não levar susto.")).Em(0, 4), botoes.Em(0, 24))
            : botoes;
        if (passo == 2) AppServices.Settings.ViuVolume = true; // salvo quando a apresentação termina
        Base.Children.Add(Lateral);
    }

    /// <summary>Quantos passos faltam: um traço para cada, sempre no mesmo lugar.</summary>
    private StackPanel Passos()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Focusable = false, ToolTip = F($"Passo {_passo + 1} de {Ultimo + 1}") };
        for (int i = 0; i <= Ultimo; i++)
            p.Children.Add(new Border { Width = i == _passo ? 24 : 12, Height = 4, CornerRadius = new(2), Margin = new(4, 0, 4, 0), Background = Ui.Cor(i == _passo ? "Text" : "Faint") });
        System.Windows.Automation.AutomationProperties.SetHelpText(_segue, (string)p.ToolTip); // os traços não são lidos pelo leitor de tela
        return p;
    }

    /// <summary>Os três lado a lado. Ao escolher, a janela inteira muda na hora e continua neste passo.</summary>
    private UniformGrid Temas()
    {
        var g = new UniformGrid { Columns = ThemeService.Names.Length, Margin = new(-4, 0, -4, 0) };
        // canto da foto = canto do cartão menos a folga
        var canto = new CornerRadius(Math.Max(4, Ui.Rec<CornerRadius>("RFonte").TopLeft - 6));
        foreach (var nome in ThemeService.Names)
        {
            var foto = new ImageBrush(new BitmapImage(new Uri($"pack://application:,,,/Assets/Temas/{nome}.jpg"))) { Stretch = Stretch.UniformToFill };
            var rotulo = Ui.Linha(nome, 14, true).Em(0, 8, 0, 4);
            rotulo.HorizontalAlignment = HorizontalAlignment.Center;
            var c = new RadioButton
            {
                Style = Ui.Rec<Style>("CartaoTema"), GroupName = "tema", IsChecked = nome == ThemeService.Current, Margin = new(4, 0, 4, 0),
                Content = Ui.Pilha(new Border { Height = 72, CornerRadius = canto, Background = foto }, rotulo),
            };
            System.Windows.Automation.AutomationProperties.SetName(c, T("Tema ") + nome);
            // depois do clique: trocar o tema desmonta esta tela
            c.Checked += (_, _) => c.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!App.Current.ApplyThemeLive(nome)) { Main.ShowIntro(); Main.ShowToast(T("Dá para trocar o tema quando a escuta terminar.")); return; }
                AppServices.Settings.Theme = nome;
                AppServices.SaveSettings();
            }));
            g.Children.Add(c);
        }
        return g;
    }

    public override Action? Voltar => _passo > 0 ? () => Main.ShowIntro(_passo - 1) : null;
    public override Humor Humor => new() { Ic = 1, Brilho = Sobre ? 1.7f : 1 };
    public override void Focar() => _segue.Focus();
    protected override double SombraEstreita => _passo is 0 or 2 ? .8 : base.SombraEstreita; // com os temas ou a barra, o texto começa mais alto

    private void AtivarAtalho()
    {
        AppServices.Settings.CloseBehavior = Core.Storage.CloseBehavior.Tray;
        var erro = App.Current.ApplyWindowMode();
        Main.FimDaApresentacao();
        if (erro != null) Main.ShowToast(erro);
    }

    protected override void Arruma()
    {
        _titulo.Tamanho = TamanhoTitulo(W, Larga) * (Larga ? .7 : .85); // frases maiores que as do início
        // no Horizon largo o texto quebra antes do reflexo do sol
        _titulo.MaxWidth = Larga && ThemeService.IsHorizon ? 270 : double.PositiveInfinity;
        _frase.MaxWidth = Larga && ThemeService.IsHorizon ? 240 : LarguraFrase;
        base.Arruma();
        Lateral!.Width = LarguraLateral;
    }
}
