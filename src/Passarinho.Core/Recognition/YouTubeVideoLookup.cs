using System.Text.Json.Nodes;

namespace Passarinho.Core.Recognition;

/// <summary>
/// Descobre o id do vídeo da música no YouTube. O Shazam informa um endereço que responde com o link do clipe
/// (https://youtu.be/ID); o id serve para abrir a música direto num app de YouTube Music.
/// </summary>
public static class YouTubeVideoLookup
{
    public static async Task<string?> ResolveAsync(HttpClient http, RecognitionResult r, CancellationToken ct)
    {
        var fromUrl = VideoId(r.YouTubeVideoUrl);
        if (fromUrl != null) return fromUrl;
        if (r.ShazamVideoLookupUrl == null) return null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var text = await http.GetStringAsync(r.ShazamVideoLookupUrl, timeout.Token).ConfigureAwait(false);
            var id = FromShazam(JsonNode.Parse(text));
            if (id != null) r.YouTubeVideoUrl = $"https://www.youtube.com/watch?v={id}";
            return id;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Lê a resposta do Shazam: {"actions":[{"uri":"https://youtu.be/ID?autoplay=1"}]}.</summary>
    public static string? FromShazam(JsonNode? root)
    {
        if (root?["actions"] is not JsonArray actions) return null;
        foreach (var a in actions)
        {
            var id = VideoId(a?["uri"]?.ToString());
            if (id != null) return id;
        }
        return null;
    }

    /// <summary>Id de 11 caracteres de um link youtu.be/ID ou youtube.com/watch?v=ID.</summary>
    public static string? VideoId(string? url)
    {
        if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out var u)) return null;
        string host = u.Host.ToLowerInvariant();
        string? id = null;
        if (host == "youtu.be") id = u.AbsolutePath.Trim('/');
        else if (host is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "music.youtube.com")
        {
            if (u.AbsolutePath.StartsWith("/watch", StringComparison.Ordinal))
                id = u.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).FirstOrDefault(p => p[0] == "v" && p.Length == 2)?[1];
            else if (u.AbsolutePath.StartsWith("/embed/", StringComparison.Ordinal))
                id = u.AbsolutePath["/embed/".Length..];
        }
        return id is { Length: 11 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? id : null;
    }
}
