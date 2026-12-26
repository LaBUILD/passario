using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using Passarinho.Core.Audio;

namespace Passarinho.App.Audio;

/// <summary>Uma captura de áudio em andamento. Entrega float intercalado.</summary>
public interface IAudioCapture : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }
    /// <summary>Chamado numa thread de áudio com amostras float intercaladas.</summary>
    event Action<float[]>? Data;
    /// <summary>Erro fatal da captura (dispositivo sumiu, programa fechou...).</summary>
    event Action<string>? Failed;
    void Start();
    void Stop();
}

/// <summary>Programa tocando som agora.</summary>
public sealed record AudioProgram(int ProcessId, string ProcessName, string DisplayName, string Detail, float Level);

public static class AudioEnvironment
{
    public const int ProcessLoopbackMinBuild = 20348;

    /// <summary>Número da build do Windows (lido do registro, que não é afetado pelo modo de compatibilidade).</summary>
    public static int WindowsBuild
    {
        get
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key?.GetValue("CurrentBuildNumber") is string s && int.TryParse(s, out int b)) return b;
            }
            catch { }
            return Environment.OSVersion.Version.Build;
        }
    }

    public static bool SupportsProcessCapture => WindowsBuild >= ProcessLoopbackMinBuild;

    /// <summary>Lista os programas com sessão de áudio ativa no dispositivo de saída padrão, agrupados por processo.</summary>
    public static List<AudioProgram> ListPlayingPrograms()
    {
        var result = new Dictionary<int, AudioProgram>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            var sessions = manager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                using var s = sessions[i];
                if (s.IsSystemSoundsSession) continue;
                if (s.State != AudioSessionState.AudioSessionStateActive) continue;
                int pid = (int)s.GetProcessID;
                if (pid == 0 || pid == Environment.ProcessId) continue;
                float level = 0;
                try { level = s.AudioMeterInformation.MasterPeakValue; } catch { }

                string name = "", display = "", detail = "";
                try
                {
                    using var p = Process.GetProcessById(pid);
                    name = p.ProcessName;
                    try { display = p.MainModule?.FileVersionInfo.FileDescription ?? ""; } catch { }
                    try { detail = p.MainWindowTitle; } catch { }
                }
                catch { continue; } // processo já fechou

                if (string.IsNullOrWhiteSpace(display)) display = string.IsNullOrWhiteSpace(s.DisplayName) || s.DisplayName.StartsWith("@") ? name : s.DisplayName;
                var root = RootProcess(pid, name);
                if (result.TryGetValue(root.pid, out var existing))
                {
                    result[root.pid] = existing with { Level = Math.Max(existing.Level, level), Detail = string.IsNullOrEmpty(existing.Detail) ? detail : existing.Detail };
                }
                else
                {
                    result[root.pid] = new AudioProgram(root.pid, root.name, display, detail, level);
                }
            }
        }
        catch
        {
            // sem dispositivo de saída: lista vazia
        }
        return result.Values.OrderByDescending(p => p.Level).ToList();
    }

    /// <summary>
    /// Navegadores tocam som num processo filho; para a captura por programa usamos o processo principal
    /// (a captura inclui os filhos).
    /// </summary>
    private static (int pid, string name) RootProcess(int pid, string name)
    {
        try
        {
            int current = pid;
            string currentName = name;
            for (int depth = 0; depth < 4; depth++)
            {
                int parent = ParentProcessId(current);
                if (parent <= 0) break;
                using var pp = Process.GetProcessById(parent);
                if (!string.Equals(pp.ProcessName, name, StringComparison.OrdinalIgnoreCase)) break;
                current = parent;
                currentName = pp.ProcessName;
            }
            return (current, currentName);
        }
        catch
        {
            return (pid, name);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr Reserved1;
        public IntPtr PebBaseAddress;
        public IntPtr Reserved2_0;
        public IntPtr Reserved2_1;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr processHandle, int processInformationClass,
        ref PROCESS_BASIC_INFORMATION processInformation, int processInformationLength, out int returnLength);

    private static int ParentProcessId(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            var pbi = new PROCESS_BASIC_INFORMATION();
            int status = NtQueryInformationProcess(p.Handle, 0, ref pbi, Marshal.SizeOf(pbi), out _);
            return status != 0 ? -1 : pbi.InheritedFromUniqueProcessId.ToInt32();
        }
        catch
        {
            return -1;
        }
    }
}

