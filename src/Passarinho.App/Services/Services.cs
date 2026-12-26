using System;
using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using Passarinho.App.Audio;
using Passarinho.Core.Recognition;
using Passarinho.Core.Storage;

namespace Passarinho.App.Services;

/// <summary>Objetos compartilhados pelo app inteiro.</summary>
public static class AppServices
{
    public static JsonStore Store { get; private set; } = null!;
    public static AppSettings Settings { get; private set; } = null!;
    public static History History { get; private set; } = null!;
    public static HttpClient Http { get; private set; } = null!;
    public static IsolationService Isolation { get; private set; } = null!;
    public static Listener Listener { get; private set; } = null!;

    /// <param name="store">Só os testes passam uma pasta própria, para não mexer nos dados do usuário.</param>
    public static void Init(JsonStore? store = null)
    {
        Store = store ?? JsonStore.Default(AppInfo.Name); // cada variante tem as próprias configurações e histórico
        Settings = Store.Load<AppSettings>("configuracoes.json");
        Idioma.Aplicar(Settings.Idioma);
        if (Settings.DefaultSeconds is not (0 or 15 or 30 or 45 or 67)) Settings.DefaultSeconds = 67; // opção de 60 s virou 67 s
        History = Store.Load<History>("historico.json");
        Http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name + "/0.7 (Windows)");
        Isolation = new IsolationService(Http);
        Listener = new Listener(Http, Isolation, () => Settings);
    }

    public static void SaveSettings() => Store.Save("configuracoes.json", Settings);

    public static void AddToHistory(RecognitionResult r)
    {
        History.Add(r);
        Store.Save("historico.json", History);
    }

    public static void RemoveFromHistory(RecognitionResult r)
    {
        if (History.Remove(r)) Store.Save("historico.json", History);
    }

    public static void RestoreToHistory(RecognitionResult r)
    {
        History.Restore(r);
        Store.Save("historico.json", History);
    }

    public static void ClearHistory()
    {
        History.Clear();
        SaveHistory();
    }

    public static void SaveHistory() => Store.Save("historico.json", History);

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    public static void InstallShazamIo()
    {
        try
        {
            var path = ShazamIoRecognizer.InstallerPath;
            if (!System.IO.File.Exists(path)) throw new System.IO.FileNotFoundException();
            Process.Start(new ProcessStartInfo(path, Idioma.Ingles ? "en" : "") { UseShellExecute = true, WorkingDirectory = ShazamIoRecognizer.BridgeFolder });
        }
        catch
        {
            MessageBox.Show(T("Não consegui abrir o instalador do ShazamIO. Execute ShazamIO\\instalar-shazamio.cmd na pasta do programa ou compile novamente."), "ShazamIO", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

/// <summary>Devolve ao Windows a memória que o app não está usando.</summary>
public static class MemoryTrim
{
    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr hProcess);

    public static void Now()
    {
        try
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var p = Process.GetCurrentProcess();
            EmptyWorkingSet(p.Handle);
        }
        catch
        {
        }
    }
}

/// <summary>Ligar ou desligar "Iniciar com o Windows" (chave Run do usuário).</summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = AppInfo.Name;

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                string exe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule!.FileName;
                key.SetValue(Name, $"\"{exe}\" --bandeja");
            }
            else
            {
                key.DeleteValue(Name, throwOnMissingValue: false);
            }
        }
        catch
        {
            // sem permissão no registro: a opção só não tem efeito
        }
    }
}

/// <summary>Ícone na bandeja do sistema (só existe no modo "continuar na bandeja").</summary>
public sealed class TrayService : IDisposable
{
    private System.Windows.Forms.NotifyIcon? _icon;
    public event Action? Clicked;
    public event Action? DoubleClicked;
    public event Action? OpenRequested;
    public event Action? ListenRequested;
    public event Action? ExitRequested;

    public bool IsVisible => _icon != null;

