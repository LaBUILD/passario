using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Passarinho.App.Services;
using Passarinho.App.Views;
using Passarinho.Core.Recognition;
using Passarinho.Core.Storage;

namespace Passarinho.App;

public partial class App : Application
{
    private const string MutexName = AppInfo.Name + ".UmaInstancia";
    private const string ShowEventName = AppInfo.Name + ".Mostrar";

    private Mutex? _mutex;
    private bool _exiting;
    private EventWaitHandle? _showEvent;
    private MainWindow? _main;
    private MiniWindow? _mini;
    public TrayService Tray { get; } = new();
    public HotkeyService Hotkey { get; } = new();

    public static new App Current => (App)Application.Current;

    public App()
    {
        // registra qualquer erro, inclusive os que acontecem antes da primeira janela
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            var path = CrashLog.Write(e.ExceptionObject as Exception);
            CrashLog.Show(F($"O {AppInfo.Name} fechou por causa de um erro."), e.ExceptionObject as Exception, path);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            CrashLog.Write(e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>Só existe na compilação de teste (tests/Retrato): fotografa as telas sem abrir o app de verdade.</summary>
    partial void Retratar(string[] args, ref bool tomou);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool retrato = false;
        Retratar(e.Args, ref retrato);
        if (retrato) return;

        _mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // já está aberto: pede para a outra cópia aparecer e sai
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var waiter = new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(new Action(() => ShowMain()));
        }) { IsBackground = true };
        waiter.Start();

        DispatcherUnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            var path = CrashLog.Write(ex.Exception);
            bool anyWindow = Windows.Cast<Window>().Any(w => w.IsVisible);
            if (anyWindow)
            {
                CrashLog.Show(F($"Algo deu errado, mas o {AppInfo.Name} continua aberto."), ex.Exception, path);
            }
            else
            {
                CrashLog.Show(F($"O {AppInfo.Name} não conseguiu abrir."), ex.Exception, path);
                _exiting = true;
                Shutdown(1);
            }
        };

        AppServices.Init();
        ThemeService.Apply(AppServices.Settings.Theme);
        AppServices.Listener.Finished += Terminou;
        // Um clique no ícone da bandeja: fecha os ícones ocultos e abre a janela completa.
        // A mini janela aparece só pelo atalho (ou "Escutar agora" no menu do ícone).
        Tray.Clicked += () =>
        {
            TrayService.CloseOverflow();
            _mini?.HideIfIdle();
            ShowMain();
        };
        Tray.OpenRequested += () => ShowMain();
        Tray.ListenRequested += () => Mini.ShowAndListen();
        Tray.ExitRequested += ExitApp;
        Hotkey.Pressed += () => Mini.ShowAndListen();
        ApplyWindowMode();

        ScheduleTrim();
        bool startHidden = e.Args.Contains("--bandeja") && AppServices.Settings.CloseBehavior == CloseBehavior.Tray;
        if (!startHidden)
        {
            try
            {
                ShowMain();
            }
            catch (Exception ex)
            {
                var path = CrashLog.Write(ex);
                CrashLog.Show(F($"O {AppInfo.Name} não conseguiu abrir a janela."), ex, path);
                _exiting = true;
                Shutdown(1);
            }
        }
    }

    public MiniWindow Mini => _mini ??= new MiniWindow();

    private System.Windows.Threading.DispatcherTimer? _trimTimer;

    /// <summary>Libera memória alguns segundos depois (quando a tela já se acomodou).</summary>
    public void ScheduleTrim()
    {
        _trimTimer ??= new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.ApplicationIdle)
        {
            Interval = TimeSpan.FromSeconds(3),
        };
        _trimTimer.Stop();
        _trimTimer.Tick -= TrimTick;
        _trimTimer.Tick += TrimTick;
        _trimTimer.Start();
    }

    private void TrimTick(object? sender, EventArgs e)
    {
        _trimTimer?.Stop();
        if (!AppServices.Listener.IsListening) MemoryTrim.Now();
    }

    // ---------- a escuta entre as duas janelas ----------

    /// <summary>Achou, e a capa está chegando: o "Encontrei" fica à vista um instante antes do resultado.</summary>
    public RecognitionResult? Chegando { get; private set; }

    private async void Terminou(RecognitionResult? r, bool parou)
    {
        // terminou de escutar: descarrega o modelo e devolve a memória
        AppServices.Isolation.Release();
        ScheduleTrim();
        var l = AppServices.Listener;
        if (r != null)
        {
            AppServices.AddToHistory(r);
            Chegando = r;
            var minimo = Task.Delay(Anim.Ligadas ? 900 : 0);
            var capa = Capas.Pegar(r.CoverUrl);
            Mostra(null);
            // capa que demora não segura o resultado: ela entra depois
            if (await Task.WhenAny(capa, Task.Delay(1500)) == capa) Mostra(await capa);
            await minimo;
            Chegando = null;
        }
        if (_exiting) return;
        var fim = r != null || parou ? null : l.Erro is { } erro ? new Fim(true, T("Não deu para escutar"), erro) : Fim.Nada;
        _main?.HistoricoMudou();
        if (l.NaMini) { l.NaMini = false; _mini?.Terminou(r, fim); return; }
        if (r != null) { _main?.ShowResult(r); _main?.Chamar(); } // minimizada ou atrás de outra, ela avisa
        else if (fim != null) _main?.ShowEnd(fim);
        else if (_main?.Aberta is ListeningView) _main.ShowHome();

        void Mostra(Capa? c) { if (l.NaMini) _mini?.Achando(c); else _main?.Achando(c); }
    }

    /// <summary>A mini janela estava escutando e a principal apareceu: a mesma escuta continua nela.</summary>
    public void TrazerEscuta()
    {
        var l = AppServices.Listener;
        if (!l.NaMini || !l.IsListening && Chegando == null) return;
        l.NaMini = false;
        _mini?.Largar();
        _main?.ShowListening();
    }

    /// <summary>A janela principal vira a mini, sem parar o que estiver escutando.</summary>
    public void Encolher()
    {
        if (_main == null) return;
        var l = AppServices.Listener;
        l.NaMini = l.IsListening && !l.Parando || Chegando != null;
        var musica = (_main.Aberta as Tela)?.Musica;
        // minimizada, e não escondida: sem a bandeja, ela precisa continuar na barra de tarefas
        _main.WindowState = WindowState.Minimized;
        if (_main.Aberta is ListeningView) _main.ShowHome();
        Mini.Receber(l.NaMini ? null : musica);
    }

    public void PintarCor() { _main?.PintarCor(); _mini?.PintarCor(); }

    /// <summary>
    /// Troca o tema na hora: aplica as cores novas e remonta a janela no mesmo lugar
    /// (as telas guardam as cores de quando foram abertas). Não troca no meio de uma escuta.
    /// </summary>
    public bool ApplyThemeLive(string theme)
    {
        if (AppServices.Listener.IsListening) return false;
        double rolagem = (_main?.Aberta as SettingsView)?.Rolagem ?? 0;
        var espalhar = _main?.Retratar();
        ThemeService.Apply(theme);
        _mini?.ForceClose();
        _mini = null; // recriada no próximo atalho
        if (_main == null) return true;
        bool escolhendo = _main.Aberta is IntroView;
        _main.Montar();
        if (escolhendo) _main.ShowIntro(); else _main.ShowSettings();
        espalhar?.Invoke();
        if (_main.Aberta is SettingsView s) s.Rolagem = rolagem;
        return true;
    }

    public MainWindow ShowMain()
    {
        if (_main == null)
        {
            _main = new MainWindow();
            _main.Closed += (s, _) => { if (ReferenceEquals(_main, s)) _main = null; };
        }
        if (!_main.IsVisible)
        {
            _main.DockRight();
            _main.Show();
        }
        if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal;
        _main.Activate();
        TrazerEscuta();
        return _main;
    }

    /// <summary>Liga ou desliga a bandeja e o atalho conforme as configurações.</summary>
    public string? ApplyWindowMode()
    {
        var s = AppServices.Settings;
        if (s.CloseBehavior == CloseBehavior.Tray)
        {
            Tray.Show();
            return Hotkey.Enable(s.Shortcut) ? null : Hotkey.LastError;
        }
        Tray.Hide();
        Hotkey.Disable();
        return null;
    }

    /// <summary>Clique no X da janela principal. Retorna true se a janela deve ficar (só escondida).</summary>
    public bool OnMainClosing()
    {
        if (_exiting) return false;
        if (AppServices.Settings.CloseBehavior == CloseBehavior.Tray)
        {
            _main?.Hide();
            ScheduleTrim();
            return true;
        }
        // encerra depois que a janela terminar de fechar
        Dispatcher.BeginInvoke(new Action(ExitApp));
        return false;
    }

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try { AppServices.Listener?.Stop(); } catch { }
        try { Hotkey.Dispose(); } catch { }
        try { Tray.Dispose(); } catch { }
        try { AppServices.Isolation?.Dispose(); } catch { }
        try { _main?.ForceClose(); } catch { }
        try { _mini?.ForceClose(); } catch { }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Tray.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}

/// <summary>Grava erros em erro.txt (ao lado do programa e em %APPDATA%\Passarinho).</summary>
public static class CrashLog
{
    public static string? Write(Exception? ex)
    {
        string text = $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} · Windows build {Environment.OSVersion.Version.Build}\r\n{ex}\r\n\r\n";
        string? written = null;
        foreach (var dir in new[]
                 {
                     AppContext.BaseDirectory,
                     AppServices.Store?.Folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name),
                 })
        {
            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "erro.txt");
                File.AppendAllText(path, text);
                written ??= path;
            }
            catch
            {
                // pasta sem permissão de escrita: tenta a próxima
            }
        }
        return written;
    }

    public static void Show(string title, Exception? ex, string? path)
    {
        try
        {
            var inner = ex;
            while (inner?.InnerException != null) inner = inner.InnerException;
            string where = path != null ? F($"\n\nOs detalhes foram salvos em:\n{path}") : "";
            MessageBox.Show($"{title}\n\n{inner?.GetType().Name}: {inner?.Message}{where}", AppInfo.Name,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
        }
    }
}
