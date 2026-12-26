namespace Passarinho.Core.Recognition;

/// <summary>Música reconhecida, com os links que o app mostra.</summary>
public sealed class RecognitionResult
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string? Album { get; set; }
    public string? Year { get; set; }
    public string? CoverUrl { get; set; }

    /// <summary>Link direto do clipe, quando o serviço informa. Sem ele, o app usa uma busca no YouTube.</summary>
    public string? YouTubeVideoUrl { get; set; }
    public string? AppleMusicUrl { get; set; }
    public string? SpotifyUrl { get; set; }
    public string? DeezerUrl { get; set; }
    /// <summary>Endereço do Shazam que diz qual é o vídeo da música no YouTube (consultado só quando precisa).</summary>
    public string? ShazamVideoLookupUrl { get; set; }

    public string Provider { get; set; } = "";
    public DateTimeOffset FoundAt { get; set; } = DateTimeOffset.Now;
    /// <summary>Segundos de escuta até encontrar.</summary>
    public double SecondsToFind { get; set; }
    /// <summary>Verdadeiro quando foi preciso isolar a música do diálogo.</summary>
    public bool UsedSeparation { get; set; }
    public bool Favorita { get; set; }

    public string SearchQuery => $"{Title} {Artist}".Trim();
}

/// <summary>Um serviço que tenta reconhecer músicas.</summary>
public interface IRecognizer
{
    string Name { get; }

    /// <summary>
    /// Tenta reconhecer o trecho. <paramref name="mono16k"/> são amostras mono a 16 kHz (-1..1).
    /// Retorna null se a música não foi encontrada.
    /// </summary>
    Task<RecognitionResult?> RecognizeAsync(float[] mono16k, CancellationToken ct);
}

/// <summary>Erro que deve ser mostrado ao usuário (sem internet, limite de uso, chave inválida...).</summary>
public sealed class RecognitionException : Exception
{
    public RecognitionException(string message, Exception? inner = null) : base(message, inner) { }

    /// <summary>Erro de chave ou de cota: não adianta tentar de novo com o mesmo serviço.</summary>
    public bool IsQuotaOrKey { get; init; }
}
