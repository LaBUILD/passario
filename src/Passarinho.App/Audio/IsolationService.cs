using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Passarinho.Core.Recognition;
using Passarinho.Core.Separation;

namespace Passarinho.App.Audio;

public enum IsolationState { NotDownloaded, Downloading, Ready, Failed }

/// <summary>
/// Baixa (na primeira vez) e carrega o modelo que separa a música da voz.
/// Usa a placa de vídeo pelo DirectML quando possível; senão, o processador.
/// </summary>
public sealed class IsolationService : IDisposable
{
    public const string ModelUrl = "https://github.com/TRvlvr/model_repo/releases/download/all_public_uvr_models/UVR-MDX-NET-Inst_HQ_3.onnx";
    public const long ModelBytes = 66_759_214;

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private InferenceSession? _session;
    private string _inputName = "input";

    public string ModelPath { get; }
    public IsolationState State { get; private set; }
    public double DownloadProgress { get; private set; }
    public string? LastError { get; private set; }
    public bool UsesGpu { get; private set; }
    public event Action? Changed;

    public IsolationService(HttpClient http)
    {
        _http = http;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Passarinho", "models");
        Directory.CreateDirectory(dir);
        ModelPath = Path.Combine(dir, "UVR-MDX-NET-Inst_HQ_3.onnx");
        State = IsModelFilePresent ? IsolationState.Ready : IsolationState.NotDownloaded;
    }

    private bool IsModelFilePresent => File.Exists(ModelPath) && new FileInfo(ModelPath).Length == ModelBytes;

    public bool IsReady => State == IsolationState.Ready;

    /// <summary>Começa o download em segundo plano, se ainda não foi feito.</summary>
    public void EnsureDownloadStarted()
    {
        if (State is IsolationState.NotDownloaded or IsolationState.Failed && !IsModelFilePresent)
            _ = DownloadAsync(CancellationToken.None);
    }

    private async Task DownloadAsync(CancellationToken ct)
    {
        if (!await _lock.WaitAsync(0, ct)) return;
        try
        {
            State = IsolationState.Downloading;
            DownloadProgress = 0;
            Changed?.Invoke();
            var tmp = ModelPath + ".part";
            using (var resp = await _http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? ModelBytes;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(tmp);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                var last = DateTime.MinValue;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    done += read;
                    if ((DateTime.Now - last).TotalMilliseconds > 250)
                    {
                        DownloadProgress = (double)done / total;
                        Changed?.Invoke();
                        last = DateTime.Now;
                    }
                }
            }
            if (new FileInfo(tmp).Length != ModelBytes) throw new IOException(T("Download incompleto."));
            File.Move(tmp, ModelPath, overwrite: true);
            State = IsolationState.Ready;
            LastError = null;
        }
        catch (Exception ex)
        {
            State = IsolationState.Failed;
            LastError = ex.Message;
        }
        finally
        {
            _lock.Release();
            Changed?.Invoke();
        }
    }

    private InferenceSession GetSession()
    {
        if (_session != null) return _session;
        try
        {
            var gpu = new SessionOptions
            {
                EnableMemoryPattern = false,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            };
            gpu.AppendExecutionProvider_DML(0);
            _session = new InferenceSession(ModelPath, gpu);
            UsesGpu = true;
        }
        catch
        {
            _session = new InferenceSession(ModelPath, new SessionOptions());
            UsesGpu = false;
        }
        _inputName = _session.InputMetadata.Keys.First();
        return _session;
    }

    /// <summary>Função usada pela escuta para isolar a música (estéreo, 44,1 kHz).</summary>
    public MusicIsolator Isolator => (left, right, ct) => Task.Run(() =>
    {
        var session = GetSession();
        var separator = new MdxSeparator(tensor =>
        {
            var input = new DenseTensor<float>(tensor, MdxSeparator.TensorShape);
            using var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, input) });
            return results.First().AsEnumerable<float>().ToArray();
        }) { Overlap = UsesGpu ? 0.25 : 0 };
        return separator.Separate(left, right, ct);
    }, ct);

    /// <summary>
    /// Descarrega o modelo da memória (e da placa de vídeo). Ele é carregado de novo na próxima vez
    /// que for preciso isolar a voz; isso leva 1 ou 2 segundos.
    /// </summary>
    public void Release()
    {
        if (!_lock.Wait(0)) return; // download em andamento: tenta de novo depois
        try
        {
            _session?.Dispose();
            _session = null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void DeleteModel()
    {
        _session?.Dispose();
        _session = null;
        try { File.Delete(ModelPath); } catch { }
        State = IsolationState.NotDownloaded;
        Changed?.Invoke();
    }

    public void Dispose() => _session?.Dispose();
}
