namespace Passarinho.Core.Recognition;

/// <summary>Monta os links de cada serviço. Usa o link direto quando existe; senão, uma busca por nome + artista.</summary>
public static class MusicLinks
{
    private static string Q(string s) => Uri.EscapeDataString(s);

    public static string YouTubeClip(RecognitionResult r) =>
        r.YouTubeVideoUrl ?? $"https://www.youtube.com/results?search_query={Q(r.SearchQuery + T(" clipe oficial"))}";

    public static string YouTubeMusic(RecognitionResult r) =>
        $"https://music.youtube.com/search?q={Q(r.SearchQuery)}";

    public static string Spotify(RecognitionResult r) =>
        r.SpotifyUrl ?? $"https://open.spotify.com/search/{Q(r.SearchQuery)}";

    /// <summary>Link do app do Spotify (spotify:...): a faixa, quando o serviço informou, ou a busca.</summary>
    public static string SpotifyApp(RecognitionResult r)
    {
        if (r.SpotifyUrl != null && Uri.TryCreate(r.SpotifyUrl, UriKind.Absolute, out var u) && u.Host == "open.spotify.com")
        {
            var parts = u.AbsolutePath.Trim('/').Split('/');
            // /track/ID, /album/ID... (às vezes com /intl-pt/ na frente)
            if (parts.Length >= 2 && parts[^2] is "track" or "album" or "artist" or "playlist" && IsSpotifyId(parts[^1]))
                return $"spotify:{parts[^2]}:{parts[^1]}";
        }
        return $"spotify:search:{Q(r.SearchQuery)}";
    }

    private static bool IsSpotifyId(string s) => s.Length == 22 && s.All(char.IsAsciiLetterOrDigit);

    /// <summary>Link de uma música no YouTube Music a partir do id do vídeo.</summary>
    public static string YouTubeMusicWatch(string videoId) => $"https://music.youtube.com/watch?v={videoId}";

    public static string Deezer(RecognitionResult r) =>
        r.DeezerUrl ?? $"https://www.deezer.com/search/{Q(r.SearchQuery)}";

    public static string AppleMusic(RecognitionResult r) =>
        r.AppleMusicUrl ?? $"https://music.apple.com/search?term={Q(r.SearchQuery)}";
}