/// <summary>Converte o buffer bruto do WASAPI para float.</summary>
internal static class SampleConverter
{
    public static float[] ToFloat(byte[] buffer, int bytes, WaveFormat format)
    {
        bool isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat ||
                       (format is WaveFormatExtensible ext && ext.SubFormat == NAudio.Dmo.AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT);
        int bits = format.BitsPerSample;
        if (isFloat && bits == 32)
        {
            var f = new float[bytes / 4];
            Buffer.BlockCopy(buffer, 0, f, 0, f.Length * 4);
            return f;
        }
        if (bits == 16)
        {
            var f = new float[bytes / 2];
            for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(buffer, i * 2) / 32768f;
            return f;
        }
        if (bits == 24)
        {
            var f = new float[bytes / 3];
            for (int i = 0; i < f.Length; i++)
            {
                int v = buffer[i * 3] | (buffer[i * 3 + 1] << 8) | ((sbyte)buffer[i * 3 + 2] << 16);
                f[i] = v / 8388608f;
            }
            return f;
        }
        if (bits == 32)
        {
            var f = new float[bytes / 4];
            for (int i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt32(buffer, i * 4) / 2147483648f;
            return f;
        }
        throw new NotSupportedException(F($"Formato de áudio não suportado ({bits} bits)."));
    }
}

/// <summary>Captura tudo que sai no dispositivo de saída padrão.</summary>
/// <summary>
/// Captura o som do PC inteiro (loopback da saída padrão). Se a saída padrão mudar no meio da escuta
/// (fone ligado, caixa de som desligada), passa a escutar a nova saída sozinha, convertendo o áudio para o
/// formato do começo da escuta.
/// </summary>
public sealed class SystemCapture : IAudioCapture, IMMNotificationClient
{
    private readonly object _lock = new();
    private readonly MMDeviceEnumerator _devices = new();
    private WasapiLoopbackCapture? _capture;
    private volatile bool _running;
    private bool _disposed;
    private bool _registered;
    private int _restartVersion;

    public int SampleRate { get; }
    public int Channels { get; }
    public event Action<float[]>? Data;
    public event Action<string>? Failed;

    public SystemCapture()
    {
        _capture = Create();
        SampleRate = _capture.WaveFormat.SampleRate;
        Channels = _capture.WaveFormat.Channels;
    }

