using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Cena;
using Passarinho.App.Services;
using Passarinho.App.Views;
using Passarinho.Core.Recognition;

namespace Passarinho.App;

/// <summary>
/// A janela do app: a cena atrás de tudo, a tela por cima e, quando há largura, o histórico ao lado.
/// É montada em código para poder trocar de tema sem fechar (<see cref="Montar"/>).
/// </summary>
public sealed class MainWindow : Window
{
    private const double LarguraLado = 304;

    /// <summary>Desligado, em espera, escutando. Vale para o app inteiro, não só para esta janela.</summary>
    public static bool Ligado { get; set; }
    private static bool _ligouSozinho;

    private readonly Grid _raiz = new();
    private readonly DispatcherTimer _tAviso = new(), _tCalma = new() { Interval = TimeSpan.FromSeconds(7) };
    private readonly Listener _l = AppServices.Listener;
    private Grid _principal = null!, _host = null!, _esquerda = null!, _camada = null!;
    private Border _lado = null!, _aviso = null!;
    private ListaMusicas? _listaLado;
    private Button? _limparLado;
    private Ico _icoMax = null!;
    private Button _max = null!, _ajustes = null!, _mini = null!;
    private FrameworkElement _tela = null!;
    private RecognitionResult? _vestida;
    private Rect _lugar;
    private bool _viajou, _forceClose;
    private Action? _fecharCamada;

    public Nucleo Cena { get; private set; } = null!;
    public FrameworkElement Aberta => _tela;
    public Grid Raiz => _raiz;
    private bool Larga => _raiz.ActualWidth >= 940;

