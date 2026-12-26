using System.Numerics;
using System.Text.Json.Nodes;
using Passarinho.Core.Audio;
using Passarinho.Core.Dsp;
using Passarinho.Core.Recognition;
using Passarinho.Core.Separation;
using Passarinho.Core;
using static Passarinho.Core.Idioma;

// Testes simples, sem framework: cada um imprime OK ou FALHOU.
int failures = 0;
void Check(string name, bool ok, string detail = "")
{
    Console.WriteLine($"{(ok ? "OK     " : "FALHOU ")} {name} {detail}");
    if (!ok) failures++;
}

// FFT contra DFT direta, em tamanho potência de 2 e em tamanho qualquer
foreach (int n in new[] { 16, 12, 6144 / 64 })
{
    var rnd = new Random(n);
    var x = Enumerable.Range(0, n).Select(_ => new Complex(rnd.NextDouble() - .5, rnd.NextDouble() - .5)).ToArray();
    var y = (Complex[])x.Clone();
    Fft.Get(n).Transform(y, false);
    double err = 0;
    for (int k = 0; k < n; k++)
    {
        Complex s = 0;
        for (int t = 0; t < n; t++) s += x[t] * Complex.FromPolarCoordinates(1, -2 * Math.PI * k * t / n);
        err = Math.Max(err, (s - y[k]).Magnitude);
    }
    Fft.Get(n).Transform(y, true);
    double back = x.Zip(y).Max(p => (p.First - p.Second).Magnitude);
    Check($"FFT n={n}", err < 1e-9 && back < 1e-9, $"erro={err:E1} volta={back:E1}");
}

string dir = args.Length > 0 ? args[0] : ".";

// Separação: STFT/ISTFT com "modelo identidade" deve devolver o áudio (menos as frequências mais graves)
{
    var rnd = new Random(1);
    int n = 44100 * 3;
    var l = new float[n]; var r = new float[n];
    for (int i = 0; i < n; i++)
    {
        l[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 440 * i / 44100.0) + 0.05 * (rnd.NextDouble() - .5));
        r[i] = (float)(0.3 * Math.Sin(2 * Math.PI * 660 * i / 44100.0));
    }
    var sep = new MdxSeparator(t => t);
    var (ol, orr) = sep.Separate(l, r);
    double err = 0;
    for (int i = 0; i < n; i++) err = Math.Max(err, Math.Max(Math.Abs(ol[i] - l[i]), Math.Abs(orr[i] - r[i])));
    Check("Separação com modelo identidade", err < 0.02, $"erro máx={err:F4}");
    var (fl, fr) = new MdxSeparator(t => t) { Overlap = 0 }.Separate(l, r);
    double err0 = 0;
    for (int i = 0; i < n; i++) err0 = Math.Max(err0, Math.Max(Math.Abs(fl[i] - l[i]), Math.Abs(fr[i] - r[i])));
    Check("Separação rápida (sem sobreposição)", err0 < 0.02, $"erro máx={err0:F4}");
}

// Separação: tensores trocados por arquivos com o Python (modelo de verdade)
if (File.Exists(Path.Combine(dir, "seg.wav")) && args.Contains("--model-files"))
{
    var (data, sr, ch) = Wav.Read(File.ReadAllBytes(Path.Combine(dir, "seg.wav")));
    var (l, r) = AudioTools.ToStereo(data, ch);
    int call = 0;
    var sep = new MdxSeparator(t =>
    {
        string inp = Path.Combine(dir, $"t_in_{call}.bin"), outp = Path.Combine(dir, $"t_out_{call}.bin");
        call++;
        var b = new byte[t.Length * 4]; Buffer.BlockCopy(t, 0, b, 0, b.Length); File.WriteAllBytes(inp, b);
        var psi = new System.Diagnostics.ProcessStartInfo("python3", $"{Path.Combine(dir, "run_model.py")} {inp} {outp}");
        System.Diagnostics.Process.Start(psi)!.WaitForExit();
        var ob = File.ReadAllBytes(outp); var o = new float[ob.Length / 4]; Buffer.BlockCopy(ob, 0, o, 0, ob.Length);
        return o;
    });
    var (ol, orr) = sep.Separate(l, r);
    var inter = new float[ol.Length * 2];
    for (int i = 0; i < ol.Length; i++) { inter[2 * i] = ol[i]; inter[2 * i + 1] = orr[i]; }
    File.WriteAllBytes(Path.Combine(dir, "cs_out.wav"), Wav.Encode16(inter, sr, 2));
    Console.WriteLine("       separação gravada em cs_out.wav");
}

