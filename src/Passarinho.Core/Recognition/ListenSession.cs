using System.Diagnostics;
using Passarinho.Core.Audio;

namespace Passarinho.Core.Recognition;

public enum ListenPhase { Waiting, Listening, Querying, Isolating, Found, NotFound, Error }

public sealed record ListenStatus(ListenPhase Phase, double ElapsedSeconds, string Message);

/// <summary>Isola a música: recebe e devolve estéreo a 44,1 kHz.</summary>
public delegate Task<(float[] left, float[] right)> MusicIsolator(float[] left, float[] right, CancellationToken ct);

/// <summary>
/// Uma escuta: recebe o áudio capturado, e de tempos em tempos tenta reconhecer os últimos segundos.
/// Se não achar e houver isolador, tenta de novo só com a música (sem a voz por cima).
/// </summary>
public sealed class ListenSession
{
    private readonly IRecognizer _recognizer;
    private readonly MusicIsolator? _isolator;
    private readonly AudioRingBuffer _ring;

    public double FirstTryAfterSeconds { get; init; } = 10.0;
    public double RetryEverySeconds { get; init; } = 6.0;
    public double WindowSeconds { get; init; } = 15.0; // o ShazamIO corta em 12 s
    /// <summary>Quanto do áudio é isolado (isolar é lento sem placa de vídeo).</summary>
    public double IsolationSeconds { get; init; } = 10.5;
    /// <summary>Abaixo disso o áudio é tratado como silêncio.</summary>
    public float SilenceRms { get; init; } = 0.0015f;
    /// <summary>
    /// true: alterna as tentativas entre o áudio original e o isolado (uma consulta por tentativa).
    /// false: tenta o original e, se não achar, o isolado na mesma tentativa.
    /// O Shazam lida bem com ruído e acha rápido no original, então alternar dá resposta mais cedo e gasta menos consultas.
    /// </summary>
    public bool AlternateIsolation { get; init; }
    /// <summary>Diz se o isolador está pronto agora (o modelo pode ainda estar baixando).</summary>
    public Func<bool>? IsolatorReady { get; init; }

    public ListenSession(IRecognizer recognizer, MusicIsolator? isolator, int sampleRate, int channels)
    {
        _recognizer = recognizer;
        _isolator = isolator;
        _ring = new AudioRingBuffer(sampleRate, channels, 30);
    }

    public double SecondsReceived => _ring.SecondsReceived;

    /// <summary>Chamado pela captura com áudio float intercalado.</summary>
    public void Feed(ReadOnlySpan<float> interleaved) => _ring.Write(interleaved);

    /// <param name="limit">null = manual (até cancelar ou encontrar).</param>
    public async Task<RecognitionResult?> RunAsync(TimeSpan? limit, IProgress<ListenStatus>? progress, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        double nextTry = FirstTryAfterSeconds;
        int attempt = 0;
        void Report(ListenPhase p, string m) => progress?.Report(new ListenStatus(p, clock.Elapsed.TotalSeconds, m));

        Report(ListenPhase.Listening, "Escutando…");
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (limit is { } l && clock.Elapsed >= l)
            {
                Report(ListenPhase.NotFound, "Não encontrei a música.");
                return null;
            }

            if (_ring.SecondsReceived < nextTry)
            {
                await Task.Delay(200, ct).ConfigureAwait(false);
                // O Windows não entrega nada quando nenhum programa está tocando som
                bool quiet = clock.Elapsed.TotalSeconds > _ring.SecondsReceived + 2;
                Report(ListenPhase.Listening, quiet ? "Nenhum som tocando ainda…" : "Escutando…");
                continue;
            }
            nextTry = _ring.SecondsReceived + RetryEverySeconds;

            var raw = _ring.Snapshot(WindowSeconds);
            var mono = AudioTools.ToMono(raw, _ring.Channels);
            if (AudioTools.Rms(mono) < SilenceRms)
            {
                Report(ListenPhase.Listening, "Nenhum som tocando ainda…");
                continue;
            }

            attempt++;
            bool canIsolate = _isolator != null && (IsolatorReady?.Invoke() ?? true);
            // alternando: tentativas ímpares com o original, pares com o isolado
            bool isolatedTurn = AlternateIsolation && canIsolate && attempt % 2 == 0;

            RecognitionResult? found = null;
            if (!isolatedTurn)
            {
                Report(ListenPhase.Querying, "Procurando a música…");
                var mono16 = AudioTools.Resample(mono, _ring.SampleRate, 16000);
                found = await _recognizer.RecognizeAsync(mono16, ct).ConfigureAwait(false);
            }

            if (found == null && canIsolate && (isolatedTurn || !AlternateIsolation))
            {
                Report(ListenPhase.Isolating, "Separando a música da voz…");
                var isoRaw = _ring.Snapshot(IsolationSeconds);
                var (l0, r0) = AudioTools.ToStereo(isoRaw, _ring.Channels);
                var l44 = AudioTools.Resample(l0, _ring.SampleRate, 44100);
                var r44 = AudioTools.Resample(r0, _ring.SampleRate, 44100);
                var (li, ri) = await _isolator(l44, r44, ct).ConfigureAwait(false);
                var m = new float[li.Length];
                for (int i = 0; i < m.Length; i++) m[i] = (li[i] + ri[i]) * 0.5f;
                if (AudioTools.Rms(m) >= SilenceRms * 0.5f)
                {
                    Report(ListenPhase.Querying, "Procurando a música…");
                    found = await _recognizer.RecognizeAsync(AudioTools.Resample(m, 44100, 16000), ct).ConfigureAwait(false);
                    if (found != null) found.UsedSeparation = true;
                }
                // isolar demora; a próxima tentativa conta a partir de agora
                nextTry = Math.Max(nextTry, _ring.SecondsReceived + 2);
            }

            if (found != null)
            {
                found.SecondsToFind = Math.Round(clock.Elapsed.TotalSeconds);
                found.FoundAt = DateTimeOffset.Now;
                Report(ListenPhase.Found, "Encontrada!");
                return found;
            }
            Report(ListenPhase.Listening, "Ainda não reconheci. Continuo escutando…");
        }
    }
}