    public MainWindow()
    {
        Title = AppInfo.Name;
        MinWidth = 400; MinHeight = 680;
        WindowStyle = WindowStyle.None;
        UseLayoutRounding = true;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/passarinho.ico"));
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, ResizeBorderThickness = new(6), GlassFrameThickness = new(0), CornerRadius = new(0), UseAeroCaptionButtons = false });
        Content = _raiz;
        DockRight();

        StateChanged += (_, _) => OnStateChanged();
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        SizeChanged += (_, _) => { if (WindowState == WindowState.Maximized) FitMaximized(); };
        IsVisibleChanged += (_, _) => { Vista(); if (IsVisible) LigarSozinho(); };
        _raiz.SizeChanged += (_, _) => Arrumar();
        _raiz.LayoutUpdated += (_, _) => Posicionar();
        _raiz.PreviewMouseMove += (_, e) => { var p = e.GetPosition(_raiz); Cena.Mirar(p.X / _raiz.ActualWidth * 2 - 1, 1 - p.Y / _raiz.ActualHeight * 2); };
        _raiz.MouseLeave += (_, _) => Cena.Mirar(0, 0);
        _tAviso.Tick += (_, _) => FecharAviso();
        // achou: a música ainda ecoa um pouco e o disco descansa
        _tCalma.Tick += (_, _) => { _tCalma.Stop(); if (_tela is ResultView r) Cena.Alvo(r.Humor with { Ganho = .16f, Ativ = .4f }); };

        Montar();
        if ((_l.IsListening || App.Current.Chegando != null) && !_l.NaMini) ShowListening();
        else if (!AppServices.Settings.ViuApresentacao && AppServices.History.Items.Count == 0) Navigate(new IntroView(this, 0));
        else ShowHome();

        if (!ShazamIoRecognizer.IsInstalled && _tela is not IntroView)
            Loaded += (_, _) => Dispatcher.BeginInvoke(new Action(OfferShazamInstall), DispatcherPriority.ApplicationIdle);
    }

    // ---------- montagem ----------

    /// <summary>Monta tudo com as cores do tema atual. Quem chama abre uma tela em seguida.</summary>
    public void Montar()
    {
        FecharCamada();
        Cena?.Dispose();
        _raiz.Children.Clear();
        _listaLado = null; _vestida = null; _lugar = default;
        (_tela as IDisposable)?.Dispose();
        _tela = _raiz; // a tela antiga guarda as cores do tema anterior: nenhuma fica aberta
        Background = Ui.Cor("Bg"); Foreground = Ui.Cor("Text");
        FontFamily = Ui.Rec<FontFamily>("BodyFont"); FontSize = 16;

        Cena = new Nucleo(ThemeService.Current);
        var luz = ThemeService.Luz;
        Cena.Luzes(luz[0], luz[1], luz[2], true);
        Cena.Alvo(new Humor { Lig = Ligado ? 1 : 0 }, true);

        _principal = new Grid();
        _principal.Children.Add(_host = new Grid());
        _lado = new Border { Width = LarguraLado, HorizontalAlignment = HorizontalAlignment.Right, Background = Ui.Cor("Lado"), Visibility = Visibility.Collapsed };
        _aviso = new Border
        {
            Background = Ui.Cor("Text"), CornerRadius = Ui.Rec<CornerRadius>("RAviso"), Padding = new(16, 11, 16, 11), Margin = new(16, 48, 16, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, RenderTransform = new TranslateTransform(),
        };
        _camada = new Grid { Visibility = Visibility.Collapsed };
        KeyboardNavigation.SetTabNavigation(_camada, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(_camada, KeyboardNavigationMode.Cycle);

        _raiz.Children.Add(Cena.Tela);
        _raiz.Children.Add(_principal);
        _raiz.Children.Add(_lado);
        _raiz.Children.Add(Barra());
        _raiz.Children.Add(_aviso);
        _raiz.Children.Add(_camada);
        // um fio na borda separa a janela escura do que estiver atrás dela
        _raiz.Children.Add(new Border { BorderBrush = Tinta.Lisa("#ffffff1f"), BorderThickness = new(1), IsHitTestVisible = false });
        Vista();
    }

    private Grid Barra()
    {
        var b = new Grid { Height = 40, VerticalAlignment = VerticalAlignment.Top };
        b.Children.Add(_esquerda = new Grid { HorizontalAlignment = HorizontalAlignment.Left });
        var d = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        b.Children.Add(d);
        Button B(string icone, string nome, Action faz, string estilo = "TitleButton")
        {
            var x = Ui.Botao(estilo, new Ico { Data = Ui.Rec<Geometry>(icone), Width = 16, Height = 16, Thickness = 1.4 }, nome, faz);
            x.ToolTip = nome;
            d.Children.Add(x);
            return x;
        }
        _mini = B("IcoMini", T("Encolher para a mini janela"), () => App.Current.Encolher());
        _ajustes = B("IcoSettings", T("Configurações"), ShowSettings);
        B("IcoMin", T("Minimizar"), () => WindowState = WindowState.Minimized);
        _max = B("IcoMax", T("Maximizar"), () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        _icoMax = (Ico)_max.Content;
        B("IcoClose", T("Fechar"), Close, "CloseButton");
        PintarMax();
        return b;
    }

    private void PintarMax()
    {
        bool cheia = WindowState == WindowState.Maximized;
        var nome = cheia ? T("Restaurar") : T("Maximizar");
        _icoMax.Data = Ui.Rec<Geometry>(cheia ? "IcoRestore" : "IcoMax");
        _max.ToolTip = nome;
        AutomationProperties.SetName(_max, nome);
    }

    private void MontarLado()
    {
        _listaLado = new ListaMusicas(ShowResultFromHistory, true, 20) { Atual = (_tela as Tela)?.Musica };
        var titulo = Ui.Secao(T("Encontradas"));
        titulo.VerticalAlignment = VerticalAlignment.Center;
        titulo.HorizontalAlignment = HorizontalAlignment.Left;
        // a Josefin se assenta alta na linha: alinha com o botão ao lado
        if (ThemeService.IsHorizon) titulo.Margin = new(0, 5, 0, 0);
        _limparLado = Ui.Botao("TeclaMenor", "IcoTrash", T("Limpar"), Limpar);
        DockPanel.SetDock(_limparLado, Dock.Right);
        var topo = new DockPanel { Margin = new(0, 0, 0, 12) };
        topo.Children.Add(_limparLado); topo.Children.Add(titulo);
        var g = new Grid { Margin = new(20, 58, 20, 0) };
        g.RowDefinitions.Add(new() { Height = GridLength.Auto });
        g.RowDefinitions.Add(new() { Height = Ui.Estrela() });
        g.Children.Add(topo); g.Children.Add(_listaLado.Na(1));
        _lado.Child = g;
        HistoricoMudou();
    }

    private void Arrumar()
    {
        double w = _raiz.ActualWidth, h = _raiz.ActualHeight;
        if (w < 1 || h < 1) return;
        bool larga = Larga && _tela is Tela;
        if (larga && _listaLado == null) MontarLado();
        _lado.Visibility = larga ? Visibility.Visible : Visibility.Collapsed;
        _principal.Margin = new(0, 0, larga ? LarguraLado : 0, 0);
        // na janela larga as encontradas já estão ao lado
        if (larga && _tela is HistoryView) { ShowHome(); return; }
        (_tela as Tela)?.Arrumar(w, h, larga);
    }

    /// <summary>Leva o núcleo para o lugar que a tela reservou. Ao trocar de tela ele viaja; ao redimensionar, vai junto.</summary>
    private void Posicionar()
    {
        if (_tela is not Tela { Nucleo.Child: { } c } || c.RenderSize.Width < 1 || !_raiz.IsAncestorOf(c)) return;
        var p = c.TranslatePoint(new(0, 0), _raiz);
        var r = new Rect(p, c.RenderSize);
        if (r == _lugar) return;
        bool primeira = _lugar == default;
        _lugar = r;
        Cena.Lugar(r.X + r.Width / 2, r.Y + r.Height / 2, r.Width / 2, primeira || !_viajou);
        _viajou = false;
    }

    private bool AVista => IsVisible && WindowState != WindowState.Minimized;
    private void Vista() => Cena.Oculto = !AVista || _tela is not Tela;

    // ---------- navegação ----------

    private void Navigate(FrameworkElement nova)
    {
        FecharCamada();
        var velha = _tela;
        _tela = nova;
        _tCalma.Stop();
        foreach (var v in _host.Children.OfType<FrameworkElement>().ToList())
        {
            (v as IDisposable)?.Dispose();
            if (v != velha || velha is not Tela || !Anim.Ligadas) { _host.Children.Remove(v); continue; }
            v.IsHitTestVisible = false;
            v.Vai(OpacityProperty, v.Opacity, 0, .15, 0, () => _host.Children.Remove(v));
        }
        if (nova is not Tela)
        {
            // boas-vindas e ajuda: telas de texto, sem a cena atrás
            nova.Margin = new(0, 40, 0, 0);
        }
        _host.Children.Add(nova);
        _viajou = true;
        Arrumar();
        if (_tela != nova) return; // a janela larga trocou de tela
        PintarBarra();
        Vista();
        if (nova is Tela t)
        {
            Vestir(t.Musica);
            Animar();
            t.Entrar();
            Dispatcher.BeginInvoke(new Action(() => { if (_tela == t && IsActive) t.Focar(); }), DispatcherPriority.Input);
        }
        if (_listaLado != null) _listaLado.Atual = (nova as Tela)?.Musica;
    }

    private void PintarBarra()
    {
        _esquerda.Children.Clear();
        var voltar = (_tela as Tela)?.Voltar;
        if (voltar == null)
        {
            var marca = Ui.Linha(AppInfo.Name, 14, true).Em(18);
            marca.VerticalAlignment = VerticalAlignment.Center;
            if (ThemeService.IsWaves) marca.FontStretch = FontStretches.Expanded;
            _esquerda.Children.Add(marca);
            return;
        }
        var b = Ui.Botao("Quieto", "IcoBack", T("Voltar"), () => voltar());
        var p = (StackPanel)b.Content;
        p.Children[0].SetValue(MarginProperty, new Thickness(-2, 0, 6, 0));
        b.Margin = new(8, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center; b.FontWeight = FontWeights.Medium; b.Foreground = Ui.Cor("Text");
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        _esquerda.Children.Add(b);
    }

    public void ShowHome() => Navigate(new HomeView(this));
    public void ShowIntro(int passo = 0) { Ligado = true; Navigate(new IntroView(this, passo)); }

    /// <summary>Terminou ou pulou a apresentação: segue para o que faltar configurar.</summary>
    public void FimDaApresentacao()
    {
        AppServices.Settings.ViuApresentacao = true;
        AppServices.SaveSettings();
        ShowHome();
        if (!ShazamIoRecognizer.IsInstalled) OfferShazamInstall();
    }
    public void ShowSource() => Navigate(new SourceView(this));
    public void ShowListening() { if (_tela is not ListeningView) Navigate(new ListeningView(this)); }
    public void ShowEnd(Fim fim) => Navigate(new EndView(this, fim));
    public void ShowHistory() => Navigate(new HistoryView(this));
    public void ShowResult(RecognitionResult r) => Abrir(r, false);
    /// <summary>Resultado aberto pela lista: o Voltar retorna para ela, e dá para apagar.</summary>
    public void ShowResultFromHistory(RecognitionResult r) => Abrir(r, true);
    /// <summary>Uma das recentes do início: igual à da lista, mas o Voltar retorna ao início.</summary>
    public void ShowResultFromHome(RecognitionResult r) => Abrir(r, true, true);
    private void Abrir(RecognitionResult r, bool daLista, bool doInicio = false)
    {
        if (Escutando) { ShowToast(T("Pare a escuta para abrir outra música.")); return; }
        Ligado = true;
        Navigate(new ResultView(this, r, daLista, doInicio));
    }
    public void ShowSettings()
    {
        if (Escutando) { ShowToast(T("As configurações abrem quando a escuta terminar.")); return; }
        if (_tela is not SettingsView) Navigate(new SettingsView(this));
    }
    /// <summary>As configurações, já na barra de volume.</summary>
    public void ShowVolume()
    {
        ShowSettings();
        (_tela as SettingsView)?.MostrarVolume();
    }

    // ---------- cena ----------

    /// <summary>A cena passa a mostrar o estado da tela atual.</summary>
    public void Animar()
    {
        if (_tela is not Tela t) return;
        // só a escuta ouve de verdade; no resultado, a música ecoa numa levada desenhada
        Cena.Som.Real = t is ListeningView ? _l.Ouvido : null;
        Cena.Alvo(Ligado || t is HomeView ? t.Humor : new Humor { Lig = 0, Luz = .6f });
        _tCalma.Stop();
        if (t is ResultView) _tCalma.Start();
    }

    /// <summary>Roupa do núcleo: a luz da casa, ou as cores e a capa da música.</summary>
    private async void Vestir(RecognitionResult? r)
    {
        if (r == null) { _vestida = null; LuzDaCasa(); return; }
        if (ReferenceEquals(r, _vestida)) return;
        _vestida = r;
        var tarefa = Capas.Pegar(r.CoverUrl);
        if (!tarefa.IsCompleted) { Cena.Vestir(null); LuzDaCasa(); }
        var capa = await tarefa;
        if (!ReferenceEquals(r, _vestida)) return;
        Cena.Vestir(capa?.Imagem);
        if (capa != null) Cena.Luzes(capa.Luz[0], capa.Luz[1], capa.Luz[2]); else LuzDaCasa();
    }

    private void LuzDaCasa() { var c = ThemeService.Luz; Cena.Luzes(c[0], c[1], c[2]); }
    /// <summary>A cor livre do Minimum mudou.</summary>
    public void PintarCor() { if (_vestida == null) LuzDaCasa(); }
    /// <summary>Achou: a cena toma as cores da capa antes de a capa aparecer nela.</summary>
    public void Achando(Capa? capa)
    {
        if (capa != null) Cena.Luzes(capa.Luz[0], capa.Luz[1], capa.Luz[2]);
        (_tela as ListeningView)?.Pintar();
    }

    // ---------- liga, escuta e para ----------

    /// <summary>Na primeira vez que a janela aparece, o núcleo liga sozinho um instante depois.</summary>
    private void LigarSozinho()
    {
        if (_ligouSozinho) return;
        _ligouSozinho = true;
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.3) };
        t.Tick += (_, _) => { t.Stop(); if (!Ligado) Ligar(); };
        t.Start();
    }

    public void Ligar() { Ligado = true; (_tela as HomeView)?.Pintar(); Animar(); }

    public void Desligar()
    {
        Ligado = false;
        if (_tela is HomeView h) { h.Pintar(); h.Focar(); Animar(); } else ShowHome();
    }

    /// <summary>A janela principal está mostrando uma escuta em andamento.</summary>
    private bool Escutando => !_l.NaMini && (_l.IsListening && !_l.Parando || App.Current.Chegando != null);

    public void Parar()
    {
        if (App.Current.Chegando != null) return; // já achou: o resultado abre num instante
        _l.Stop();
        ShowHome();
    }

    /// <summary>Escuta com a última escolha de fonte e tempo.</summary>
    public void TentarDeNovo()
    {
        if (!EnsureRecognizer()) return;
        var s = AppServices.Settings;
        if (HomeView.Pc) { StartListening(SourceChoice.Pc, s.DefaultSeconds); return; }
        var p = AudioEnvironment.ListPlayingPrograms().FirstOrDefault(x => string.Equals(x.ProcessName, s.LastProcessName, StringComparison.OrdinalIgnoreCase));
        if (p != null) { StartListening(new SourceChoice(false, p.ProcessId, p.DisplayName, p.ProcessName), s.DefaultSeconds); return; }
        ShowSource();
        ShowToast(F($"O {s.LastSource} não está tocando som agora. Escolha outra fonte."));
    }

    /// <summary>Começa a escutar e abre a tela de escuta.</summary>
    public async void StartListening(SourceChoice source, int seconds)
    {
        if (!EnsureRecognizer()) return;
        while (_l.Parando) await Task.Delay(40); // a escuta anterior ainda está fechando
        if (_l.IsListening || App.Current.Chegando != null) { App.Current.TrazerEscuta(); return; }
        var s = AppServices.Settings;
        s.LastSource = source.WholePc ? "pc" : source.Name;
        if (!source.WholePc) s.LastProcessName = source.ProcessName;
        s.DefaultSeconds = seconds;
        AppServices.SaveSettings();
        Ligado = true;
        _l.NaMini = false;
        _l.Start(source, seconds);
        ShowListening();
    }

    /// <summary>Sem o ShazamIO instalado, oferece instalar. Retorna true se pode escutar.</summary>
    public bool EnsureRecognizer()
    {
        if (ShazamIoRecognizer.IsInstalled) return true;
        OfferShazamInstall();
        return false;
    }

    /// <summary>Instala ou conserta o ShazamIO (Python e a biblioteca), com a confirmação do usuário.</summary>
    public void OfferShazamInstall()
    {
        bool tem = ShazamIoRecognizer.IsInstalled;
        Perguntar(tem ? T("Reparar o ShazamIO?") : T("Instalar o ShazamIO?"),
            tem ? T("A instalação é refeita por cima da atual e leva alguns minutos.")
                : F($"O {AppInfo.Name} usa o ShazamIO para reconhecer as músicas. A instalação do Python e da biblioteca leva alguns minutos e só acontece uma vez. Quando a janela do instalador disser que terminou, é só escutar."),
            tem ? T("Reparar") : T("Instalar"), AppServices.InstallShazamIo, T("Agora não"));
    }

    // ---------- histórico ----------

    /// <summary>A lista de músicas mudou: atualiza o que estiver à vista.</summary>
    public void HistoricoMudou()
    {
        _listaLado?.Montar();
        if (_limparLado != null) _limparLado.Visibility = AppServices.History.Items.Any(x => !x.Favorita) ? Visibility.Visible : Visibility.Collapsed;
        (_tela as Tela)?.Atualizar();
    }

    public void Limpar()
    {
        int n = AppServices.History.Items.Count(x => !x.Favorita);
        string ficam = n < AppServices.History.Items.Count ? T(" As favoritas ficam.") : "";
        Perguntar(T("Limpar a lista?"), F($"Isso apaga {(n == 1 ? T("1 música encontrada") : F($"{n} músicas encontradas"))}. Não dá para desfazer.{ficam}"), T("Limpar"), () =>
        {
            AppServices.ClearHistory();
            ListaMusicas.LimparBusca();
            if (_tela is ResultView) ShowHome();
            HistoricoMudou();
        });
    }

    public void Apagar(RecognitionResult r)
    {
        AppServices.RemoveFromHistory(r);
        if (Larga) ShowHome(); else ShowHistory();
        HistoricoMudou();
        ShowToast(T("Música apagada."), T("Desfazer"), () => { AppServices.RestoreToHistory(r); HistoricoMudou(); });
    }

    // ---------- avisos e diálogos ----------


    public void ShowToast(string texto, string? acao = null, Action? faz = null)
    {
        var p = new DockPanel();
        if (acao != null)
        {
            var b = Ui.Botao("AvisoBotao", new TextBlock { Text = acao, TextDecorations = TextDecorations.Underline, FontWeight = FontWeights.SemiBold }, acao, () => { FecharAviso(); faz?.Invoke(); });
            b.Margin = new(6, -7, -10, -7);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            DockPanel.SetDock(b, Dock.Right);
            p.Children.Add(b);
        }
        var t = new TextBlock { Text = texto, FontSize = 14, LineHeight = 20, FontWeight = FontWeights.Medium, Foreground = Ui.Cor("Bg"), TextWrapping = TextWrapping.Wrap, MaxWidth = 460, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLiveSetting(t, AutomationLiveSetting.Polite);
        p.Children.Add(t);
        _aviso.Child = p;
        _aviso.Visibility = Visibility.Visible;
        _aviso.Vai(OpacityProperty, 0, 1, .2);
        _aviso.RenderTransform.Vai(TranslateTransform.YProperty, -16, 0, .3);
        _tAviso.Interval = TimeSpan.FromSeconds(Math.Clamp(texto.Length / 15.0, 3, 8) + (acao != null ? 3 : 0));
        _tAviso.Stop();
        _tAviso.Start();
    }

    private void FecharAviso()
    {
        _tAviso.Stop();
        _aviso.Vai(OpacityProperty, _aviso.Opacity, 0, .2, 0, () => { if (!_tAviso.IsEnabled) _aviso.Visibility = Visibility.Collapsed; });
    }

    /// <summary>Uma pergunta com duas respostas, por cima da janela. O foco começa em "não", e Esc cancela.</summary>
    public void Perguntar(string titulo, string texto, string sim, Action faz, string? nao = null)
    {
        void Responde(bool ok) { FecharCamada(); if (ok) faz(); }
        var bNao = Ui.Botao("GhostButton", null, nao ?? T("Cancelar"), () => Responde(false));
        var bSim = Ui.Botao("PrimaryButton", null, sim, () => Responde(true));
        double meio = ThemeService.IsMinimum ? 8 : 4;
        bNao.Margin = new(0, 0, meio, 0); bSim.Margin = new(meio, 0, 0, 0);
        if (ThemeService.IsMinimum) bNao.Background = Tinta.Degrade(0, 0, 0, 1, (0, "#3b3b3f"), (1, "#303033"));
        var par = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        par.Children.Add(bNao); par.Children.Add(bSim);
        var cartao = new Peca
        {
            Background = Ui.Cor("Dialogo"), Sombra = Ui.Rec<Sombras>("DialogoSombra"), CornerRadius = Ui.Rec<CornerRadius>("RDialogo"), Padding = new(24), MaxWidth = 400, Margin = new(20),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Pilha(Ui.Secao(titulo), new TextBlock { Text = texto, FontSize = 16, LineHeight = 23, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Cor("TextSoft"), Margin = new(0, 8, 0, 32) }, par),
        };
        AutomationProperties.SetName(cartao, titulo);
        AbrirCamada(cartao, Ui.Cor("Veu"), bNao, null);
    }

    /// <summary>Algo por cima da tela inteira: o diálogo (com véu) ou o painel de cor (transparente, some ao clicar fora).</summary>
    public void AbrirCamada(FrameworkElement e, Brush fundo, UIElement foco, Action? fechou, bool foraFecha = false)
    {
        FecharCamada();
        var antes = Keyboard.FocusedElement;
        var veu = new Border { Background = fundo };
        if (foraFecha) { veu.MouseDown += (_, _) => FecharCamada(); veu.MouseWheel += (_, _) => FecharCamada(); }
        _camada.Children.Add(veu);
        _camada.Children.Add(e);
        _camada.Visibility = Visibility.Visible;
        Anim.Chega(e, .3, 0);
        _fecharCamada = () => { fechou?.Invoke(); (antes as UIElement)?.Focus(); };
        foco.Dispatcher.BeginInvoke(new Action(() => foco.Focus()), DispatcherPriority.Input);
    }

    public void FecharCamada()
    {
        if (_fecharCamada is not { } f) return;
        _fecharCamada = null;
        _camada.Children.Clear();
        _camada.Visibility = Visibility.Collapsed;
        f();
    }

    // ---------- troca de tema ----------

    /// <summary>Guarda a imagem do tema atual. Depois da troca, chame o que ela devolve: o tema novo se espalha a partir do clique.</summary>
    public Action? Retratar()
    {
        double w = _raiz.ActualWidth, h = _raiz.ActualHeight;
        if (!Anim.Ligadas || !AVista || w < 1 || h < 1) return null;
        var de = _raiz.IsMouseOver ? Mouse.GetPosition(_raiz) : new Point(w / 2, h / 2);
        var tudo = new Rect(0, 0, w, h);
        var desenho = new DrawingVisual();
        using (var dc = desenho.RenderOpen()) dc.DrawRectangle(new VisualBrush(_raiz) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = tudo }, null, tudo);
        var dpi = VisualTreeHelper.GetDpi(this);
        var foto = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        foto.Render(desenho);
        return () =>
        {
            var furo = new EllipseGeometry(de, 0, 0);
            var antes = new Image { Source = foto, Stretch = Stretch.Fill, IsHitTestVisible = false, Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(tudo), furo) };
            _raiz.Children.Add(antes);
            double raio = new Vector(Math.Max(de.X, w - de.X), Math.Max(de.Y, h - de.Y)).Length;
            furo.Vai(EllipseGeometry.RadiusXProperty, 0, raio, .45, .1);
            furo.Vai(EllipseGeometry.RadiusYProperty, 0, raio, .45, .1, () => _raiz.Children.Remove(antes));
        };
    }

    // ---------- chamar atenção ----------

    [StructLayout(LayoutKind.Sequential)] private struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags, uCount, dwTimeout; }
    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FLASHWINFO info);

    /// <summary>Pisca o ícone na barra de tarefas até a janela ser olhada, sem roubar o foco.</summary>
    public void Chamar()
    {
        if (IsActive) return;
        const uint NaBarra = 2, AteOlhar = 12;
        var i = new FLASHWINFO { cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = new WindowInteropHelper(this).Handle, dwFlags = NaBarra | AteOlhar };
        FlashWindowEx(ref i);
    }

    // ---------- teclado ----------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_fecharCamada != null) FecharCamada();
            else (_tela as Tela)?.Voltar?.Invoke();
        }
        if (_fecharCamada != null || _tela is not Tela || Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.F)
        {
            e.Handled = true;
            if (Larga) { _listaLado?.Focar(); return; }
            if (Escutando) return;
            if (_tela is not HistoryView) ShowHistory();
            Dispatcher.BeginInvoke(new Action(() => (_tela as HistoryView)?.Buscar()), DispatcherPriority.Background);
        }
        else if (e.Key == Key.OemComma) { e.Handled = true; ShowSettings(); }
    }

    // ---------- janela ----------

    /// <summary>Encosta a janela no canto direito da tela, com a altura toda (sem cobrir a barra de tarefas).</summary>
    public void DockRight()
    {
        var area = SystemParameters.WorkArea;
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        Width = Math.Clamp(AppServices.Settings.WindowWidth, MinWidth, Math.Max(MinWidth, area.Width));
        Height = Math.Max(MinHeight, area.Height);
        Left = area.Right - Width;
        Top = area.Top;
    }

    private void OnStateChanged()
    {
        if (WindowState == WindowState.Maximized) FitMaximized();
        else _raiz.Margin = new Thickness(0);
        PintarMax();
        Vista();
        if (WindowState == WindowState.Minimized) App.Current.ScheduleTrim();
        else App.Current.TrazerEscuta(); // voltou pela barra de tarefas com a mini janela escutando
    }

    private void SaveBounds()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        if (!double.IsFinite(ActualWidth) || !double.IsFinite(ActualHeight) || !double.IsFinite(Left) || !double.IsFinite(Top)) return;
        var s = AppServices.Settings;
        s.WindowWidth = ActualWidth;
        s.WindowHeight = ActualHeight;
        s.WindowLeft = Left;
        s.WindowTop = Top;
        AppServices.SaveSettings();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SaveBounds();
        Audio.Previa.Parar(); // indo para a bandeja também: nada toca escondido
        if (!_forceClose)
        {
            // fechar a janela para a escuta que ela mostra: nada fica ouvindo escondido
            if (Escutando && App.Current.Chegando == null) Parar();
            if (App.Current.OnMainClosing()) { e.Cancel = true; return; }
        }
        (_tela as IDisposable)?.Dispose();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _tAviso.Stop(); _tCalma.Stop();
        Cena.Dispose();
        base.OnClosed(e);
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    // ---------- Maximizar sem cobrir a barra de tarefas ----------
    // Sem a borda do Windows (WindowChrome), a janela maximizada ocupa a tela inteira e passa por baixo
    // da barra de tarefas. O WM_GETMINMAXINFO limita o tamanho maximizado à área de trabalho do monitor,
    // e FitMaximized compensa o que ainda sobrar para fora dela.

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO { public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO && TryGetMonitor(hwnd, out var mon))
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.MaxPosition.X = mon.rcWork.Left - mon.rcMonitor.Left;
            mmi.MaxPosition.Y = mon.rcWork.Top - mon.rcMonitor.Top;
            mmi.MaxSize.X = mon.rcWork.Right - mon.rcWork.Left;
            mmi.MaxSize.Y = mon.rcWork.Bottom - mon.rcWork.Top;
            Marshal.StructureToPtr(mmi, lParam, true);
        }
        return IntPtr.Zero;
    }

    private static bool TryGetMonitor(IntPtr hwnd, out MONITORINFO info)
    {
        info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        return mon != IntPtr.Zero && GetMonitorInfo(mon, ref info);
    }

    /// <summary>Encaixa o conteúdo na área de trabalho: o que ficar para fora da tela vira margem.</summary>
    private void FitMaximized()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !TryGetMonitor(hwnd, out var mon) || !GetWindowRect(hwnd, out var r))
        {
            _raiz.Margin = new Thickness(0);
            return;
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
        _raiz.Margin = new Thickness(
            Math.Max(0, mon.rcWork.Left - r.Left) / sx,
            Math.Max(0, mon.rcWork.Top - r.Top) / sy,
            Math.Max(0, r.Right - mon.rcWork.Right) / sx,
            Math.Max(0, r.Bottom - mon.rcWork.Bottom) / sy);
    }
}