// Troca de taxa: seno de 1 kHz a 48 kHz -> 16 kHz continua um seno de 1 kHz
{
    var s = Enumerable.Range(0, 48000).Select(i => (float)Math.Sin(2 * Math.PI * 1000 * i / 48000.0)).ToArray();
    var d = AudioTools.Resample(s, 48000, 16000);
    double err = 0;
    for (int i = 100; i < d.Length - 100; i++) err = Math.Max(err, Math.Abs(d[i] - Math.Sin(2 * Math.PI * 1000 * i / 16000.0)));
    Check("Troca de taxa 48k->16k", d.Length == 16000 && err < 0.01, $"erro={err:F4}");
}

// Leitura de respostas de exemplo
{
    // ShazamIO: formato bruto da API, sem chamadas de rede.
    var shazam = ShazamIoRecognizer.Parse(JsonNode.Parse("""
    {"matches":[{"id":"1"}],"track":{"title":"Maré Alta","subtitle":"Banda Exemplo",
      "images":{"coverarthq":"https://example.com/cover.jpg"},
      "sections":[{"type":"SONG","metadata":[{"title":"Album","text":"Horizonte"},{"title":"Released","text":"2024"}]}],
      "hub":{"options":[{"actions":[{"uri":"https://music.apple.com/us/album/example/1"}]}],
      "providers":[{"type":"SPOTIFY","actions":[{"uri":"spotify:track:0123456789abcdefghijkl"}]}]}}}
    """));
    Check("ShazamIO resposta completa", shazam != null && shazam.Provider == "ShazamIO" && shazam.Title == "Maré Alta" && shazam.Artist == "Banda Exemplo" && shazam.Album == "Horizonte" && shazam.Year == "2024" && shazam.CoverUrl == "https://example.com/cover.jpg" && shazam.AppleMusicUrl != null && shazam.SpotifyUrl == "https://open.spotify.com/track/0123456789abcdefghijkl");
    var faixa = new RecognitionResult { Title = "Moonlight", Artist = "Kali Uchis" };
    Check("Prévia do iTunes ignora outra música", PreviewLookup.Pick(JsonNode.Parse("""{"results":[{"trackName":"Moonlight","artistName":"Outra Pessoa","previewUrl":"https://a/1"},{"trackName":"Moonlight (Remix)","artistName":"Kali Uchis","previewUrl":"https://a/2"}]}"""), faixa) == "https://a/2");
    Check("Prévia do Deezer", PreviewLookup.Pick(JsonNode.Parse("""{"data":[{"title":"Moonlight","artist":{"name":"Kali Uchis"},"preview":"https://d/1"}]}"""), faixa) == "https://d/1");
    Check("Sem prévia", PreviewLookup.Pick(JsonNode.Parse("""{"data":[{"title":"Moonlight","artist":{"name":"Kali Uchis"},"preview":""}]}"""), faixa) == null);
    Check("ShazamIO sem resultado", ShazamIoRecognizer.Parse(JsonNode.Parse("""{"matches":[]}""")) == null);
    Check("ShazamIO sem metadados opcionais", ShazamIoRecognizer.Parse(JsonNode.Parse("""{"track":{"title":"X","subtitle":"Y"}}"""))?.Title == "X");
    try { ShazamIoRecognizer.Parse(JsonNode.Parse("""{"error":"offline"}""")); Check("ShazamIO resposta inválida", false); }
    catch (RecognitionException) { Check("ShazamIO resposta inválida", true); }
    var links = new RecognitionResult { Title = "Maré Alta", Artist = "Banda Exemplo" };
    Check("Spotify app: busca", MusicLinks.SpotifyApp(links) == "spotify:search:Mar%C3%A9%20Alta%20Banda%20Exemplo");
    Check("Spotify app: faixa", MusicLinks.SpotifyApp(new RecognitionResult { Title = "a", SpotifyUrl = "https://open.spotify.com/intl-pt/track/0123456789abcdefghijkl" }) == "spotify:track:0123456789abcdefghijkl");
    Check("YouTube: id do vídeo", YouTubeVideoLookup.VideoId("https://youtu.be/lYBUbBu4W08?autoplay=1") == "lYBUbBu4W08"
        && YouTubeVideoLookup.VideoId("https://www.youtube.com/watch?si=x&v=lYBUbBu4W08") == "lYBUbBu4W08"
        && YouTubeVideoLookup.VideoId("https://evil.example/watch?v=lYBUbBu4W08") == null);
    Check("YouTube: resposta do Shazam", YouTubeVideoLookup.FromShazam(JsonNode.Parse("""{"caption":"x","actions":[{"name":"video:youtube","uri":"https://youtu.be/lYBUbBu4W08?autoplay=1"}]}""")) == "lYBUbBu4W08");
    var withVideo = ShazamIoRecognizer.Parse(JsonNode.Parse("""{"track":{"title":"X","subtitle":"Y","sections":[{"type":"VIDEO","youtubeurl":"https://cdn.shazam.com/video/v3/-/GB/web/123/youtube/video?q=X"}]}}"""));
    Check("ShazamIO guarda o endereço do vídeo", withVideo?.ShazamVideoLookupUrl == "https://cdn.shazam.com/video/v3/-/GB/web/123/youtube/video?q=X");
    Check("Links de busca", MusicLinks.Spotify(links) == "https://open.spotify.com/search/Mar%C3%A9%20Alta%20Banda%20Exemplo");
}