    private WasapiLoopbackCapture Create()
    {
        using var device = _devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var c = new WasapiLoopbackCapture(device);
        var fmt = c.WaveFormat;
        c.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded <= 0 || !ReferenceEquals(c, _capture)) return;
            var data = SampleConverter.ToFloat(e.Buffer, e.BytesRecorded, fmt);
            Data?.Invoke(fmt.SampleRate == SampleRate && fmt.Channels == Channels ? data : Adapt(data, fmt.Channels, fmt.SampleRate));
        };
        c.RecordingStopped += (_, e) =>
        {
            // a saída sumiu (fone desconectado...): tenta a nova saída padrão
            if (e.Exception != null && _running && ReferenceEquals(c, _capture)) ScheduleRestart();
        };
        return c;
    }

    /// <summary>Converte o áudio de outra saída para os canais e a taxa do começo da escuta.</summary>
    private float[] Adapt(float[] data, int channels, int rate)
    {
        float[] l, r;
        if (channels == 1) { l = AudioTools.ToMono(data, 1); r = l; }
        else (l, r) = AudioTools.ToStereo(data, channels);
        if (rate != SampleRate)
        {
            l = AudioTools.Resample(l, rate, SampleRate);
            r = ReferenceEquals(r, l) ? l : AudioTools.Resample(r, rate, SampleRate);
        }
        int frames = Math.Min(l.Length, r.Length);
        var output = new float[frames * Channels];
        for (int i = 0; i < frames; i++)
        {
            if (Channels == 1) { output[i] = (l[i] + r[i]) * 0.5f; continue; }
            output[i * Channels] = l[i];
            output[i * Channels + 1] = r[i];
            // canais extras (5.1, 7.1) recebem a média, para o volume da mistura não cair
            for (int ch = 2; ch < Channels; ch++) output[i * Channels + ch] = (l[i] + r[i]) * 0.5f;
        }
        return output;
    }

    public void Start()
    {
        _running = true;
        _capture!.StartRecording();
        try
        {
            _devices.RegisterEndpointNotificationCallback(this);
            _registered = true;
        }
        catch
        {
            // sem aviso de troca de saída: a captura funciona igual, só não troca sozinha
        }
    }

    private void ScheduleRestart()
    {
        int version = Interlocked.Increment(ref _restartVersion);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread.Sleep(400); // o Windows manda vários avisos seguidos; espera assentar
            if (version != Volatile.Read(ref _restartVersion)) return;
            lock (_lock)
            {
                if (!_running || _disposed) return;
                var old = _capture;
                _capture = null;
                try { old?.StopRecording(); } catch { }
                try { old?.Dispose(); } catch { }
                try
                {
                    var next = Create();
                    _capture = next;
                    next.StartRecording();
                }
                catch (Exception ex)
                {
                    _running = false;
                    Failed?.Invoke(T("Nenhuma saída de som disponível agora: ") + ex.Message);
                }
            }
        });
    }

    // ---- avisos do Windows sobre as saídas de som ----
    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia && _running) ScheduleRestart();
    }
    public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnDeviceRemoved(string deviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Stop()
    {
        _running = false;
        lock (_lock)
        {
            try { _capture?.StopRecording(); } catch { }
        }
    }

    public void Dispose()
    {
        Stop();
        lock (_lock)
        {
            _disposed = true;
            if (_registered)
            {
                try { _devices.UnregisterEndpointNotificationCallback(this); } catch { }
                _registered = false;
            }
            try { _capture?.Dispose(); } catch { }
            _capture = null;
        }
        try { _devices.Dispose(); } catch { }
    }
}

/// <summary>
/// Captura só o som de um programa (e dos processos filhos dele). Precisa da build 20348 do Windows ou mais nova.
/// Usa a ativação "VAD\Process_Loopback" do WASAPI.
/// </summary>
public sealed class ProcessCapture : IAudioCapture
{
    private readonly int _processId;
    private AudioClient? _client;
    private Thread? _thread;
    private volatile bool _running;
    private readonly WaveFormat _format = new(48000, 16, 2);

    public int SampleRate => _format.SampleRate;
    public int Channels => _format.Channels;
    public event Action<float[]>? Data;
    public event Action<string>? Failed;

    public ProcessCapture(int processId) => _processId = processId;

    public void Start()
    {
        _client = new AudioClient(ProcessLoopbackActivator.Activate(_processId));
        const long bufferDuration = 2_000_000; // 200 ms
        _client.Initialize(AudioClientShareMode.Shared,
            AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback | AudioClientStreamFlags.AutoConvertPcm,
            bufferDuration, 0, _format, Guid.Empty);
        var evt = new EventWaitHandle(false, EventResetMode.AutoReset);
        _client.SetEventHandle(evt.SafeWaitHandle.DangerousGetHandle());
        _running = true;
        _thread = new Thread(() => Loop(evt)) { IsBackground = true, Name = "Captura por programa" };
        _client.Start();
        _thread.Start();
    }

