using System.Text.Json.Nodes;

namespace Passarinho.Core.Recognition;

/// <summary>Busca a capa quando o serviço de reconhecimento não trouxe uma. iTunes primeiro, Deezer como reserva. Nenhum dos dois pede chave.</summary>
public static class CoverLookup
{
    public static async Task FillAsync(HttpClient http, RecognitionResult r, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(r.CoverUrl)) return;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            var q = Uri.EscapeDataString(r.SearchQuery);
            var it = JsonNode.Parse(await http.GetStringAsync($"https://itunes.apple.com/search?term={q}&entity=song&limit=1&country={Idioma.Loja}", cts.Token));
            var item = (it?["results"] as JsonArray)?.FirstOrDefault();
            var art = item?["artworkUrl100"]?.GetValue<string>();
            if (art != null)
            {
                r.CoverUrl = art.Replace("100x100", "600x600");
                r.AppleMusicUrl ??= item?["trackViewUrl"]?.GetValue<string>();
                r.Album ??= item?["collectionName"]?.GetValue<string>();
                return;
            }
            var dz = JsonNode.Parse(await http.GetStringAsync($"https://api.deezer.com/search?q={q}&limit=1", cts.Token));
            var d = (dz?["data"] as JsonArray)?.FirstOrDefault();
            r.CoverUrl = d?["album"]?["cover_xl"]?.GetValue<string>();
            r.DeezerUrl ??= d?["link"]?.GetValue<string>();
        }
        catch
        {
            // Sem capa não é erro: o app mostra um quadro vazio.
        }
    }
}
