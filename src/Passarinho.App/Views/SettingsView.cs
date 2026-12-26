using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Services;
using Passarinho.Core.Recognition;
using Passarinho.Core.Storage;

namespace Passarinho.App.Views;

/// <summary>Configurações. Tudo vale na hora, sem botão de salvar.</summary>
public sealed class SettingsView : FolhaView
{
    private static AppSettings S => AppServices.Settings;

    private readonly Grid _corpo = new() { MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel[] _secoes;
    private readonly DockPanel _rodape = new();

    // atalho
    private bool _gravando;
    private string? _erroAtalho;
    private readonly StackPanel _atalho = new();
    // reconhecimento
    private readonly TextBlock _modelo = Ui.Nota(""), _shazam = Ui.Nota("", "Text");
    private readonly Button _instalar, _status;
    // cor
    private Button? _amostra;
    private TextBox? _codigo;
    private TextBlock? _erroCor;
    private readonly DispatcherTimer _salvaCor = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public SettingsView(MainWindow main) : base(main, T("Configurações"))
    {
        Tocavel(T("Voltar à página inicial"), Main.ShowHome);
        _instalar = Ui.Botao("TeclaMenor", "IcoRepair", T("Reparar"), Main.OfferShazamInstall);
        _status = Ui.Botao("TeclaMenor", "IcoReset", T("Atualizar status"), () => { PintarServico(); Main.ShowToast(ShazamIoRecognizer.IsInstalled ? T("ShazamIO instalado.") : T("O ShazamIO ainda não está instalado.")); });
        _secoes = new[] { Escuta(), Janela(), Abrir(), Aparencia() };
        foreach (var s in _secoes) _corpo.Children.Add(s);

        var versao = Ui.Linha($"{AppInfo.Name} 0.7", 14, false, "Faint");
        var sobre = Ui.Pilha(versao, Ui.Linha(T("Uma criação da La.BUILD"), 12, false, "Faint").Em(0, 4)).Em(0, 0, 12);
        sobre.VerticalAlignment = VerticalAlignment.Center;
        var restaurar = Ui.Botao("TeclaMenor", "IcoReset", T("Restaurar padrões"), Restaurar);
        restaurar.VerticalAlignment = VerticalAlignment.Center;
        var apresenta = Ui.Botao("TeclaMenor", "IcoInfo", T("Ver apresentação"), () => Main.ShowIntro());
        var botoesFim = Ui.Pilha(apresenta, restaurar.Em(0, 8));
        apresenta.HorizontalAlignment = restaurar.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(botoesFim, Dock.Right);
        _rodape.Children.Add(botoesFim); _rodape.Children.Add(sobre);
        _rodape.HorizontalAlignment = HorizontalAlignment.Left;
        Rola.Content = Ui.Pilha(_corpo, _rodape.Em(0, 64));
        Children.Add(Rola.Na(1));

        AppServices.Isolation.Changed += Modelo;
        // gravar o atalho precisa ver as teclas antes de qualquer controle
        Main.PreviewKeyDown += Tecla;
        Main.PreviewMouseDown += Rato;
        _salvaCor.Tick += (_, _) => { _salvaCor.Stop(); AppServices.SaveSettings(); };
        PintarAtalho(); PintarServico(); Modelo();
    }

    public void MostrarVolume() => Dispatcher.BeginInvoke(new Action(() => _secoes[2].BringIntoView()), DispatcherPriority.Loaded);
    public double Rolagem { get => Rola.VerticalOffset; set => Dispatcher.BeginInvoke(new Action(() => Rola.ScrollToVerticalOffset(value)), DispatcherPriority.Loaded); }

    protected override void Arruma()
    {
        base.Arruma();
        double m = Margem, largura = Math.Min(1120, Principal - 2 * m);
        ((FrameworkElement)Rola.Content).Margin = new(m, 8, m - 10, Larga ? 56 : 24);
        _corpo.Width = _rodape.Width = largura;
        _corpo.ColumnDefinitions.Clear(); _corpo.RowDefinitions.Clear();
        for (int i = 0; i < 4; i++) _corpo.RowDefinitions.Add(new() { Height = GridLength.Auto });
        if (Larga) { _corpo.ColumnDefinitions.Add(new() { Width = Ui.Estrela() }); _corpo.ColumnDefinitions.Add(new() { Width = new(64) }); _corpo.ColumnDefinitions.Add(new() { Width = Ui.Estrela() }); }
        for (int i = 0; i < _secoes.Length; i++)
            if (Larga) _secoes[i].Na(i / 2, i % 2 * 2).Em(0, i > 1 ? 64 : 0); else _secoes[i].Na(i).Em(0, i > 0 ? 64 : 0);
    }

    // ---------- peças ----------

    private static StackPanel Secao(string nome, params FrameworkElement[] opcoes)
    {
        var p = new StackPanel();
        var t = Ui.Secao(nome).Em(0, 0, 0, 16);
        t.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetHeadingLevel(t, AutomationHeadingLevel.Level2);
        p.Children.Add(t);
        for (int i = 0; i < opcoes.Length; i++) p.Children.Add(opcoes[i].Em(0, i > 0 ? 32 : 0));
        return p;
    }

    /// <summary>Nome, explicação e, à direita ou embaixo, o controle.</summary>
    private static StackPanel Opcao(string nome, TextBlock? nota, FrameworkElement? direita = null, params FrameworkElement[] embaixo)
    {
        var titulo = Ui.Linha(nome, 16, true);
        titulo.TextWrapping = TextWrapping.Wrap;
        var texto = Ui.Pilha(titulo);
        if (nota != null) texto.Children.Add(nota.Em(0, 4));
        var p = new StackPanel();
        if (direita == null) p.Children.Add(texto);
        else
        {
            var d = new DockPanel();
            direita.VerticalAlignment = VerticalAlignment.Center;
            direita.Margin = new(16, 0, 0, 0);
            DockPanel.SetDock(direita, Dock.Right);
            d.Children.Add(direita); d.Children.Add(texto);
            texto.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(d);
        }
        foreach (var e in embaixo) p.Children.Add(e);
        return p;
    }

    private static CheckBox Chave(string nome, bool ligada, Action<bool> mudou, bool pode = true)
    {
        var c = new CheckBox { Style = Ui.Rec<Style>("Switch"), IsChecked = ligada, IsEnabled = pode };
        AutomationProperties.SetName(c, nome);
        c.Click += (_, _) => { mudou(c.IsChecked == true); AppServices.SaveSettings(); };
        return c;
    }

    private static RadioButton Radio(string grupo, string nome, string? nota, bool marcado, Action faz)
    {
        var t = Ui.Linha(nome);
        t.TextWrapping = TextWrapping.Wrap;
        var r = new RadioButton { Style = Ui.Rec<Style>("Radio"), GroupName = grupo, IsChecked = marcado, Content = nota == null ? t : Ui.Pilha(t, Ui.Nota(nota).Em(0, 2)) };
        AutomationProperties.SetName(r, nome);
        r.Checked += (_, _) => faz();
        return r;
    }

    private static TextBlock ComLink(string texto, string link, string url)
    {
        var t = Ui.Nota(texto + " ");
        var h = new Hyperlink(new Run(link)) { Foreground = Ui.Cor("Accent") };
        h.Click += (_, _) => AppServices.OpenUrl(url);
        t.Inlines.Add(h);
        return t;
    }

    // ---------- escuta e reconhecimento ----------

    private StackPanel Escuta()
    {
        var itens = new List<FrameworkElement>
        {
            Opcao(T("Tempo de escuta"), null, null, Segmentos.Tempo().Em(0, 16)),
            Opcao(T("Separar a voz da música"), _modelo, Chave(T("Separar a voz da música"), S.IsolateMusic, v =>
            {
                S.IsolateMusic = v;
                if (v) AppServices.Isolation.EnsureDownloadStarted();
                Modelo();
            })),
        };

        var botoes = new WrapPanel { Margin = new(0, 16, 0, 0) };
        botoes.Children.Add(_instalar.Em(0, 0, 8, 8));
        botoes.Children.Add(_status.Em(0, 0, 0, 8));
        var extras = new List<FrameworkElement>();
        extras.Add(_shazam.Em(0, 8));
        extras.Add(botoes);
        itens.Add(Opcao("ShazamIO", Ui.Nota(T("Biblioteca não oficial do Shazam, sem conta nem chave. Precisa de internet.")), null, extras.ToArray()));
        return Secao(T("Escuta"), itens.ToArray());
    }

    private void PintarServico()
    {
        bool tem = ShazamIoRecognizer.IsInstalled;
        _shazam.Text = tem ? T("Instalado") : T("Não instalado. Clique em Instalar, aguarde o instalador e atualize o status.");
        _shazam.Foreground = Ui.Cor(tem ? "Text" : "Danger");
        Ui.Renomear(_instalar, tem ? T("Reparar") : T("Instalar"));
        _status.Visibility = tem ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Modelo() => Dispatcher.BeginInvoke(new Action(() =>
    {
        var iso = AppServices.Isolation;
        _modelo.Text = !S.IsolateMusic ? T("Vídeos com voz por cima falham mais.") : iso.State switch
        {
            IsolationState.Ready => T("Se não achar, tenta só com a música."),
            IsolationState.Downloading => F($"Baixando o modelo… {iso.DownloadProgress:P0}"),
            IsolationState.Failed => T("Não consegui baixar o modelo: ") + iso.LastError,
            _ => T("Baixa um modelo de 66 MB na primeira vez."),
        };
    }));

    // ---------- janela e atalho ----------

    private StackPanel Janela()
    {
        void Modo(CloseBehavior b)
        {
            S.CloseBehavior = b;
            AppServices.SaveSettings();
            _gravando = false;
            _erroAtalho = App.Current.ApplyWindowMode();
            PintarAtalho();
        }
        bool band = S.CloseBehavior == CloseBehavior.Tray;
        var titulo = Ui.Linha(T("Ao clicar em fechar"), 16, true).Em(0, 0, 0, 4);
        return Secao(T("Janela"),
            Ui.Pilha(titulo,
                Radio("fechar", F($"Encerrar o {AppInfo.Name}"), null, !band, () => Modo(CloseBehavior.Quit)),
                Radio("fechar", T("Continuar na bandeja do sistema"), T("Fica aberto, escondido perto do relógio."), band, () => Modo(CloseBehavior.Tray))),
            _atalho,
            Opcao(T("Iniciar com o Windows"), null, Chave(T("Iniciar com o Windows"), S.StartWithWindows, v => { S.StartWithWindows = v; StartupService.Apply(v); })));
    }

    private void PintarAtalho()
    {
        bool band = S.CloseBehavior == CloseBehavior.Tray;
        var baixo = new List<FrameworkElement>();
        if (_gravando)
        {
            var aviso = Ui.Nota(T("Aperte a combinação nova, uma tecla extra (F13 a F24, mídia) ou um botão lateral do mouse. Esc cancela."), "Text");
            baixo.Add(new Border { Background = Ui.Cor("Poco"), BorderBrush = Ui.Cor("Accent"), BorderThickness = new(2), CornerRadius = Ui.Rec<CornerRadius>("RSeg"), Padding = new(16, 12, 16, 12), Margin = new(0, 16, 0, 0), Child = aviso });
        }
        else
        {
            var teclas = new WrapPanel { Margin = new(0, 16, 0, 0), Opacity = band ? 1 : .5 };
            foreach (var k in S.Shortcut.Parts())
                teclas.Children.Add(new Peca { Style = Ui.Rec<Style>("Key"), Child = Ui.Linha(k, 14, true) });
            baixo.Add(teclas);
        }
        if (!string.IsNullOrEmpty(_erroAtalho)) baixo.Add(Ui.Nota(_erroAtalho, "Danger").Em(0, 8));
        if (band && !_gravando && S.Shortcut.Kind == ShortcutKind.MouseButton)
            baixo.Add(Ui.Nota(F($"Enquanto o {AppInfo.Name} estiver na bandeja, esse botão deixa de voltar ou avançar página no navegador.")).Em(0, 8));
        var muda = band ? Ui.Botao("TeclaMenor", _gravando ? "IcoClose" : "IcoEdit", _gravando ? T("Cancelar") : T("Alterar"), Gravar) : null;
        bool foco = _atalho.IsKeyboardFocusWithin;
        _atalho.Children.Clear();
        _atalho.Children.Add(Opcao(T("Atalho para escutar"), Ui.Nota(band ? T("Abre a mini janela e já escuta o PC inteiro.") : F($"Funciona quando o {AppInfo.Name} continua na bandeja.")), muda, baixo.ToArray()));
        if (foco) muda?.Focus();
    }

    private void Gravar()
    {
        _gravando = !_gravando;
        _erroAtalho = null;
        if (_gravando) App.Current.Hotkey.Disable(); // senão o atalho atual dispara enquanto grava o novo
        else _erroAtalho = App.Current.ApplyWindowMode();
        PintarAtalho();
    }

    private void Tecla(object sender, KeyEventArgs e)
    {
        if (!_gravando) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { Gravar(); return; }
        if (HotkeyService.Describe(key) is not { } k) return; // só modificador por enquanto
        var mods = Keyboard.Modifiers;
        string nome = key.ToString();
        bool extra = key is >= Key.F1 and <= Key.F24 || nome.StartsWith("Media") || nome.StartsWith("Volume") || nome.StartsWith("Browser") || nome.StartsWith("Launch");
        if (mods == ModifierKeys.None && !extra)
        {
            _erroAtalho = T("Use junto com Ctrl, Alt ou Shift, ou escolha uma tecla extra (F13 a F24, mídia) ou um botão lateral do mouse.");
            PintarAtalho();
            return;
        }
        Gravou(new Shortcut
        {
            Kind = ShortcutKind.Keyboard,
            Ctrl = mods.HasFlag(ModifierKeys.Control),
            Shift = mods.HasFlag(ModifierKeys.Shift),
            Alt = mods.HasFlag(ModifierKeys.Alt),
            Win = mods.HasFlag(ModifierKeys.Windows),
            VirtualKey = k.vk,
            KeyName = k.name,
        });
    }

    private void Rato(object sender, MouseButtonEventArgs e)
    {
        if (!_gravando || e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2)) return;
        e.Handled = true;
        Gravou(new Shortcut { Kind = ShortcutKind.MouseButton, MouseButton = e.ChangedButton == MouseButton.XButton1 ? 1 : 2, Ctrl = false, Shift = false });
    }

    private void Gravou(Shortcut novo)
    {
        S.Shortcut = novo;
        _gravando = false;
        AppServices.SaveSettings();
        _erroAtalho = App.Current.ApplyWindowMode();
        PintarAtalho();
        if (_erroAtalho == null) Main.ShowToast(F($"Atalho novo: {novo.Describe()}"));
    }

    // ---------- abrir resultados ----------

    private static StackPanel Abrir()
    {
        bool ytm = ExternalApps.YtmRsPath != null, spotify = ExternalApps.SpotifyInstalled;
        static TextBlock? Falta(bool tem) => tem ? null : Ui.Nota(T("Não encontrado. Abre no site."));
        return Secao(T("Resultados"),
            new VolumeDoTrecho(),
            Opcao(T("Spotify no app"), Falta(spotify), Chave(T("Abrir o Spotify no app"), spotify && S.OpenSpotifyInApp, v => S.OpenSpotifyInApp = v, spotify)),
            Opcao(T("YouTube Music no ytm-rs"), Falta(ytm), Chave(T("Abrir o YouTube Music no ytm-rs"), ytm && S.OpenYouTubeMusicInYtmRs, v => S.OpenYouTubeMusicInYtmRs = v, ytm)));
    }

    // ---------- aparência ----------

    /// <summary>Salva e refaz a janela, com os materiais e os textos novos, depois que a peça do seletor correr.</summary>
    private static void Refazer()
    {
        AppServices.SaveSettings();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Anim.Ligadas ? 200 : 1) };
        t.Tick += (_, _) => { t.Stop(); App.Current.ApplyThemeLive(S.Theme); };
        t.Start();
    }

    private Segmentos Idiomas()
    {
        string[] codigos = { "auto", "pt", "en" };
        int atual = Math.Max(0, Array.IndexOf(codigos, S.Idioma));
        Segmentos? lista = null;
        // cada idioma com o próprio nome, para quem não lê o que está na tela
        return lista = new Segmentos(T("Idioma"), new[] { (T("Automático"), 1.0, (string?)T("Usa o idioma do Windows")), ("Português", 1.0, null), ("English", 1.0, null) }, atual, i =>
        {
            if (AppServices.Listener.IsListening)
            {
                Main.ShowToast(T("Dá para trocar o idioma quando a escuta terminar."));
                lista!.Marcar(atual);
                return;
            }
            S.Idioma = codigos[i];
            Idioma.Aplicar(S.Idioma);
            Refazer();
        });
    }

    private StackPanel Aparencia()
    {
        int atual = Array.IndexOf(ThemeService.Names, ThemeService.Current);
        Segmentos? temas = null;
        temas = new Segmentos(T("Tema"), ThemeService.Names.Select(n => (n, 1.0, (string?)null)).ToList(), atual, i =>
        {
            var novo = ThemeService.Names[i];
            if (AppServices.Listener.IsListening)
            {
                Main.ShowToast(T("Dá para trocar o tema quando a escuta terminar."));
                temas!.Marcar(atual);
                return;
            }
            S.Theme = novo;
            Refazer();
        });
        var itens = new List<FrameworkElement> { Opcao(T("Tema"), null, null, temas.Em(0, 16)) };
        if (ThemeService.IsMinimum) itens.Add(CorLivre());
        itens.Add(Opcao(T("Idioma"), null, null, Idiomas().Em(0, 16)));
        return Secao(T("Aparência"), itens.ToArray());
    }

    private StackPanel CorLivre()
    {
        _amostra = Ui.Botao("Amostra", new Grid(), T("Escolher a cor no espectro"), AbrirDisco);
        _amostra.ToolTip = T("Escolher no espectro");
        _codigo = new TextBox { Style = Ui.Rec<Style>("Field"), Width = 136, Padding = new(28, 0, 8, 0), MaxLength = 7, CharacterCasing = CharacterCasing.Upper };
        AutomationProperties.SetName(_codigo, T("Código RGB da cor"));
        var jogo = Ui.Linha("#", 16, false, "TextSoft").Em(14);
        jogo.VerticalAlignment = VerticalAlignment.Center; jogo.IsHitTestVisible = false;
        var campo = new Grid { Margin = new(12, 0, 0, 0) };
        campo.Children.Add(_codigo); campo.Children.Add(jogo);
        var linha = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 16, 0, 0) };
        linha.Children.Add(_amostra); linha.Children.Add(campo);
        _erroCor = Ui.Nota("", "Danger").Em(0, 8);
        _erroCor.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(_erroCor, AutomationLiveSetting.Assertive);

        // a cor muda enquanto se digita; código errado mantém a última que valeu
        _codigo.TextChanged += (_, _) => { if (_codigo.IsKeyboardFocused && _codigo.Text.Trim('#', ' ').Length == 6 && ThemeService.LerCor(_codigo.Text) is { } h) MudarCor(h, false); };
        _codigo.LostKeyboardFocus += (_, _) => Conferir();
        _codigo.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Conferir(); e.Handled = true; } };
        PintarCampo(true);
        return Opcao(T("Cor"), Ui.Nota(T("Muda a linha de luz e a aura.")), null, linha, _erroCor);
    }

    private static string CorAtual => ThemeService.LerCor(S.MinimumColor) ?? ThemeService.CorPadrao;

    private void Conferir()
    {
        if (ThemeService.LerCor(_codigo!.Text) is { } h) { MudarCor(h, true); return; }
        _codigo.BorderBrush = Ui.Cor("Danger");
        _erroCor!.Text = T("Esse código não vale. Use seis caracteres, de 0 a 9 e de A a F, como FF9900.");
        _erroCor.Visibility = Visibility.Visible;
    }

    private void MudarCor(string h, bool campo)
    {
        if (h != S.MinimumColor)
        {
            S.MinimumColor = h;
            _salvaCor.Stop(); _salvaCor.Start(); // girando o disco a cor muda sem parar: grava quando assentar
            App.Current.PintarCor();
        }
        PintarCampo(campo);
    }

    private void PintarCampo(bool campo)
    {
        _amostra!.Background = Tinta.Lisa("#" + CorAtual);
        if (campo) _codigo!.Text = CorAtual;
        _codigo!.BorderBrush = Ui.Cor("BuscaFio");
        _erroCor!.Visibility = Visibility.Collapsed;
    }

    /// <summary>Embaixo da amostra se couber; senão em cima. Nunca sai da janela.</summary>
    private void AbrirDisco()
    {
        var disco = new DiscoDeCor(CorAtual, h => MudarCor(h, true)) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        disco.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        double l = disco.DesiredSize.Width, a = disco.DesiredSize.Height;
        var p = _amostra!.TranslatePoint(new(0, 0), Main.Raiz);
        double y = p.Y + 44 + 12 + a < H - 8 ? p.Y + 44 + 12 : p.Y - 12 - a;
        disco.Margin = new(Math.Max(8, Math.Min(p.X - 8, W - l - 8)), Math.Max(8, Math.Min(y, H - a - 8)), 0, 0);
        Main.AbrirCamada(disco, Brushes.Transparent, disco.Foco, null, foraFecha: true);
    }

    // ---------- geral ----------

    private void Restaurar() => Main.Perguntar(T("Restaurar os padrões?"),
        T("Todas as configurações voltam ao padrão. As músicas encontradas continuam") + ".", T("Restaurar"), () =>
    {
        var novo = new AppSettings
        {
            WindowWidth = S.WindowWidth,
            WindowHeight = S.WindowHeight,
            WindowLeft = S.WindowLeft,
            WindowTop = S.WindowTop,
            ViuApresentacao = S.ViuApresentacao,
            ViuVolume = S.ViuVolume,
        };
        if (AppServices.Listener.IsListening) novo.Theme = S.Theme; // o tema não troca no meio de uma escuta
        foreach (var p in typeof(AppSettings).GetProperties()) if (p.CanWrite) p.SetValue(S, p.GetValue(novo));
        AppServices.SaveSettings();
        StartupService.Apply(false);
        _gravando = false;
        App.Current.ApplyWindowMode();
        Idioma.Aplicar(S.Idioma);
        App.Current.ApplyThemeLive(S.Theme);
        Main.ShowToast(T("Configurações restauradas."));
    });

    public override void Dispose()
    {
        AppServices.Isolation.Changed -= Modelo;
        Main.PreviewKeyDown -= Tecla;
        Main.PreviewMouseDown -= Rato;
        if (_salvaCor.IsEnabled) { _salvaCor.Stop(); AppServices.SaveSettings(); }
        if (_gravando) { _gravando = false; App.Current.ApplyWindowMode(); }
    }
}