    private void Loop(EventWaitHandle evt)
    {
        var client = _client!;
        var capture = client.AudioCaptureClient;
        int blockAlign = _format.BlockAlign;
        var buffer = new byte[48000 * blockAlign];
        try
        {
            while (_running)
            {
                evt.WaitOne(100);
                int packet = capture.GetNextPacketSize();
                while (packet > 0 && _running)
                {
                    IntPtr ptr = capture.GetBuffer(out int frames, out AudioClientBufferFlags flags);
                    int bytes = frames * blockAlign;
                    if (bytes > buffer.Length) buffer = new byte[bytes];
                    if ((flags & AudioClientBufferFlags.Silent) != 0) Array.Clear(buffer, 0, bytes);
                    else Marshal.Copy(ptr, buffer, 0, bytes);
                    capture.ReleaseBuffer(frames);
                    if (bytes > 0) Data?.Invoke(SampleConverter.ToFloat(buffer, bytes, _format));
                    packet = capture.GetNextPacketSize();
                }
            }
        }
        catch (Exception ex)
        {
            if (_running) Failed?.Invoke(T("A captura do programa parou: ") + ex.Message);
        }
        finally
        {
            evt.Dispose();
        }
    }

    public void Stop()
    {
        _running = false;
        try { _client?.Stop(); } catch { }
        _thread?.Join(500);
    }

    public void Dispose()
    {
        Stop();
        _client?.Dispose();
        _client = null;
    }
}

/// <summary>Interop para ativar o cliente de áudio em modo "process loopback".</summary>
internal static class ProcessLoopbackActivator
{
    private const string VirtualDevice = "VAD\\Process_Loopback";
    private static readonly Guid IID_IAudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");

    [StructLayout(LayoutKind.Sequential)]
    private struct AUDIOCLIENT_ACTIVATION_PARAMS
    {
        public int ActivationType;     // 1 = PROCESS_LOOPBACK
        public uint TargetProcessId;
        public int ProcessLoopbackMode; // 0 = incluir árvore do processo
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PROPVARIANT_BLOB
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public uint cbSize;
        [FieldOffset(16)] public IntPtr pBlobData;
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
    }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject { }

    [ClassInterface(ClassInterfaceType.None)]
    private sealed class Handler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEventSlim Done = new(false);
        public int Result;
        public object? Interface;

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            op.GetActivateResult(out Result, out object itf);
            Interface = itf;
            Done.Set();
        }
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation activationOperation);

    public static IAudioClient Activate(int processId)
    {
        var parameters = new AUDIOCLIENT_ACTIVATION_PARAMS
        {
            ActivationType = 1,
            TargetProcessId = (uint)processId,
            ProcessLoopbackMode = 0,
        };
        int size = Marshal.SizeOf<AUDIOCLIENT_ACTIVATION_PARAMS>();
        IntPtr pParams = Marshal.AllocHGlobal(size);
        IntPtr pVariant = Marshal.AllocHGlobal(Marshal.SizeOf<PROPVARIANT_BLOB>());
        try
        {
            Marshal.StructureToPtr(parameters, pParams, false);
            var variant = new PROPVARIANT_BLOB { vt = 65 /* VT_BLOB */, cbSize = (uint)size, pBlobData = pParams };
            Marshal.StructureToPtr(variant, pVariant, false);

            var handler = new Handler();
            ActivateAudioInterfaceAsync(VirtualDevice, IID_IAudioClient, pVariant, handler, out _);
            if (!handler.Done.Wait(TimeSpan.FromSeconds(5)))
                throw new InvalidOperationException(T("O Windows não respondeu ao pedido de captura do programa."));
            Marshal.ThrowExceptionForHR(handler.Result);
            return (IAudioClient)handler.Interface!;
        }
        finally
        {
            Marshal.FreeHGlobal(pVariant);
            Marshal.FreeHGlobal(pParams);
        }
    }
}