// Sessão de escuta: reconhecedor falso que só acerta com o áudio isolado
{
    var fake = new FakeRecognizer();
    int isolations = 0;
    var session = new ListenSession(fake, (l, r, ct) => { isolations++; fake.Isolated = true; return Task.FromResult((l, r)); }, 48000, 2)
    { FirstTryAfterSeconds = 1, RetryEverySeconds = 1 };
    var tone = new float[48000 * 2 * 2];
    for (int i = 0; i < tone.Length / 2; i++) tone[2 * i] = tone[2 * i + 1] = (float)(0.2 * Math.Sin(i * 0.05));
    session.Feed(tone);
    var found = session.RunAsync(TimeSpan.FromSeconds(10), null, CancellationToken.None).Result;
    Check("Sessão tenta isolar e encontra", found != null && found.UsedSeparation && isolations == 1);

    // Alternando (ShazamIO): 1ª tentativa só com o original, 2ª só com o isolado
    var fake2 = new FakeRecognizer();
    int isolations2 = 0;
    var alt = new ListenSession(fake2, (l, r, ct) => { isolations2++; fake2.Isolated = true; return Task.FromResult((l, r)); }, 48000, 2)
    { FirstTryAfterSeconds = 1, RetryEverySeconds = 1, AlternateIsolation = true };
    var second = new float[48000 * 2];
    for (int i = 0; i < second.Length / 2; i++) second[2 * i] = second[2 * i + 1] = (float)(0.2 * Math.Sin(i * 0.05));
    var feeding = Task.Run(async () => { for (int k = 0; k < 8; k++) { alt.Feed(second); await Task.Delay(150); } });
    var found2 = alt.RunAsync(TimeSpan.FromSeconds(10), null, CancellationToken.None).Result;
    feeding.Wait();
    Check("Alternando: original primeiro, isolado depois", found2 != null && found2.UsedSeparation && isolations2 == 1 && fake2.Calls == 2);
}

// Histórico: desfazer devolve a música ao lugar dela
{
    var fav = new Passarinho.Core.Storage.History();
    fav.Add(new RecognitionResult { Title = "a", Artist = "x", Favorita = true });
    fav.Add(new RecognitionResult { Title = "b", Artist = "x" });
    fav.Add(new RecognitionResult { Title = "c", Artist = "x" }, 2);
    Check("Histórico cheio não perde favorita", string.Join("", fav.Items.Select(x => x.Title)) == "ca");
    fav.Add(new RecognitionResult { Title = "A", Artist = "x" });
    fav.Clear();
    Check("Limpar mantém a favorita achada de novo", fav.Items.Count == 1 && fav.Items[0].Title == "A" && fav.Items[0].Favorita);
    var h = new Passarinho.Core.Storage.History();
    var hora = DateTimeOffset.Now;
    foreach (int i in new[] { 3, 2, 1 }) h.Add(new RecognitionResult { Title = "M" + i, Artist = "A", FoundAt = hora.AddHours(-i) });
    string Ordem() => string.Concat(h.Items.Select(x => x.Title));
    bool volta = true;
    foreach (var r in h.Items.ToArray()) { h.Remove(r); h.Restore(r); volta &= Ordem() == "M1M2M3"; }
    Check("Histórico: apagar e desfazer mantém a ordem", volta, Ordem());
}

