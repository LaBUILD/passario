using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Services;
using Passarinho.App.Views;
using Passarinho.Core.Recognition;
using Passarinho.Core.Storage;

namespace Passarinho.App;

// Fotografa todas as telas do app, com dados de teste numa pasta própria e as janelas fora da área visível.
// Uso: tests\Retrato\retratar.ps1 [-Tema Waves] [-Parte estreita|larga|mini|uso]
public partial class App
{
    private static string _pasta = "";

    partial void Retratar(string[] args, ref bool tomou)
    {
        if (args.Length < 2 || args[0] != "--retrato") return;
        tomou = true;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _pasta = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(_pasta);
        DispatcherUnhandledException += (_, e) => { e.Handled = true; Diga("ERRO " + e.Exception); };
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            try { if (args.Length > 3 && args[3] == "uso") await Uso(args[2]); else if (args.Length > 3 && args[3] == "apresentacao") await Apresentacao(args[2]); else await Tudo(args.Length > 2 ? args[2].Split(',') : ThemeService.Names, args.Length > 3 ? args[3] : ""); }
            catch (Exception ex) { Diga("ERRO " + ex); }
            Diga("fim");
            Shutdown();
        }));
    }

    private static void Diga(string s) => File.AppendAllText(Path.Combine(_pasta, "retrato.txt"), s + "\n");
    private static Task Espera(double s) => Task.Delay(TimeSpan.FromSeconds(s));

    private static RecognitionResult M(string t, string a, string al, string? ano, string arte, DateTime em, double seg, bool voz = false) => new()
    { Title = t, Artist = a, Album = al, Year = ano, CoverUrl = new Uri(Path.Combine(AppContext.BaseDirectory, "capas", arte)).AbsoluteUri, FoundAt = em, SecondsToFind = seg, UsedSeparation = voz, Provider = "ShazamIO" };

    private static readonly DateTime Hoje = DateTime.Today.AddHours(12);
    private static readonly RecognitionResult[] Musicas =
    {
        M("Janela Aberta", "Os Exemplos", "Tarde de Sábado", "2024", "1.png", Hoje.AddMinutes(14), 13, true),
        M("Paper Lanterns on the Water", "The Sample Set", "Night Market (Deluxe Edition)", "2023", "2.png", Hoje.AddMinutes(-90), 6),
        M("Maré Baixa", "Ana Exemplo", "Litoral", "2022", "3.png", Hoje.AddDays(-1).AddHours(8), 11),
        M("Relógio de Sol", "Banda Fictícia", "Quintal", "2021", "4.png", Hoje.AddDays(-1).AddHours(6), 8),
        M("Second Floor", "Demo Choir", "Demo Choir", "2020", "5.png", Hoje.AddDays(-4), 9),
        M("volta pra casa", "Trio Teste, João Modelo & Maria Amostra", "<ida/volta>", "2019", "6.png", Hoje.AddDays(-6), 21),
        M("Slow Elevator", "Placeholder Club", "Slow Elevator - Single", "2025", "7.png", Hoje.AddDays(-12), 6),
        M("Cartão-Postal", "Os Figurantes", "Selo", "2018", "8.png", Hoje.AddDays(-22), 7),
    };

    /// <summary>Põe a escuta num estado, sem escutar nada de verdade.</summary>
    private static void Finge(ListenPhase fase, double seg, bool ouvindo = true, bool quieto = false, bool mini = false, params Tentativa[] tent)
    {
        var l = AppServices.Listener;
        void P(string n, object? v) => typeof(Listener).GetProperty(n)!.GetSetMethod(true)!.Invoke(l, new[] { v });
        P("IsListening", ouvindo); P("Fase", fase); P("Silencio", quieto);
        l.NaMini = mini;
        l.Tentativas.Clear(); l.Tentativas.AddRange(tent);
        var campo = typeof(Listener).GetField("_relogio", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var r = new System.Diagnostics.Stopwatch();
        typeof(System.Diagnostics.Stopwatch).GetField("_elapsed", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(r, (long)(seg * System.Diagnostics.Stopwatch.Frequency));
        campo.SetValue(l, r);
        // um som de mentira: graves e médios, para a cena ter o que desenhar
        var som = new float[48000 / 2 * 2];
        for (int i = 0; i < som.Length / 2; i++) som[2 * i] = som[2 * i + 1] = quieto ? 0 : (float)(.3 * Math.Sin(i * .012) + .15 * Math.Sin(i * .06) + .08 * Math.Sin(i * .3) + .04 * Math.Sin(i * .9));
        l.Ouvido.Ouvir(som, 2);
    }

    private static void Foto(Window w, string nome)
    {
        var v = (FrameworkElement)w.Content;
        double e = 1;
        var r = new RenderTargetBitmap((int)(w.ActualWidth * e), (int)(w.ActualHeight * e), 96 * e, 96 * e, PixelFormats.Pbgra32);
        r.Render(v);
        // na janela real, o WPF deixa #0D0B0C transparente: a cena não pode usar essa cor (sobra um ou outro ponto das bordas do texto)
        var px = new uint[r.PixelWidth * r.PixelHeight];
        r.CopyPixels(px, r.PixelWidth * 4, 0);
        int furos = px.Count(c => c == 0xFF0D0B0C);
        if (furos > 60) Confere("cena sem a cor transparente", false, $"{nome}: {furos}");
        var p = new PngBitmapEncoder();
        p.Frames.Add(BitmapFrame.Create(r));
        using var f = File.Create(Path.Combine(_pasta, nome + ".png"));
        p.Save(f);
    }

    private static void Confere(string nome, bool ok, object? detalhe = null) => Diga($"{(ok ? "OK    " : "FALHOU")} {nome} {detalhe}");
    private static IEnumerable<T> Dentro<T>(DependencyObject e) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(e); i++)
        {
            var f = VisualTreeHelper.GetChild(e, i);
            if (f is T t) yield return t;
            foreach (var d in Dentro<T>(f)) yield return d;
        }
    }
    /// <summary>O idioma do teste: -Idioma en no retratar.ps1. Sem ele, português.</summary>
    private static void Falar() => Idioma.Aplicar(AppServices.Settings.Idioma = Environment.GetEnvironmentVariable("RETRATO_IDIOMA") ?? "pt");
    private static void Clica(DependencyObject onde, string nome)
    {
        var b = Dentro<System.Windows.Controls.Button>(onde).First(x => x.IsVisible && System.Windows.Automation.AutomationProperties.GetName(x).StartsWith(nome));
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    /// <summary>
    /// Usa o app como uma pessoa usaria, clicando nos botões. A escuta é de verdade, mas para antes dos 5 s da primeira consulta:
    /// nenhum som do PC sai daqui. A mini janela aparece por um instante no canto da tela.
    /// </summary>
    private async Task Uso(string tema)
    {
        var dados = Path.Combine(_pasta, "dados");
        if (Directory.Exists(dados)) Directory.Delete(dados, true);
        AppServices.Init(new JsonStore(dados)); Falar();
        var s = AppServices.Settings; var l = AppServices.Listener;
        s.IsolateMusic = false;
        AppServices.History.Items.AddRange(Musicas);
        l.Finished += Terminou;
        ThemeService.Apply(tema); s.Theme = tema;
        // o teste toca trechos de verdade: o app fica em 5 % no misturador, nunca em 100 %
        new NAudio.CoreAudioApi.MMDeviceEnumerator().GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Console).AudioSessionManager.SimpleAudioVolume.Volume = .05f;
        var m = _main = new MainWindow { ShowActivated = false, ShowInTaskbar = false };
        m.Width = 1120; m.Height = 740; m.Left = -5000; m.Top = 0;
        m.Show(); m.Width = 1120; m.Height = 740;
        await Espera(.4); Confere("abre desligado", m.Aberta is HomeView && !global::Passarinho.App.MainWindow.Ligado);
        await Espera(1.8); Confere("liga sozinho", global::Passarinho.App.MainWindow.Ligado);

        var eu = System.Diagnostics.Process.GetCurrentProcess();
        async Task Mede(string nome)
        {
            eu.Refresh(); var cpu = eu.TotalProcessorTime; int q = m.Cena.Quadros; var r = System.Diagnostics.Stopwatch.StartNew();
            await Espera(3.2);
            eu.Refresh(); double seg = r.Elapsed.TotalSeconds;
            Diga($"       {nome}: {(m.Cena.Quadros - q) / seg:0} quadros/s, {(eu.TotalProcessorTime - cpu).TotalSeconds / seg * 100:0} % de um núcleo da CPU, {eu.WorkingSet64 >> 20} MB");
        }
        await Mede("em espera");
        Clica(m, F($"Escutar {T("o PC inteiro")}")); await Espera(.6);
        Confere("clicar no núcleo escuta", m.Aberta is ListeningView && l.IsListening, l.Erro);
        await Mede("escutando");
        Clica(m, T("Parar de escutar")); await Espera(1);
        Confere("parar volta ao início", m.Aberta is HomeView && !l.IsListening && l.Tentativas.Count == 0);

        Clica(m, F($"Escutar {T("o PC inteiro")}")); await Espera(1);
        m.ShowSettings(); Confere("configurações esperam a escuta", m.Aberta is ListeningView);
        Encolher(); await Espera(.9);
        Confere("encolher não para a escuta", l.IsListening && l.NaMini && _mini?.IsVisible == true && m.WindowState == WindowState.Minimized);
        ShowMain(); await Espera(.8);
        Confere("a janela traz a escuta de volta", l.IsListening && !l.NaMini && m.Aberta is ListeningView && _mini?.IsVisible == false, $"{l.Segundos:0.0} s");
        m.Parar(); await Espera(1);
        Confere("para de novo", !l.IsListening && m.Aberta is HomeView);

        var h = AppServices.History.Items;
        m.ShowResult(h[2]); await Espera(.8);
        Confere("recém-encontrada aparece sem os botões", !Dentro<System.Windows.Controls.Button>(m).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == T("Ouvir um trecho")));
        m.ShowResultFromHistory(h[2]); await Espera(.8);
        Clica(m, T("Próxima música da lista")); await Espera(.6);
        Confere("próxima da lista", ((ResultView)m.Aberta).Musica == h[3]);
        Clica(m, T("Música anterior da lista")); await Espera(.6);
        Confere("anterior da lista", ((ResultView)m.Aberta).Musica == h[2]);
        Clica(m, T("Ouvir um trecho")); await Espera(.2);
        Clica(m, T("Próxima música da lista")); await Espera(.6);
        Confere("passar tocando continua tocando", Passarinho.App.Audio.Previa.Ativa || Dentro<System.Windows.Controls.Button>(m).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == T("Parar o trecho")));
        Passarinho.App.Audio.Previa.Parar();
        m.ShowResultFromHistory(h[2]); await Espera(.8);
        double Play() { var b = Dentro<System.Windows.Controls.Button>(m).Single(x => System.Windows.Automation.AutomationProperties.GetName(x) == T("Ouvir um trecho")); return b.TranslatePoint(new(b.ActualWidth / 2, 0), m).X / m.ActualWidth; }
        double largo = Play(); m.Width = 420; await Espera(.5);
        double estreito = Play(); m.Width = 1120; await Espera(.5);
        double Meio() { var a = Dentro<System.Windows.Controls.Button>(m).First(x => System.Windows.Automation.AutomationProperties.GetName(x).StartsWith("Spotify")); return a.TranslatePoint(new(a.ActualWidth / 2, 0), m).X / m.ActualWidth; }
        Confere("play no meio dos apps, larga e estreita", Math.Abs(largo - Meio()) < .01 && Math.Abs(estreito - .5) < .03 && Math.Abs(Play() - largo) < .01, $"{largo:0.00} {estreito:0.00}");
        Clica(m, T("Apagar música")); await Espera(.5);
        Confere("apagar do histórico", h.Count == 7);
        Clica(m, T("Desfazer")); await Espera(.4);
        Confere("desfazer devolve no lugar", h.Count == 8 && h.Select(x => x.Title).SequenceEqual(Musicas.Select(x => x.Title)));

        var busca = Dentro<System.Windows.Controls.TextBox>(m).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == T("Procurar nas encontradas"));
        int Linhas() => Dentro<System.Windows.Controls.ItemsControl>(m).First(x => x.IsVisible && x.ItemsSource != null).Items.OfType<RecognitionResult>().Count();
        busca.Text = "tambien"; await Espera(.3);
        Confere("busca sem acento", Linhas() == 1);
        busca.Text = ""; await Espera(.3); Confere("busca vazia mostra tudo", Linhas() == 8);

        object Priv(object? o, Type t, string nome) => t.GetField(nome, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)!.GetValue(o)!;
        var trechos = (System.Collections.Generic.List<(RecognitionResult R, Task<byte[]?> T)>)Priv(null, typeof(Previa), "_trechos");
        m.ShowHome(); await Espera(.3);
        trechos.Clear(); m.Width = 420; await Espera(.5); m.ShowHistory(); await Espera(12);
        int prontos = trechos.Count(x => x.T.IsCompletedSuccessfully && x.T.Result != null);
        Confere("abrir a lista baixa os trechos", prontos >= 7, $"{prontos} de {h.Count}");
        Clica(m, T("Voltar à página inicial")); await Espera(.6);
        Confere("núcleo das encontradas volta ao início", m.Aberta is HomeView && !l.IsListening);
        m.ShowSettings(); await Espera(.6); Clica(m, T("Voltar à página inicial")); await Espera(.6);
        Confere("núcleo das configurações volta ao início", m.Aberta is HomeView && !l.IsListening);
        s.ViuVolume = false; trechos.Clear(); m.ShowResultFromHistory(h[3]); await Espera(6);
        Confere("abrir uma música baixa ela, a anterior e a próxima", new[] { h[2], h[3], h[4] }.All(r => trechos.Any(x => x.R == r && x.T.IsCompletedSuccessfully)), string.Join(" | ", new[] { h[2], h[3], h[4] }.Select(r => r.Title + " " + string.Join(",", trechos.Where(x => x.R == r).Select(x => x.T.Status + " " + x.T.Exception?.InnerException?.Message)))));
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        Clica(m, T("Ouvir um trecho"));
        while (typeof(Previa).GetField("_audio", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null) == null && relogio.ElapsedMilliseconds < 5000) await Espera(.02);
        await Espera(1.5);
        Confere("play é na hora e toca", Previa.Ativa && relogio.ElapsedMilliseconds < 2500, $"{relogio.ElapsedMilliseconds - 1500} ms");
        Foto(m, "uso-aviso-volume");
        Confere("primeiro play avisa do volume", s.ViuVolume && Dentro<System.Windows.Controls.TextBlock>(m).Any(t => t.IsVisible && t.Text == F($"Trecho a {50}% do volume.")));
        Clica(m, T("Ajustar")); await Espera(1);
        Confere("ajustar abre a barra e para o trecho", m.Aberta is SettingsView && !Previa.Ativa && Dentro<VolumeDoTrecho>(m).Single() is var vt && vt.TranslatePoint(new Point(0, vt.ActualHeight), m).Y < m.ActualHeight && vt.TranslatePoint(default, m).Y > 0);
        Foto(m, "uso-volume-config");
        m.Width = 1120; await Espera(.5);

        // apontar durante a escuta: o "parar" nasce pronto, sem a logo no meio do caminho
        double[] Cena(string campo) => (double[])Priv(m.Cena, m.Cena.GetType(), campo);
        m.ShowHome(); await Espera(.3); Clica(m, F($"Escutar {T("o PC inteiro")}")); await Espera(2);
        m.Cena.Alvo(Andamento.Humor(true));
        Confere("apontar mostra o parar, não a logo", Cena("_p")[10] == 1, $"ícone {Cena("_p")[9]:0.00}");
        await Espera(.1); m.Cena.Alvo(Andamento.Humor(false));
        Confere("sair apaga o parar sem virar logo", Cena("_a")[10] == 1 && Cena("_a")[9] == 0);
        m.Parar(); await Espera(1);
        m.ShowSettings(); await Espera(.6);

        // idioma: troca na hora, fica salvo, e volta
        var falava = s.Idioma; var outroIdioma = falava == "en" ? "Português" : "English";
        void Escolhe(string nome) => Dentro<System.Windows.Controls.RadioButton>(m).First(r => System.Windows.Automation.AutomationProperties.GetName(r) == nome).IsChecked = true;
        Escolhe(outroIdioma); await Espera(1.2);
        Confere("trocar o idioma muda a janela na hora", m.Aberta is SettingsView && Dentro<Letra>(m).Any(t => t.Texto == (falava == "en" ? "Configurações" : "Settings")) && File.ReadAllText(Path.Combine(dados, "configuracoes.json")).Contains($"\"Idioma\": \"{(falava == "en" ? "pt" : "en")}\""));
        Escolhe(falava == "en" ? "English" : "Português"); await Espera(1.2);
        Confere("e volta", s.Idioma == falava && Dentro<Letra>(m).Any(t => t.Texto == (falava == "en" ? "Settings" : "Configurações")));

        // apresentação: escolhe o tema, mais três passos, volta e termina
        m.ShowIntro(); await Espera(.6);
        foreach (var escolha in new[] { "Horizon", tema })
        {
            Dentro<System.Windows.Controls.RadioButton>(m).First(r => System.Windows.Automation.AutomationProperties.GetName(r) == T("Tema ") + escolha).IsChecked = true;
            await Espera(1);
            Confere("escolher o tema na apresentação: " + escolha, ThemeService.Current == escolha && s.Theme == escolha && m.Aberta is IntroView);
        }
        Confere("o retrato do tema antigo sai depois da troca", m.Raiz.Children.Count == 7);
        Clica(m, F($"Usar o {tema}")); await Espera(.6); Clica(m, T("Continuar")); await Espera(.6);
        var barra = Dentro<System.Windows.Controls.Slider>(m).Single();
        barra.Value = 30; await Espera(.6);
        Confere("mexer na barra salva e toca a amostra", s.VolumeTrecho == 30 && File.ReadAllText(Path.Combine(dados, "configuracoes.json")).Contains("\"VolumeTrecho\": 30") && Previa.Ativa);
        await Espera(1.6); Confere("a amostra para sozinha", !Previa.Ativa);
        Clica(m, T("Continuar")); await Espera(.6);
        Confere("apresentação chega ao último passo", m.Aberta is IntroView && Dentro<System.Windows.Controls.Button>(m).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == T("Ativar o atalho")));
        Clica(m, T("Voltar")); await Espera(.6); Clica(m, T("Pular apresentação")); await Espera(.6);
        Confere("pular termina a apresentação", m.Aberta is HomeView && s.ViuApresentacao);

        // favoritas: marcar, filtrar, setas só entre elas e Limpar não apaga
        m.ShowResultFromHistory(h[1]); await Espera(.6); Clica(m, T("Favoritar")); await Espera(.3);
        m.ShowResultFromHistory(h[4]); await Espera(.6); Clica(m, T("Favoritar")); await Espera(.3);
        Confere("favoritar fica salvo", h[1].Favorita && h[4].Favorita && File.ReadAllText(Path.Combine(dados, "historico.json")).Contains("\"Favorita\": true"));
        Clica(m, T("Mostrar só as favoritas")); await Espera(.3);
        Confere("filtro mostra só as favoritas", Linhas() == 2);
        m.ShowResultFromHistory(h[1]); await Espera(.6); Clica(m, T("Próxima música da lista")); await Espera(.6);
        Confere("setas andam entre as favoritas", ((ResultView)m.Aberta).Musica == h[4]);
        var favoritas = h.Where(x => x.Favorita).ToArray();
        var copia = h.ToList();
        m.Limpar(); await Espera(.6); Foto(m, "uso-limpar"); Clica(m.Raiz.Children[^2], T("Limpar")); await Espera(.6);
        Confere("limpar mantém as favoritas", h.SequenceEqual(favoritas));
        h.Clear(); h.AddRange(copia); m.HistoricoMudou(); m.ShowSettings(); await Espera(.6);

        foreach (var outro in ThemeService.Names.Where(x => x != tema).Append("Minimum"))
        {
            Confere("troca para " + outro, _main.Aberta is var velha && ApplyThemeLive(outro) && ThemeService.Current == outro && _main.Aberta is SettingsView && _main.Aberta != velha);
            await Espera(.8);
        }
        ((SettingsView)m.Aberta).Rolagem = 9999; await Espera(.3);
        var cor = Dentro<System.Windows.Controls.TextBox>(m).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == T("Código RGB da cor"));
        cor.Text = "#00D167";
        cor.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, 0, cor, m) { RoutedEvent = System.Windows.Input.Keyboard.LostKeyboardFocusEvent });
        await Espera(.9);
        Confere("cor livre fica salva", File.ReadAllText(Path.Combine(dados, "configuracoes.json")).Contains("\"00D167\""), s.MinimumColor);
        Foto(m, "uso-cor");
        m.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(m), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
        await Espera(1.2); Confere("Esc volta", m.Aberta is HomeView); Foto(m, "uso-verde");
        m.WindowState = WindowState.Minimized; await Mede("minimizado"); 
        m.ForceClose(); _mini?.ForceClose();
    }

    /// <summary>Os passos da apresentação, sem nenhuma música guardada, da menor janela à larga.</summary>
    private async Task Apresentacao(string tema)
    {
        var dados = Path.Combine(_pasta, "dados");
        if (Directory.Exists(dados)) Directory.Delete(dados, true);
        AppServices.Init(new JsonStore(dados)); Falar();
        
        ThemeService.Apply(tema); AppServices.Settings.Theme = tema;
        var m = _main = new MainWindow { ShowActivated = false, ShowInTaskbar = false, Left = -5000, Top = 0 };
        Confere("a primeira vez abre na apresentação", m.Aberta is IntroView);
        m.Show(); await Espera(1.5);
        foreach (var (w, h) in new[] { (400.0, 680.0), (420.0, 856.0), (940.0, 680.0), (1120.0, 740.0) })
        {
            m.Width = w; m.Height = h;
            for (int p = 0; p < 4; p++) { m.ShowIntro(p); await Espera(1.6); Foto(m, $"{w}-{p + 1}"); Inteiras(m, w); }
            if (w == 940) { m.ShowEnd(Fim.Nada); await Espera(1.6); Foto(m, "940-fim"); }
        }
        m.Width = 420; m.Height = 856; m.ShowIntro(); await Espera(1.2);
        Dentro<System.Windows.Controls.RadioButton>(m).First(r => r.IsChecked != true).IsChecked = true;
        await Espera(.25); Foto(m, "troca"); await Espera(1); Foto(m, "trocou");
        m.ForceClose();
    }

    /// <summary>Nenhuma linha dos títulos pode partir uma palavra.</summary>
    private static void Inteiras(MainWindow m, double w)
    {
        foreach (var t in Dentro<Letra>(m).Where(x => x.IsVisible && x.Texto.Length > 0))
        {
            var linhas = ((List<(string T, double L)>)typeof(Letra).GetField("_linhas", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(t)!).Select(x => x.T);
            if (string.Join(" ", linhas) != t.Texto) Confere("título sem palavra partida", false, $"{w}: {string.Join(" / ", linhas)}");
        }
    }

    private async Task Tudo(string[] temas, string parte)
    {
        var dados = Path.Combine(_pasta, "dados");
        if (Directory.Exists(dados)) Directory.Delete(dados, true);
        AppServices.Init(new JsonStore(dados)); Falar();
        var s = AppServices.Settings;
        AppServices.History.Items.AddRange(Musicas);
        AppServices.Listener.Finished += Terminou;

        foreach (var tema in temas)
        {
            ThemeService.Apply(tema);
            s.Theme = ThemeService.Current;
            foreach (var (tam, w, h) in new[] { ("estreita", 420.0, 856.0), ("larga", 1120.0, 740.0) })
            {
                if (parte.Length > 0 && parte != tam) continue;
                Tentativa Nao(int n, bool iso) => new() { N = n, Isolada = iso, Achou = false };
                string N(string x) => $"{tema}-{tam}-{x}";
                global::Passarinho.App.MainWindow.Ligado = false;
                Finge(ListenPhase.Waiting, 0, false);
                _main = new MainWindow { ShowActivated = false, ShowInTaskbar = false };
                _main.Width = w; _main.Height = h; _main.Left = -5000; _main.Top = 0;
                _main.Show();
                var m = _main;
                m.Width = w; m.Height = h;
                if (w > 1000) global::Passarinho.App.MainWindow.Ligado = false;
                await Espera(1.6); m.Desligar(); await Espera(1.4); Foto(m, N("01-desligado"));
                m.Ligar(); await Espera(2.2); Foto(m, N("02-espera"));
                m.ShowSource(); await Espera(1.8); Foto(m, N("03-fonte"));
                Finge(ListenPhase.Listening, 3); m.ShowListening(); await Espera(2); Foto(m, N("04-escutando"));
                Finge(ListenPhase.Isolating, 12, true, false, false, Nao(1, false), new Tentativa { N = 2, Isolada = true }); ((ListeningView)m.Aberta).Pintar(); await Espera(2.6); Foto(m, N("05-separando"));
                Finge(ListenPhase.Listening, 6, true, true); ((ListeningView)m.Aberta).Pintar(); await Espera(1.5); Foto(m, N("06-silencio"));
                Finge(ListenPhase.Waiting, 0, false);
                m.ShowEnd(Fim.Nada); await Espera(1.6); Foto(m, N("07-nada"));
                m.ShowEnd(new Fim(true, T("Não deu para escutar"), T("O ShazamIO não conseguiu consultar a música. Verifique a internet ou repare a instalação."))); await Espera(1.6); Foto(m, N("08-erro"));
                m.ShowResult(Musicas[0]); await Espera(4); Foto(m, N("09-resultado"));
                m.ShowResultFromHistory(Musicas[5]); await Espera(3); Foto(m, N("10-resultado-longo"));
                Musicas[1].Favorita = true;
                m.ShowHistory(); await Espera(2); Foto(m, N("11-encontradas"));
                for (int p = 0; p < 4; p++) { m.ShowIntro(p); await Espera(1.8); Foto(m, N($"20-apresentacao-{p + 1}")); }
                Musicas[0].Favorita = true; m.ShowResultFromHistory(Musicas[0]); await Espera(3); Foto(m, N("21-favorita")); Musicas[0].Favorita = false;
                s.CloseBehavior = tam == "larga" ? CloseBehavior.Tray : CloseBehavior.Quit;
                m.ShowSettings(); await Espera(1.8); Foto(m, N("12-ajustes"));
                if (m.Aberta is SettingsView a) { a.Rolagem = tam == "larga" ? 9999 : 560; await Espera(.5); Foto(m, N("13-ajustes-meio")); a.Rolagem = 9999; await Espera(.5); Foto(m, N("14-ajustes-fim")); }
                if (ThemeService.IsMinimum && m.Aberta is SettingsView b)
                {
                    typeof(SettingsView).GetMethod("AbrirDisco", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(b, null);
                    await Espera(.8); Foto(m, N("15-cor")); m.FecharCamada();
                }
                m.Limpar(); m.ShowToast(T("Música apagada."), T("Desfazer"), () => { }); await Espera(.8); Foto(m, N("16-dialogo"));
                m.FecharCamada(); await Espera(.5); Foto(m, N("17-aviso"));
                m.ForceClose(); _main = null;
            }

            if (parte.Length > 0 && parte != "mini") continue;
            // mini janela
            s.CloseBehavior = CloseBehavior.Tray;
            _main = new MainWindow { ShowActivated = false, ShowInTaskbar = false, Left = -5000 };
            var mini = new MiniWindow { ShowActivated = false };
            _mini = mini;
            async Task Mini(string n, Action faz, double seg) { faz(); mini.Left = -5000; mini.Top = 0; if (!mini.IsVisible) mini.Show(); mini.Left = -5000; await Espera(seg); Foto(mini, $"{tema}-mini-{n}"); }
            void Pinta(string modo, string? recado = null, bool erro = false)
            {
                var t = typeof(MiniWindow).GetNestedType("Modo", BindingFlags.NonPublic)!;
                typeof(MiniWindow).GetMethod("Pintar", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(mini, new object?[] { Enum.Parse(t, modo), recado, erro });
            }
            await Mini("1-parada", () => Pinta("Parada"), 1.5);
            await Mini("2-escutando", () => { Finge(ListenPhase.Listening, 7, true, false, true); Pinta("Escutando"); }, 2);
            typeof(MiniWindow).GetField("_result", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(mini, Musicas[0]);
            await Mini("3-achou", () => { Finge(ListenPhase.Waiting, 0, false); Pinta("Achou"); }, 3.5);
            await Mini("4-recado", () => Pinta("Recado", F($"Não encontrei a música. Toque no {ThemeService.Alvo} para tentar de novo.")), 1.5);
            mini.ForceClose(); _mini = null;
            _main.ForceClose(); _main = null;
            Diga(tema + " ok");
        }
    }
}
