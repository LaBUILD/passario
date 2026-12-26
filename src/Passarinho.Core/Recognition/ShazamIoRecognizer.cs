using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passarinho.Core.Audio;

namespace Passarinho.Core.Recognition;

/// <summary>
/// ShazamIO via Python local, sem chave de API. Um único processo Python fica aberto durante a escuta
/// (modo --serve), para não pagar o tempo de abrir o Python e carregar a biblioteca a cada tentativa.
/// </summary>
public sealed class ShazamIoRecognizer : IRecognizer, IDisposable
{
    public const string RequiredVersion = "0.9.0";
    private const string Marker = "ready-" + RequiredVersion;

    public string Name => "ShazamIO";

    private static string LocalData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Passarinho");
    /// <summary>Python portátil, só nesta pasta (o instalador atual usa este).</summary>
    public static string PortableFolder => Path.Combine(LocalData, "shazamio-python");
    /// <summary>Instalação antiga, com o Python do sistema e um ambiente virtual.</summary>
    public static string EnvironmentFolder => Path.Combine(LocalData, "shazamio-venv");
    private static string PortablePython => Path.Combine(PortableFolder, "python.exe");
    private static string VenvPython => Path.Combine(EnvironmentFolder, "Scripts", "python.exe");
    private static bool PortableReady => File.Exists(PortablePython) && File.Exists(Path.Combine(PortableFolder, Marker));
    private static bool VenvReady => File.Exists(VenvPython) && File.Exists(Path.Combine(EnvironmentFolder, Marker));

    public static string PythonPath => PortableReady ? PortablePython : VenvReady ? VenvPython : PortablePython;
    public static string BridgeFolder => Path.Combine(AppContext.BaseDirectory, "ShazamIO");
    public static string InstallerPath => Path.Combine(BridgeFolder, "instalar-shazamio.cmd");
    public static bool IsInstalled => (PortableReady || VenvReady) && File.Exists(Path.Combine(BridgeFolder, "recognize.py"));

    /// <summary>Máximo de áudio por consulta. O Shazam costuma achar com bem menos.</summary>
    public const int MaxSeconds = 12;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private Process? _process;
    private readonly StringBuilder _stderr = new();
    private bool _disposed;

    public async Task<RecognitionResult?> RecognizeAsync(float[] mono16k, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsInstalled)
            throw new RecognitionException(T("ShazamIO não está instalado. Use Instalar/Reparar nas configurações.")) { IsQuotaOrKey = true };
        if (mono16k.Length == 0) return null;
        const int max = MaxSeconds * 16000;
        var clip = mono16k.Length > max ? mono16k[^max..] : mono16k;
        string temp = Path.Combine(Path.GetTempPath(), $"Passarinho-{Guid.NewGuid():N}.wav");

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await File.WriteAllBytesAsync(temp, Wav.Encode16(clip, 16000, 1), ct).ConfigureAwait(false);
            var process = await EnsureStartedAsync(ct).ConfigureAwait(false);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(QueryTimeout);
            string? line;
            try
            {
                await process.StandardInput.WriteLineAsync(temp.AsMemory(), deadline.Token).ConfigureAwait(false);
                await process.StandardInput.FlushAsync(deadline.Token).ConfigureAwait(false);
                line = await process.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // resposta pela metade: o processo não serve mais; o próximo pedido abre outro
                StopProcess();
                if (ct.IsCancellationRequested) throw;
                throw new RecognitionException(T("O ShazamIO demorou demais para responder."));
            }
            catch (IOException)
            {
                StopProcess();
                throw Failure();
            }