// traduções: todo T("…") e F($"…") do código tem inglês, com os mesmos valores, e a tabela não guarda sobras
{
    var pasta = new DirectoryInfo(AppContext.BaseDirectory);
    while (pasta != null && !File.Exists(Path.Combine(pasta.FullName, "Passarinho.sln"))) pasta = pasta.Parent;
    var fontes = Directory.GetFiles(Path.Combine(pasta!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
        .Where(f => !f.Contains(@"\obj\") && !f.Contains(@"\bin\") && !f.EndsWith("Idioma.cs")).Select(File.ReadAllText).ToList();
    var chaves = new HashSet<string>();
    foreach (var s in fontes)
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, @"\b(T\(""|F\(\$"")"))
        {
            // o texto entre aspas; cada {valor} vira {0}, {1}…, como no FormattableString
            var k = new System.Text.StringBuilder(); int n = 0;
            for (int i = m.Index + m.Length; s[i] != '"'; i++)
            {
                if (s[i] == '\\') { i++; k.Append(s[i] switch { 'n' => '\n', 't' => '\t', var c => c }); continue; }
                if (s[i] != '{' || m.Value[0] == 'T') { k.Append(s[i]); continue; }
                int d = 0, formato = -1; bool aspas = false;
                for (i++; aspas || d > 0 || s[i] != '}'; i++)
                {
                    if (s[i] == '"') aspas = !aspas;
                    else if (aspas) continue;
                    else if (s[i] is '(' or '[' or '{') d++;
                    else if (s[i] is ')' or ']' or '}') d--;
                    else if (s[i] == ':' && d == 0) formato = i;
                }
                k.Append('{').Append(n++).Append(formato < 0 ? "" : s[formato..i]).Append('}');
            }
            chaves.Add(k.ToString());
        }
    static string Valores(string t) => string.Join(" ", System.Text.RegularExpressions.Regex.Matches(t, @"\{\d[^}]*\}").Select(x => x.Value).Order());
    var faltam = chaves.Where(k => !Idioma.En.ContainsKey(k)).ToList();
    var sobram = Idioma.En.Keys.Where(k => !chaves.Contains(k) && !fontes.Any(s => s.Contains($"\"{k}\""))).ToList();
    Check("traduções: nenhuma falta", chaves.Count > 200 && faltam.Count == 0, $"{chaves.Count} textos {string.Join(" | ", faltam)}");
    Check("traduções: nenhuma sobra", sobram.Count == 0, string.Join(" | ", sobram));
    Check("traduções: mesmos valores", Idioma.En.All(x => Valores(x.Key) == Valores(x.Value)), string.Join(" | ", Idioma.En.Where(x => Valores(x.Key) != Valores(x.Value)).Select(x => x.Key)));
    Idioma.Aplicar("en"); string en = T("Tentar de novo") + F($"Passo {1} de {4}"); string? loja = Idioma.Loja;
    Idioma.Aplicar("pt");
    Check("traduções: troca e volta", en == "Try againStep 1 of 4" && loja == "US" && T("Tentar de novo") == "Tentar de novo" && Idioma.Loja == "BR");
}

Console.WriteLine(failures == 0 ? "\nTodos os testes passaram." : $"\n{failures} teste(s) falharam.");
return failures == 0 ? 0 : 1;

sealed class FakeRecognizer : IRecognizer
{
    public bool Isolated;
    public int Calls;
    public string Name => "falso";
    public Task<RecognitionResult?> RecognizeAsync(float[] mono16k, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Isolated ? new RecognitionResult { Title = "X", Artist = "Y" } : null);
    }
}
