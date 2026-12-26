using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Passarinho.App.Cena;
using Passarinho.Core.Audio;
using Passarinho.Core.Recognition;
using Passarinho.Core.Storage;

namespace Passarinho.App.Audio;

/// <summary>De onde vem o som: o PC inteiro ou um programa.</summary>
public sealed record SourceChoice(bool WholePc, int ProcessId = 0, string Name = "PC inteiro", string ProcessName = "")
{
    public static SourceChoice Pc { get; } = new(true);
}

/// <summary>Uma consulta ao serviço. Achou é null enquanto ela está em andamento.</summary>
public sealed class Tentativa
{
    public int N { get; init; }
    public bool Isolada { get; init; }
    public bool? Achou { get; set; }
}

/// <summary>
/// Controla uma escuta por vez: abre a captura, roda a sessão de reconhecimento e avisa a interface.
/// Os eventos chegam em threads de fundo; a interface deve repassar para o Dispatcher.
/// </summary>
public sealed class Listener
{
    private readonly HttpClient _http;
    private readonly IsolationService _isolation;
    private readonly Func<AppSettings> _settings;
    private CancellationTokenSource? _cts;
    private IAudioCapture? _capture;

    public bool IsListening { get; private set; }
    /// <summary>Mandaram parar e a escuta ainda está fechando.</summary>
    public bool Parando => IsListening && _cts?.IsCancellationRequested == true;
    /// <summary>Por que a última escuta falhou (null = não falhou).</summary>
    public string? Erro { get; private set; }
    public SourceChoice? Source { get; private set; }
    public int LimitSeconds { get; private set; }
    public ListenStatus? LastStatus { get; private set; }
    public RecognitionResult? LastResult { get; private set; }

    // O andamento fica aqui, e não na tela: assim a janela e a mini janela mostram a mesma escuta, e dá para trocar de uma para a outra no meio.
    public ListenPhase Fase { get; private set; }
    /// <summary>Nada tocando no PC: quem mostra o som também se cala.</summary>
    public bool Silencio { get; private set; }
    public List<Tentativa> Tentativas { get; } = new();
    /// <summary>Uma consulta em andamento só com a música, sem a voz.</summary>
    public bool Isolada => Tentativas.Count > 0 && Tentativas[^1] is { Achou: null, Isolada: true };
    public double Segundos => _relogio.Elapsed.TotalSeconds;
    /// <summary>A escuta aparece na mini janela, e não na principal.</summary>
    public bool NaMini { get; set; }
    /// <summary>O som de agora, para a cena se mexer com ele.</summary>
    public Ouvido Ouvido { get; } = new();
    private readonly Stopwatch _relogio = new();

    public event Action? Started;
    public event Action<ListenStatus>? Status;
    /// <summary>Fim da escuta. Resultado null = não encontrou ou foi parada.</summary>
    public event Action<RecognitionResult?, bool>? Finished; // (resultado, foiParadaPeloUsuario)

    public Listener(HttpClient http, IsolationService isolation, Func<AppSettings> settings)
    {
        _http = http;
        _isolation = isolation;
        _settings = settings;
    }

    /// <param name="seconds">0 = manual.</param>
    public async void Start(SourceChoice source, int seconds)
    {
        if (IsListening) return;
        Previa.Parar(); // senão a captura do PC ouviria o próprio trecho
        IsListening = true;
        Source = source;
        LimitSeconds = seconds;
        LastResult = null;
        Erro = null;
        LastStatus = null;
        Fase = ListenPhase.Listening;
        Silencio = false;
        Tentativas.Clear();
        _relogio.Restart();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        Started?.Invoke();

        bool userStopped = false;
        RecognitionResult? result = null;
        ShazamIoRecognizer? recognizer = null;
        try
        {
            var settings = _settings();
            // a ativação da captura por programa não pode rodar na thread da interface
            _capture = await Task.Run<IAudioCapture>(() =>
            {
                IAudioCapture c = source.WholePc ? new SystemCapture() : new ProcessCapture(source.ProcessId);
                return c;
            });

            MusicIsolator? isolator = null;
            if (settings.IsolateMusic)
            {
                _isolation.EnsureDownloadStarted();
                isolator = _isolation.Isolator;
            }

            recognizer = new ShazamIoRecognizer();
            // ShazamIO acha com pouco áudio e lida bem com ruído: tenta cedo e alterna original/isolado
            var session = new ListenSession(recognizer, isolator, _capture.SampleRate, _capture.Channels)
            {
                IsolatorReady = () => _isolation.IsReady,
                FirstTryAfterSeconds = 5.0,
                RetryEverySeconds = 5.0,
                AlternateIsolation = true,
            };
            int canais = _capture.Channels;
            _capture.Data += data =>
            {
                session.Feed(data);
                Ouvido.Ouvir(data, canais);
            };
            _capture.Failed += msg => { Erro = msg; _cts?.Cancel(); };
            await Task.Run(() => _capture.Start(), ct);

            var progress = new Progress<ListenStatus>(Andou);
            TimeSpan? limit = seconds > 0 ? TimeSpan.FromSeconds(seconds) : null;
            result = await Task.Run(() => session.RunAsync(limit, progress, ct), ct);
            if (result != null)
            {
                await CoverLookup.FillAsync(_http, result, CancellationToken.None);
                LastResult = result;
            }
        }
        catch (OperationCanceledException)
        {
            userStopped = Erro == null; // a captura que falha também cancela a sessão
        }
        catch (RecognitionException ex)
        {
            Erro = ex.Message;
        }
        catch (Exception ex)
        {
            Erro = source.WholePc
                ? T("Não consegui escutar o som do PC: ") + ex.Message
                : F($"Não consegui escutar o {source.Name}: ") + ex.Message;
        }
        finally
        {
            try { _capture?.Dispose(); } catch { }
            try { recognizer?.Dispose(); } catch { } // fecha o Python do ShazamIO
            _capture = null;
            IsListening = false;
            _relogio.Stop();
            Ouvido.Calar();
            _cts?.Dispose();
            _cts = null;
            Finished?.Invoke(result, userStopped);
        }
    }

    public void Stop() => _cts?.Cancel();

    /// <summary>Traduz os avisos da sessão em tentativas (roda na thread da interface).</summary>
    private void Andou(ListenStatus st)
    {
        if (!IsListening) return; // aviso que chegou depois do fim
        var antes = Fase;
        Fase = st.Phase;
        LastStatus = st;
        bool quieto = st.Phase == ListenPhase.Listening && st.Message.StartsWith("Nenhum som");
        if (quieto && !Silencio) Ouvido.Calar();
        Silencio = quieto;
        void Fecha(bool achou) { if (Tentativas.Count > 0) Tentativas[^1].Achou ??= achou; }
        if (st.Phase != antes)
            switch (st.Phase)
            {
                case ListenPhase.Querying when antes != ListenPhase.Isolating:
                case ListenPhase.Isolating:
                    Fecha(false);
                    Tentativas.Add(new Tentativa { N = Tentativas.Count + 1, Isolada = st.Phase == ListenPhase.Isolating });
                    break;
                case ListenPhase.Listening: Fecha(false); break;
                case ListenPhase.Found: Fecha(true); break;
            }
        Status?.Invoke(st);
    }
}