            if (line == null)
            {
                StopProcess();
                throw Failure();
            }
            var reply = JsonNode.Parse(line) as JsonObject ?? throw new RecognitionException(T("Resposta inválida do ShazamIO."));
            if (reply["ok"]?.GetValue<bool>() == true) return Parse(reply["result"]);
            throw MapError(reply["error"]?.ToString() ?? "");
        }
        catch (JsonException ex)
        {
            StopProcess();
            throw new RecognitionException(T("Não consegui ler a resposta do ShazamIO. Repare a instalação se o erro continuar."), ex);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            StopProcess();
            throw new RecognitionException(T("Não consegui abrir o Python do ShazamIO. Repare a instalação."), ex) { IsQuotaOrKey = true };
        }
        finally
        {
            _gate.Release();
            try { File.Delete(temp); } catch { }
        }
    }

    private async Task<Process> EnsureStartedAsync(CancellationToken ct)
    {
        if (_process is { HasExited: false } running) return running;
        StopProcess();
        lock (_stderr) _stderr.Clear();

        var p = new Process
        {
            StartInfo = new ProcessStartInfo(PythonPath)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = BridgeFolder,
            },
        };
        p.StartInfo.ArgumentList.Add(Path.Combine(BridgeFolder, "recognize.py"));
        p.StartInfo.ArgumentList.Add("--serve");
        p.StartInfo.Environment["PYTHONIOENCODING"] = "utf-8";
        p.StartInfo.Environment["PYTHONNOUSERSITE"] = "1";
        p.StartInfo.Environment["PYTHONUNBUFFERED"] = "1";
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (_stderr)
            {
                _stderr.AppendLine(e.Data);
                if (_stderr.Length > 8000) _stderr.Remove(0, _stderr.Length - 4000); // só o fim interessa
            }
        };
        if (!p.Start()) throw new RecognitionException(T("Não consegui iniciar o ShazamIO. Repare a instalação."));
        p.BeginErrorReadLine();
        _process = p;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(StartTimeout);
        string? first;
        try
        {
            first = await p.StandardOutput.ReadLineAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            StopProcess();
            if (ct.IsCancellationRequested) throw;
            throw new RecognitionException(T("O ShazamIO demorou demais para abrir. Repare a instalação se continuar."));
        }
        if (first == null || !first.Contains("\"ready\"", StringComparison.Ordinal))
        {
            StopProcess();
            throw Failure();
        }
        return p;
    }

    private string StderrTail()
    {
        // dá um instante para as últimas linhas do erro chegarem
        Thread.Sleep(100);
        lock (_stderr) return _stderr.ToString();
    }

    /// <summary>O processo terminou sem responder: explica pelo que o Python escreveu no erro.</summary>
    private RecognitionException Failure() => MapError(StderrTail());

    private static RecognitionException MapError(string errors)
    {
        if (errors.Contains("RateLimited", StringComparison.OrdinalIgnoreCase) || errors.Contains("429"))
            return new RecognitionException(T("O Shazam limitou as consultas por um tempo. Tente de novo daqui a pouco.")) { IsQuotaOrKey = true };
        if (errors.Contains("ModuleNotFoundError") || errors.Contains("ImportError") || errors.Contains("Expected ShazamIO"))
            return new RecognitionException(T("Bibliotecas do ShazamIO ausentes ou incompatíveis. Repare a instalação.")) { IsQuotaOrKey = true };
        if (errors.Contains("TimeoutError"))
            return new RecognitionException(T("O ShazamIO demorou demais para responder."));
        return new RecognitionException(T("O ShazamIO não conseguiu consultar a música. Verifique a internet ou repare a instalação."));
    }

    private void StopProcess()
    {
        var p = _process;
        _process = null;
        if (p == null) return;
        try { p.StandardInput.Close(); } catch { }
        try { if (!p.WaitForExit(300)) p.Kill(entireProcessTree: true); } catch { }
        try { p.Dispose(); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // não espera uma consulta em andamento: fecha o processo e pronto
        StopProcess();
    }

    public static RecognitionResult? Parse(JsonNode? root)
    {
        static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;
        static string? Url(JsonNode? node) => SafeUrl(Str(node));
        static string? SafeUrl(string? s) => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u.AbsoluteUri : null;
        if (root is not JsonObject obj)
            throw new RecognitionException(T("Resposta inválida do ShazamIO."));
        if (obj["track"] is not JsonObject track)
        {
            if (obj["matches"] is JsonArray { Count: 0 }) return null;
            throw new RecognitionException(T("Resposta inesperada do ShazamIO."));
        }
        var title = Str(track["title"]);
        var artist = Str(track["subtitle"]);
        if (title == null || artist == null) throw new RecognitionException(T("O ShazamIO retornou uma música sem título ou artista."));
        var result = new RecognitionResult { Title = title, Artist = artist, Provider = "ShazamIO" };
        if (track["images"] is JsonObject images)
            result.CoverUrl = Url(images["coverarthq"]) ?? Url(images["coverart"]);
        if (track["sections"] is JsonArray sections)
        {
            foreach (var section in sections.OfType<JsonObject>())
            {
                if (Str(section["type"]) == "VIDEO")
                {
                    var lookup = Url(section["youtubeurl"]);
                    if (lookup != null && new Uri(lookup).Host.EndsWith("shazam.com", StringComparison.OrdinalIgnoreCase))
                        result.ShazamVideoLookupUrl ??= lookup;
                    continue;
                }
                if (Str(section["type"]) != "SONG" || section["metadata"] is not JsonArray metadata) continue;
                foreach (var item in metadata.OfType<JsonObject>())
                {
                    var value = Str(item["text"]);
                    switch (Str(item["title"])?.ToLowerInvariant())
                    {
                        case "album": result.Album = value; break;
                        case "released": case "release date": case "year":
                            if (value != null && value.Length >= 4 && int.TryParse(value[..4], out int year) && year >= 1000 && year <= 9999) result.Year = value[..4];
                            break;
                    }
                }
            }
        }
        if (track["hub"] is JsonObject hub)
        {
            if (hub["options"] is JsonArray options)
                foreach (var option in options.OfType<JsonObject>())
                    if (option["actions"] is JsonArray actions)
                        foreach (var action in actions.OfType<JsonObject>())
                        {
                            var link = Url(action["uri"]);
                            if (link != null && new Uri(link).Host == "music.apple.com") result.AppleMusicUrl ??= link;
                        }
            if (hub["providers"] is JsonArray providers)
                foreach (var provider in providers.OfType<JsonObject>())
                    if (provider["actions"] is JsonArray actions)
                        foreach (var action in actions.OfType<JsonObject>())
                        {
                            var uri = Str(action["uri"]);
                            if (uri?.StartsWith("spotify:track:", StringComparison.Ordinal) == true)
                            {
                                var id = uri[14..];
                                if (id.Length == 22 && id.All(char.IsAsciiLetterOrDigit)) result.SpotifyUrl ??= "https://open.spotify.com/track/" + id;
                            }
                            var link = SafeUrl(uri);
                            if (link == null) continue;
                            var host = new Uri(link).Host;
                            if (host == "open.spotify.com") result.SpotifyUrl ??= link;
                            if (host is "www.deezer.com" or "deezer.com") result.DeezerUrl ??= link;
                            if (host == "music.apple.com") result.AppleMusicUrl ??= link;
                        }
        }
        return result;
    }
}
