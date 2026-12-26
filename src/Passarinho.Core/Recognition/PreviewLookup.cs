using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Passarinho.Core.Recognition;

/// <summary>
/// Acha a prévia de 30 s da música (o trecho que o iTunes e o Deezer escolhem, em geral o refrão). Sem chave.
/// Consultado só na hora de tocar, porque o link do Deezer vence: assim vale também para o histórico antigo.
/// </summary>
public static class PreviewLookup
{
    public static async Task<string?> FindAsync(HttpClient http, RecognitionResult r, CancellationToken ct)
    {
        var q = Uri.EscapeDataString(r.SearchQuery);
        var urls = new List<string>();
        // com o link da faixa na Apple, é exatamente a gravação reconhecida
        var id = Regex.Match(r.AppleMusicUrl ?? "", @"[?&]i=(\d+)");
        if (id.Success) urls.Add($"https://itunes.apple.com/lookup?id={id.Groups[1].Value}&country={Idioma.Loja}");
        urls.Add($"https://itunes.apple.com/search?term={q}&entity=song&limit=10&country={Idioma.Loja}");
        urls.Add($"https://api.deezer.com/search?q={q}&limit=10");

        Exception? falha = null;
        foreach (var url in urls)
        {
            try
            {
                var achada = Pick(JsonNode.Parse(await http.GetStringAsync(url, ct)), r);
                if (achada != null) return achada;
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException) { falha = ex; }
        }
        if (falha != null) throw falha; // um serviço fora do ar não é o mesmo que "não tem prévia"
        return null;
    }

    /// <summary>A primeira faixa da resposta (iTunes ou Deezer) com o mesmo título e artista: tocar outra música enganaria.</summary>
    public static string? Pick(JsonNode? root, RecognitionResult r)
    {
        static string Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        string titulo = Chave(r.Title), artista = Chave(Regex.Split(r.Artist, @"&|,| feat\.? ", RegexOptions.IgnoreCase)[0]);
        foreach (var i in (root?["results"] ?? root?["data"]) as JsonArray ?? new JsonArray())
        {
            if (i is not JsonObject o) continue;
            var url = Str(o["previewUrl"] ?? o["preview"]);
            if (!url.StartsWith("https://", StringComparison.Ordinal)) continue;
            string t = Chave(Str(o["trackName"] ?? o["title"])), a = Chave(Str(o["artistName"] ?? o["artist"]?["name"]));
            if (t == titulo && a.Length > 0 && (a.Contains(artista) || artista.Contains(a))) return url;
        }
        return null;
    }

    /// <summary>Sem acento, pontuação, "(feat. ...)" nem " - Remastered".</summary>
    private static string Chave(string s)
    {
        var curto = Regex.Replace(s, @"\(.*?\)|\[.*?\]| - .*$", "");
        if (!curto.Any(char.IsLetterOrDigit)) curto = s;
        return new string(curto.Normalize(NormalizationForm.FormD)
            .Where(c => char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .Select(char.ToLowerInvariant).ToArray());
    }
}
