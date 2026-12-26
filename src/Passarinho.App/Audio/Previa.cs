using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Passarinho.App.Services;
using Passarinho.Core.Recognition;

namespace Passarinho.App.Audio;

/// <summary>Toca o trecho de uma música, um por vez. Chamar sempre da thread da interface.</summary>
public static class Previa
{
    private static object? _vez;
    private static WasapiOut? _saida;
    private static WaveStream? _audio;
    private static Action? _fim;

    // trechos já baixados (até ~1 MB cada), os usados há mais tempo saem primeiro
    private static readonly List<(RecognitionResult R, Task<byte[]?> T)> _trechos = new();
    private const int Guardados = 30;

    public static bool Ativa => _vez != null;

    /// <summary>Baixa antes do play, um de cada vez (o iTunes limita consultas seguidas). O que falhar é tentado de novo no play.</summary>
    public static async void Preparar(params RecognitionResult[] musicas)
    {
        foreach (var r in musicas)
            try { await Trecho(r); }
            catch { }
    }

    private static Task<byte[]?> Trecho(RecognitionResult r)
    {
        int i = _trechos.FindIndex(x => x.R == r);
        var t = i >= 0 ? _trechos[i].T : null;
        if (i >= 0) _trechos.RemoveAt(i);
        if (t == null || t.IsFaulted || t.IsCanceled) t = Baixar(r);
        _trechos.Add((r, t));
        if (_trechos.Count > Guardados) _trechos.RemoveAt(0);
        return t;
    }

    private static async Task<byte[]?> Baixar(RecognitionResult r)
    {
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var url = await PreviewLookup.FindAsync(AppServices.Http, r, prazo.Token);
        return url == null ? null : await AppServices.Http.GetByteArrayAsync(url, prazo.Token);
    }

    /// <param name="fim">Chamado quando o trecho acaba ou é parado.</param>
    /// <param name="aviso">Chamado quando não dá para tocar.</param>
    public static async void Tocar(RecognitionResult r, Action fim, Action<string> aviso)
    {
        Parar();
        var vez = _vez = new object();
        _fim = fim;
        try
        {
            var dados = await Trecho(r);
            if (_vez != vez) return;
            if (dados == null) { Parar(); aviso(T("Não achei um trecho desta música.")); return; }
            var audio = await Task.Run(() => new StreamMediaFoundationReader(new MemoryStream(dados)));
            if (_vez != vez) { audio.Dispose(); return; }
            Soar(audio, () => aviso(T("O trecho parou no meio. Tente de novo.")));
        }
        catch
        {
            if (_vez != vez) return; // parado pelo usuário no meio da busca
            Parar();
            aviso(T("Não consegui tocar o trecho. Verifique a internet e o som do PC."));
        }
    }

    /// <summary>Um acorde curto, da altura média de uma música, para a pessoa ouvir o volume que escolheu.</summary>
    public static void Amostra()
    {
        if (AppServices.Listener.IsListening) return;
        Parar();
        const int hz = 48000, n = hz * 9 / 10;
        var som = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / hz, forca = .16 * Math.Min(1, t / .02) * Math.Pow(1 - (double)i / n, 1.5);
            BitConverter.TryWriteBytes(som.AsSpan(i * 4), (float)(forca * (Math.Sin(2 * Math.PI * 261.63 * t) + Math.Sin(2 * Math.PI * 329.63 * t) + Math.Sin(2 * Math.PI * 392 * t))));
        }
        _vez = new object();
        try { Soar(new RawSourceWaveStream(new MemoryStream(som), WaveFormat.CreateIeeeFloatWaveFormat(hz, 1)), null); }
        catch { Parar(); } // sem saída de som: a barra continua valendo
    }

    private static void Soar(WaveStream audio, Action? falhou)
    {
        _audio = audio;
        var saida = _saida = new WasapiOut(AudioClientShareMode.Shared, 200);
        saida.PlaybackStopped += (_, e) =>
        {
            if (_saida != saida) return;
            Parar();
            if (e.Exception != null) falhou?.Invoke();
        };
        saida.Init(new VolumeSampleProvider(audio.ToSampleProvider()) { Volume = Math.Clamp(AppServices.Settings.VolumeTrecho, 0, 100) / 100f });
        saida.Play();
    }

    public static void Parar()
    {
        var (saida, audio, fim) = (_saida, _audio, _fim);
        _vez = null; _saida = null; _audio = null; _fim = null;
        saida?.Dispose();
        audio?.Dispose();
        fim?.Invoke();
    }
}
