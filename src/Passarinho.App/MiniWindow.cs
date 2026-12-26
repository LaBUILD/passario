using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Cena;
using Passarinho.App.Services;
using Passarinho.App.Views;
using Passarinho.Core.Recognition;

namespace Passarinho.App;

/// <summary>
/// Mini janela no canto da tela. Pelo atalho, escuta o PC inteiro; pelo botão de encolher, continua a escuta da janela principal.
/// Parada: clicar fora fecha. Escutando: fica por cima de tudo e não fecha até parar.
/// </summary>
public sealed class MiniWindow : Window
{
    private enum Modo { Parada, Escutando, Achou, Recado }

    private const double L = 404, A = 92;
    private Modo _modo = Modo.Parada;
    private bool _forceClose, _erro;
    private RecognitionResult? _result;
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Listener _l = AppServices.Listener;
    private readonly Nucleo _cena = new(ThemeService.Current);
    private readonly Grid _corpo = new();
    private TextBlock? _titulo, _tempo;
    private Button? _tudo;

    public MiniWindow()
    {
        Title = AppInfo.Name;
        // a folga em volta é da sombra
        Width = 36 + L + 12; Height = 24 + A + 12;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; UseLayoutRounding = true;
        Foreground = Ui.Cor("Text"); FontFamily = Ui.Rec<FontFamily>("BodyFont"); FontSize = 16;

        var canto = Ui.Rec<CornerRadius>("RMini");
        var dentro = new Grid { Clip = new RectangleGeometry(new Rect(0, 0, L, A), canto.TopLeft, canto.TopLeft), Background = Ui.Cor("Bg") };
        dentro.Children.Add(_cena.Tela);
        if (!ThemeService.IsMinimum)
            dentro.Children.Add(new Border { IsHitTestVisible = false, Background = ThemeService.IsHorizon ? Tinta.Degrade(0, 0, 1, 0, (88 / L, "#11172b00"), (170 / L, "#11172bd9")) : Tinta.Degrade(0, 0, 1, 0, (80 / L, "#08101800"), (150 / L, "#081018d0")) });
        dentro.Children.Add(_corpo);
        dentro.Children.Add(new Border { CornerRadius = canto, BorderBrush = Tinta.Lisa("#ffffff1f"), BorderThickness = new(1), IsHitTestVisible = false });
        var fora = new Grid { Margin = new(36, 24, 12, 12) };
        fora.Children.Add(new Peca { CornerRadius = canto, Sombra = new Sombras("0 12px 32px -6px #000000b0, 0 2px 8px #00000059"), Background = Ui.Cor("Bg"), IsHitTestVisible = false });
        fora.Children.Add(dentro);
        Content = fora;

        _cena.Lugar(48, 46, 22, true);
        Luzes(ThemeService.Luz, true);
        _cena.Alvo(new Humor { Lig = 0 }, true);

        _relogio.Tick += (_, _) => Passo();
        Deactivated += (_, _) => HideIfIdle();
        IsVisibleChanged += (_, _) => _cena.Oculto = !IsVisible;
        _l.Status += Andou;
        MouseMove += (_, e) => { var p = e.GetPosition(dentro); _cena.Mirar(p.X / L * 2 - 1, 1 - p.Y / A * 2); };
        MouseLeave += (_, _) => _cena.Mirar(0, 0);
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; HideIfIdle(); } };
        Pintar(Modo.Parada);
    }

    private void Luzes(Color[] c, bool ja = false) => _cena.Luzes(c[0], c[1], c[2], ja);
    /// <summary>A cor livre do Minimum mudou.</summary>
    public void PintarCor() { if (_modo != Modo.Achou) Luzes(ThemeService.Luz); }

    private void Andou(ListenStatus st)
    {
        if (_modo != Modo.Escutando) return;
        Andamento.Marcar();
        if (_titulo != null) _titulo.Text = Andamento.Textos.Titulo;
        Animar();
    }

    private bool _saindo;
    private void Passo()
    {
        if (_tempo != null) _tempo.Text = Contagem;
        if (Andamento.VozSaindo != _saindo || (int)(_l.Segundos * 10) % 10 == 0) { _saindo = Andamento.VozSaindo; Animar(); }
    }
    private string Contagem => F($"{Ui.Clock(_l.Segundos)}, clique para parar");

    private void Animar()
    {
        _cena.Som.Real = _modo == Modo.Escutando ? _l.Ouvido : null;
        _cena.Lugar(48, 46, _modo == Modo.Achou ? 27 : 22, false);
        _cena.Alvo(_modo switch
        {
            Modo.Parada => new Humor { Ic = 1 },
            Modo.Escutando => Andamento.Humor(_tudo?.IsMouseOver == true),
            Modo.Achou => new Humor { Capa = 1, Ativ = .5f, Ganho = .5f, Tilt = .1f },
            _ => _erro ? new Humor { Err = 1 } : new Humor { Brilho = .5f },
        });
    }

    private async void Pintar(Modo modo, string? recado = null, bool erro = false)
    {
        _modo = modo; _erro = erro;
        _corpo.Children.Clear();
        _titulo = _tempo = null; _tudo = null;
        bool escutando = modo == Modo.Escutando;

        if (modo != Modo.Achou)
        {
            _tudo = Ui.Botao("MiniTudo", new Grid(), escutando ? T("Parar de escutar") : modo == Modo.Recado ? T("Tentar de novo") : T("Escutar o PC inteiro"), () =>
            {
                _cena.Tocar();
                if (_modo != Modo.Escutando) Escutar();
                else if (App.Current.Chegando == null) { _l.Stop(); Pintar(Modo.Parada); }
            });
            _tudo.Margin = new(0, 0, 60, 0);
            _tudo.MouseEnter += (_, _) => Animar();
            _tudo.MouseLeave += (_, _) => Animar();
            _corpo.Children.Add(_tudo);
        }

        var faixa = new DockPanel { Margin = new(102, 0, 12, 0) };
        var cresce = Ui.SoIcone("GhostButton", "IcoExpand", T("Abrir a janela completa"), Expandir, 40);
        Ui.SetCanto(cresce, Ui.Rec<CornerRadius>("RMiniIco"));
        cresce.Margin = new(8, 0, 0, 0);
        DockPanel.SetDock(cresce, Dock.Right);
        faixa.Children.Add(cresce);
        FrameworkElement foco = _tudo ?? cresce;
        if (modo == Modo.Achou)
        {
            var ver = Ui.Botao("PrimaryButton", null, T("Ver"), Expandir);
            ver.MinHeight = ver.Height = 40; ver.Tag = "16"; ver.VerticalAlignment = VerticalAlignment.Center;
            ver.Margin = new(8, 0, ThemeService.IsMinimum ? 6 : 0, 0);
            DockPanel.SetDock(ver, Dock.Right);
            faixa.Children.Add(ver);
            foco = ver;
        }
        var s = AppServices.Settings;
        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        if (modo == Modo.Recado)
            tx.Children.Add(new TextBlock { Text = recado, FontSize = 14, LineHeight = 19, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap });
        else
        {
            _titulo = Ui.Linha(modo switch { Modo.Achou => _result!.Title, Modo.Escutando => Andamento.Textos.Titulo, _ => T("Escutar o PC inteiro") }, 16, true);
            var linha = Ui.Linha(modo switch
            {
                Modo.Achou => _result!.Artist,
                Modo.Escutando => Contagem,
                _ => s.CloseBehavior == Core.Storage.CloseBehavior.Tray ? s.Shortcut.Describe() : s.DefaultSeconds > 0 ? F($"Por até {s.DefaultSeconds} s") : T("Até encontrar"),
            }, 14, false, "TextSoft");
            if (escutando) _tempo = linha;
            tx.Children.Add(_titulo); tx.Children.Add(linha);
        }
        faixa.Children.Add(tx);
        faixa.VerticalAlignment = VerticalAlignment.Center;
        // só os botões recebem o clique: o resto da faixa é do botão que cobre a janela
        faixa.Background = null;
        _corpo.Children.Add(faixa);
        if (escutando) _relogio.Start(); else _relogio.Stop();
        Topmost = true;
        if (IsActive) foco.Focus();

        Animar();
        if (modo != Modo.Achou) { Luzes(ThemeService.Luz); return; }
        var r = _result;
        var capa = await Capas.Pegar(r!.CoverUrl);
        if (_modo != Modo.Achou || !ReferenceEquals(r, _result)) return;
        _cena.Vestir(capa?.Imagem);
        Luzes(capa?.Luz ?? ThemeService.Luz);
    }

    private void Mostrar()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width;
        Top = area.Bottom - Height;
        Show();
        Activate();
    }

    /// <summary>Atalho: abre e já escuta.</summary>
    public void ShowAndListen()
    {
        if (_modo is Modo.Achou or Modo.Recado) Pintar(Modo.Parada);
        Mostrar();
        if (_modo != Modo.Escutando) Escutar();
    }

    /// <summary>A janela principal encolheu: continua daqui o que ela mostrava.</summary>
    public void Receber(RecognitionResult? musica)
    {
        _result = musica;
        Pintar(_l.NaMini ? Modo.Escutando : musica != null ? Modo.Achou : Modo.Parada);
        Mostrar();
    }

    private async void Escutar()
    {
        while (_l.Parando) await Task.Delay(40);
        if (_l.IsListening || App.Current.Chegando != null)
        {
            if (!_l.NaMini) Pintar(Modo.Recado, T("Já estou escutando na janela principal."));
            return;
        }
        if (!ShazamIoRecognizer.IsInstalled)
        {
            // falta a instalação: a janela principal explica
            Hide();
            Pintar(Modo.Parada);
            App.Current.ShowMain().EnsureRecognizer();
            return;
        }
        MainWindow.Ligado = true;
        _l.NaMini = true;
        _l.Start(SourceChoice.Pc, AppServices.Settings.DefaultSeconds);
        Pintar(Modo.Escutando);
    }

    /// <summary>Achou: a cena toma as cores da capa antes de a capa aparecer nela.</summary>
    public void Achando(Capa? capa)
    {
        if (_titulo != null && _modo == Modo.Escutando) _titulo.Text = Andamento.Textos.Titulo;
        if (capa != null) Luzes(capa.Luz);
        Animar();
    }

    /// <summary>A escuta desta janela terminou.</summary>
    public void Terminou(RecognitionResult? r, Fim? fim)
    {
        _result = r;
        if (r != null) Pintar(Modo.Achou);
        else if (fim != null) Pintar(Modo.Recado, fim.Erro ? fim.Texto : F($"Não encontrei a música. Toque no {ThemeService.Alvo} para tentar de novo."), fim.Erro);
        else if (_modo != Modo.Parada) Pintar(Modo.Parada);
        if (!IsActive && _modo == Modo.Parada) Hide();
    }

    /// <summary>Esconde a mini janela, a menos que esteja escutando.</summary>
    public void HideIfIdle()
    {
        if (_modo != Modo.Escutando) Hide();
    }

    private void Expandir()
    {
        var r = _modo == Modo.Achou ? _result : null;
        App.Current.ShowMain(); // traz a escuta junto, se houver
        Hide();
        if (r == null) return;
        Pintar(Modo.Parada);
        App.Current.ShowMain().ShowResult(r);
    }

    /// <summary>A janela principal assumiu a escuta.</summary>
    public void Largar() { Pintar(Modo.Parada); Hide(); }

    protected override void OnClosed(EventArgs e)
    {
        _relogio.Stop();
        _l.Status -= Andou;
        _cena.Dispose();
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_forceClose)
        {
            // Alt+F4 enquanto escuta não fecha
            e.Cancel = true;
            HideIfIdle();
            return;
        }
        base.OnClosing(e);
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }
}