    public void Show()
    {
        if (_icon != null) return;
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/tray.ico"))?.Stream;
        var menu = new System.Windows.Forms.ContextMenuStrip();
        var abrir = menu.Items.Add("", null, (_, _) => OpenRequested?.Invoke());
        var escutar = menu.Items.Add("", null, (_, _) => ListenRequested?.Invoke());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        var sair = menu.Items.Add("", null, (_, _) => ExitRequested?.Invoke());
        void Textos() { abrir.Text = F($"Abrir o {AppInfo.Name}"); escutar.Text = T("Escutar agora"); sair.Text = T("Sair"); }
        Textos();
        menu.Opening += (_, _) => Textos(); // o idioma pode ter mudado
        _icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = stream != null ? new System.Drawing.Icon(stream) : System.Drawing.SystemIcons.Application,
            Text = AppInfo.Name,
            Visible = true,
            ContextMenuStrip = menu,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) Clicked?.Invoke();
        };

    }

    public void Hide()
    {
        if (_icon == null) return;
        _icon.Visible = false;
        _icon.Dispose();
        _icon = null;
    }

    public void Dispose() => Hide();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>Fecha a área de "ícones ocultos" da bandeja (a setinha ^), se estiver aberta.</summary>
    public static void CloseOverflow()
    {
        try
        {
            // Windows 10 e Windows 11
            foreach (var cls in new[] { "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland" })
            {
                var h = FindWindow(cls, null);
                if (h != IntPtr.Zero) ShowWindow(h, 0); // SW_HIDE
            }
        }
        catch
        {
        }
    }
}

/// <summary>
/// Atalho global: combinação de teclas (RegisterHotKey) ou botão lateral do mouse (gancho de baixo nível).
/// Só fica ativo no modo bandeja.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x5A51;
    private const int WH_MOUSE_LL = 14;
    private const int WM_XBUTTONDOWN = 0x020B;
    private const int WM_XBUTTONUP = 0x020C;
    private const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

    private HwndSource? _source;
    private IntPtr _hook = IntPtr.Zero;
    private LowLevelMouseProc? _proc; // referência mantida para o coletor de lixo não apagar o callback
    private int _mouseButton;
    private bool _registered;

    public event Action? Pressed;
    public string? LastError { get; private set; }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public int x, y;
        public uint mouseData, flags, time;
        public IntPtr dwExtraInfo;
    }

    /// <summary>Ativa o atalho. Retorna false se o Windows recusar (outro programa já usa a combinação).</summary>
    public bool Enable(Shortcut s)
    {
        Disable();
        LastError = null;
        if (s.Kind == ShortcutKind.MouseButton)
        {
            _mouseButton = s.MouseButton;
            _proc = MouseHook;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) { LastError = T("O Windows não deixou usar o botão do mouse como atalho."); return false; }
            return true;
        }

        var parameters = new HwndSourceParameters("PassarinhoAtalho") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) }; // janela só de mensagens
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        uint mods = MOD_NOREPEAT;
        if (s.Ctrl) mods |= MOD_CONTROL;
        if (s.Shift) mods |= MOD_SHIFT;
        if (s.Alt) mods |= MOD_ALT;
        if (s.Win) mods |= MOD_WIN;
        _registered = RegisterHotKey(_source.Handle, HotkeyId, mods, (uint)s.VirtualKey);
        if (!_registered) LastError = F($"A combinação {s.Describe()} já está sendo usada por outro programa.");
        return _registered;
    }

    public void Disable()
    {
        if (_registered && _source != null) UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
        _source?.Dispose();
        _source = null;
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _proc = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    private IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            if (msg is WM_XBUTTONDOWN or WM_XBUTTONUP)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                int button = (int)(data.mouseData >> 16); // 1 = XBUTTON1, 2 = XBUTTON2
                if (button == _mouseButton)
                {
                    if (msg == WM_XBUTTONDOWN)
                        Application.Current?.Dispatcher.BeginInvoke(new Action(() => Pressed?.Invoke()));
                    return (IntPtr)1; // o clique não chega nos outros programas
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Disable();

    /// <summary>Converte uma tecla do WPF em código virtual do Windows e um nome legível.</summary>
    public static (int vk, string name)? Describe(Key key)
    {
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt
            or Key.LWin or Key.RWin or Key.System or Key.None) return null;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        string name = key switch
        {
            >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(key - Key.NumPad0),
            Key.MediaPlayPause => "Play/Pause",
            Key.MediaNextTrack => "Próxima faixa",
            Key.MediaPreviousTrack => "Faixa anterior",
            Key.MediaStop => "Parar mídia",
            Key.VolumeMute => "Mudo",
            Key.Space => "Espaço",
            Key.Return => "Enter",
            Key.Scroll => "Scroll Lock",
            Key.Pause => "Pause",
            _ => key.ToString(),
        };
        return (vk, name);
    }
}
