using System.Text.Json;
using System.Text.Json.Serialization;
using Passarinho.Core.Recognition;

namespace Passarinho.Core.Storage;

public enum CloseBehavior { Quit, Tray }

public enum ShortcutKind { Keyboard, MouseButton }

/// <summary>Atalho global. Teclado: modificadores + tecla (código virtual do Windows). Mouse: botão lateral 1 ou 2.</summary>
public sealed class Shortcut
{
    public ShortcutKind Kind { get; set; } = ShortcutKind.Keyboard;
    public bool Ctrl { get; set; } = true;
    public bool Shift { get; set; } = true;
    public bool Alt { get; set; }
    public bool Win { get; set; }
    /// <summary>Código virtual da tecla (VK). 0x4F = O.</summary>
    public int VirtualKey { get; set; } = 0x4F;
    public string KeyName { get; set; } = "O";
    /// <summary>1 = botão lateral "voltar" (XButton1), 2 = "avançar" (XButton2).</summary>
    public int MouseButton { get; set; }

    public string Describe()
    {
        if (Kind == ShortcutKind.MouseButton)
            return MouseButton == 1 ? T("Botão lateral do mouse (voltar)") : T("Botão lateral do mouse (avançar)");
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        if (Win) parts.Add("Win");
        parts.Add(T(KeyName)); // guardado em português
        return string.Join(" + ", parts);
    }

    public IEnumerable<string> Parts()
    {
        if (Kind == ShortcutKind.MouseButton) { yield return Describe(); yield break; }
        if (Ctrl) yield return "Ctrl";
        if (Shift) yield return "Shift";
        if (Alt) yield return "Alt";
        if (Win) yield return "Win";
        yield return T(KeyName);
    }
}

public sealed class AppSettings
{
    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.Quit;
    public bool StartWithWindows { get; set; }
    /// <summary>Tempo de escuta (o último escolhido). 0 = manual (até parar ou encontrar); senão, segundos.</summary>
    public int DefaultSeconds { get; set; }
    public bool IsolateMusic { get; set; } = true;
    /// <summary>A apresentação da primeira vez já foi vista ou pulada.</summary>
    public bool ViuApresentacao { get; set; }
    /// <summary>Volume do trecho, em % do volume do app no Windows.</summary>
    public int VolumeTrecho { get; set; } = 50;
    /// <summary>A pessoa já passou pela barra de volume, ou já foi avisada dela no primeiro play.</summary>
    public bool ViuVolume { get; set; }
    /// <summary>"pt", "en" ou "auto" (o idioma do Windows).</summary>
    public string Idioma { get; set; } = "auto";
    /// <summary>Tema visual: Waves (padrão), Horizon ou Minimum.</summary>
    public string Theme { get; set; } = "Waves";
    /// <summary>A cor da linha de luz do Minimum, em RRGGBB.</summary>
    public string MinimumColor { get; set; } = "F5A623";
    /// <summary>Botão YouTube Music abre a música no app ytm-rs (quando instalado).</summary>
    public bool OpenYouTubeMusicInYtmRs { get; set; }
    /// <summary>Botão Spotify abre no app do Spotify (quando instalado) em vez do site.</summary>
    public bool OpenSpotifyInApp { get; set; } = true;
    public Shortcut Shortcut { get; set; } = new();
    /// <summary>"pc" ou o nome (para mostrar) do programa escolhido por último.</summary>
    public string LastSource { get; set; } = "pc";
    /// <summary>Nome do processo do último programa escolhido (ex.: "chrome").</summary>
    public string LastProcessName { get; set; } = "";
    public double WindowWidth { get; set; } = 420;
    public double WindowHeight { get; set; } = 720;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
}

/// <summary>Lê e grava arquivos JSON na pasta de dados do app (%APPDATA%\Passarinho).</summary>
public sealed class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Folder { get; }

    public JsonStore(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
    }

    public static JsonStore Default(string appFolder = "Passarinho") =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), appFolder));

    public T Load<T>(string name) where T : new()
    {
        try
        {
            var path = Path.Combine(Folder, name);
            if (!File.Exists(path)) return new T();
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
        }
        catch
        {
            return new T(); // arquivo corrompido: volta ao padrão
        }
    }

    /// <summary>Grava o arquivo. Falhar ao gravar não derruba o app.</summary>
    public bool Save<T>(string name, T value)
    {
        try
        {
            var path = Path.Combine(Folder, name);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
            File.Move(tmp, path, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

public sealed class History
{
    public List<RecognitionResult> Items { get; set; } = new();

    public void Add(RecognitionResult r, int max = 500)
    {
        bool Mesma(RecognitionResult x) => string.Equals(x.Title, r.Title, StringComparison.OrdinalIgnoreCase)
                                        && string.Equals(x.Artist, r.Artist, StringComparison.OrdinalIgnoreCase);
        r.Favorita |= Items.Any(x => Mesma(x) && x.Favorita); // achar de novo não desfavorita
        Items.RemoveAll(Mesma);
        Items.Insert(0, r);
        // cheio, sai a mais antiga que não é favorita
        for (int i; Items.Count > max && (i = Items.FindLastIndex(x => !x.Favorita)) > 0;) Items.RemoveAt(i);
    }

    /// <summary>Apaga tudo menos as favoritas.</summary>
    public void Clear() => Items.RemoveAll(x => !x.Favorita);

    /// <summary>Devolve uma música apagada ao lugar dela: a lista vai da mais nova para a mais antiga.</summary>
    public void Restore(RecognitionResult r)
    {
        int i = Items.FindIndex(x => x.FoundAt < r.FoundAt);
        Items.Insert(i < 0 ? Items.Count : i, r);
    }

    /// <summary>Apaga uma música do histórico (a mesma que está na lista, ou uma igual: mesmo nome, artista e hora).</summary>
    public bool Remove(RecognitionResult r) =>
        Items.Remove(r) || Items.RemoveAll(x => x.Title == r.Title && x.Artist == r.Artist && x.FoundAt == r.FoundAt) > 0;
}
