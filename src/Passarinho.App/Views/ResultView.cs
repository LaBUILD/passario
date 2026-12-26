using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Passarinho.App.Audio;
using Passarinho.App.Cena;
using Passarinho.App.Services;
using Passarinho.Core.Recognition;

namespace Passarinho.App.Views;

/// <summary>A música encontrada: a capa está dentro do núcleo, e daqui ela abre em cada serviço.</summary>
public sealed class ResultView : Tela
{
    private readonly RecognitionResult _r;
    private readonly bool _daLista, _doInicio;
    private readonly Fundo _sombra = new();
    private readonly Grid _ficha = new();
    private readonly StackPanel _info = new();
    private readonly Letra _titulo, _artista;
    private readonly Letra? _quando;
    private readonly Peca _servicos;
    private readonly Grid _teclas = new(), _pe = new();
    private readonly Button _ouvir, _anterior, _proxima, _favorita;
    private Button? _foco;
    private readonly StackPanel _toca = new() { Orientation = Orientation.Horizontal };
    private static string OuvirNome => T("Ouvir um trecho");
    private readonly List<(Button B, TextBlock Nome, TextBlock Onde, Ico Abre)> _links = new();

    public ResultView(MainWindow main, RecognitionResult r, bool fromHistory = false, bool fromHome = false) : base(main)
    {
        _r = r; _daLista = fromHistory; _doInicio = fromHome;
        Children.Add(Todo(_sombra));
        Children.Add(Nucleo);
        Children.Add(_ficha);
        Nucleo.Child = new Border();

        _titulo = Ui.Titulo(r.Title, 48);
        _artista = Ui.Paragrafo(r.Artist, 16, "Text");
        _artista.Peso = FontWeights.SemiBold;
        _info.Children.Add(_titulo);
        _info.Children.Add(_artista);
        string album = string.Join(", ", new[] { r.Album, r.Year }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (album.Length > 0) _info.Children.Add(Ui.Paragrafo(album, 14).Em(0, 4));
        // na larga a data já está na lista ao lado, e a recém-encontrada é de agora
        if (fromHistory)
        {
            var dia = r.FoundAt.ToLocalTime().Date;
            string quando = dia == DateTime.Today ? F($"hoje às {Ui.Hora(r.FoundAt)}") : dia == DateTime.Today.AddDays(-1) ? F($"ontem às {Ui.Hora(r.FoundAt)}") : F($"em {Ui.Dia(r.FoundAt)}");
            _info.Children.Add(_quando = Ui.Paragrafo(F($"Encontrada {quando}"), 14).Em(0, 4));
        }

        var s = AppServices.Settings;
        bool ytm = s.OpenYouTubeMusicInYtmRs && ExternalApps.YtmRsPath != null, app = s.OpenSpotifyInApp && ExternalApps.SpotifyInstalled;
        Servico("Spotify", "#1ed760", app ? T("no app") : T("no site"), app ? AbrirSpotify : () => AppServices.OpenUrl(MusicLinks.Spotify(r)));
        Servico("Apple Music", "#fa4b62", T("no site"), () => AppServices.OpenUrl(MusicLinks.AppleMusic(r)));
        Servico("YouTube Music", "#ff3b3b", ytm ? T("no ytm-rs") : T("no site"), ytm ? AbrirYtmRs : () => AppServices.OpenUrl(MusicLinks.YouTubeMusic(r)));
        Servico("Deezer", "#a855ff", T("no site"), () => AppServices.OpenUrl(MusicLinks.Deezer(r)));
        Servico(r.YouTubeVideoUrl != null || r.ShazamVideoLookupUrl != null ? T("Assistir ao clipe") : T("Procurar o clipe"), "#ff3b3b", T("no YouTube"), AbrirClipe);
        _servicos = new Peca { CornerRadius = Ui.Rec<CornerRadius>("RServicos"), Padding = Ui.Rec<Thickness>("ServicosDentro"), Child = _teclas };
        if (!ThemeService.IsMinimum) { _servicos.Background = Ui.Cor("Poco"); _servicos.Sombra = Ui.Rec<Sombras>("BordaPoco"); }

        double vao = ThemeService.IsMinimum ? 16 : 8;
        _pe.ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
        _pe.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _pe.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _pe.Children.Add(Ui.Botao("PrimaryButton", "IcoWave", T("Escutar outra"), Main.TentarDeNovo));
        _pe.Children.Add(Ui.SoIcone("GhostButton", "IcoCopy", T("Copiar nome"), Copiar).Em(vao).Na(0, 1));
        if (fromHistory) _pe.Children.Add(Ui.SoIcone("TeclaPerigo", "IcoTrash", T("Apagar música"), () => Main.Apagar(r)).Em(vao).Na(0, 2));

        // só para quem veio da lista, em cima dos serviços: o play é a mesma peça do botão de energia do início; as setas seguem a ordem da lista
        _anterior = Ui.SoIcone("Quieto", "IcoAntes", T("Música anterior da lista"), () => Passar(-1), 44);
        _ouvir = Ui.Botao("Energia", new Grid(), OuvirNome, Ouvir);
        PintarOuvir("IcoPlay", OuvirNome);
        _proxima = Ui.SoIcone("Quieto", "IcoDepois", T("Próxima música da lista"), () => Passar(1), 44);
        _ouvir.Margin = new(20, 0, 20, 0);
        foreach (var b in new[] { _anterior, _ouvir, _proxima }) _toca.Children.Add(b);
        int onde = Posicao;
        var ordem = Ordem;
        _anterior.IsEnabled = onde > 0;
        _proxima.IsEnabled = onde >= 0 && onde < ordem.Count - 1;
        // a escolhida, a anterior e a próxima, cada uma por sua conta: passar entre elas é na hora
        if (fromHistory)
        {
            Previa.Preparar(r);
            if (_anterior.IsEnabled) Previa.Preparar(ordem[onde - 1]);
            if (_proxima.IsEnabled) Previa.Preparar(ordem[onde + 1]);
        }

        foreach (var b in new[] { _anterior, _proxima }) { ((Ico)b.Content).Width = ((Ico)b.Content).Height = 22; if (!b.IsEnabled) b.Opacity = .35; }

        for (int i = 0; i < 5; i++) _ficha.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _ficha.Children.Add(_info.Na(1)); _ficha.Children.Add(_servicos.Na(3)); _ficha.Children.Add(_pe.Na(4));

        // no canto de cima, para não apertar os botões de baixo
        _favorita = Ui.SoIcone("Quieto", "IcoStar", T("Favoritar"), Favoritar, 44).Em(0, 48, 12);
        _favorita.HorizontalAlignment = HorizontalAlignment.Right;
        _favorita.VerticalAlignment = VerticalAlignment.Top;
        PintarEstrela();
        Children.Add(Todo(_favorita));
    }

    public override Humor Humor => new() { Capa = 1, Ativ = .55f, Ganho = .7f, Tilt = .14f, Grav = 1 };
    public override RecognitionResult Musica => _r;
    public override Action Voltar => () => { if (_daLista && !_doInicio && !Larga) Main.ShowHistory(); else Main.ShowHome(); };

    public override void Dispose() => Previa.Parar();

    private IList<RecognitionResult> Ordem => _doInicio ? AppServices.History.Items : ListaMusicas.Ordem(_r);
    private int Posicao => Ordem.IndexOf(_r);

    private void Favoritar()
    {
        _r.Favorita = !_r.Favorita;
        AppServices.SaveHistory();
        PintarEstrela();
        Main.HistoricoMudou();
    }

    private void PintarEstrela()
    {
        string nome = _r.Favorita ? T("Tirar das favoritas") : T("Favoritar");
        _favorita.Content = new Ico { Data = Ui.Rec<Geometry>("IcoStar"), Width = 22, Height = 22, Cheio = _r.Favorita };
        _favorita.ToolTip = nome;
        AutomationProperties.SetName(_favorita, nome);
    }

    private void Passar(int lado)
    {
        var lista = Ordem;
        int i = lista.IndexOf(_r) + lado;
        if (i < 0 || i >= lista.Count) return;
        bool tocando = Previa.Ativa;
        Main.ShowResultFromHistory(lista[i]);
        if (Main.Aberta is not ResultView nova || nova == this) return;
        // quem passa pelo teclado continua na mesma seta; na ponta, no play
        var seta = lado < 0 ? nova._anterior : nova._proxima;
        nova._foco = seta.IsEnabled ? seta : nova._ouvir;
        if (tocando) nova.Ouvir();
    }

    public override void Focar() => _foco?.Focus();

    private void Ouvir()
    {
        if (Previa.Ativa) { Previa.Parar(); return; }
        if (AppServices.Listener.IsListening) { Main.ShowToast(T("Pare a escuta para ouvir o trecho.")); return; }
        PintarOuvir("IcoStop", T("Parar o trecho"));
        Previa.Tocar(_r, () => PintarOuvir("IcoPlay", OuvirNome), m => Main.ShowToast(m));
        var s = AppServices.Settings;
        if (s.ViuVolume) return;
        s.ViuVolume = true;
        AppServices.SaveSettings();
        Main.ShowToast(F($"Trecho a {s.VolumeTrecho}% do volume."), T("Ajustar"), Main.ShowVolume);
    }

    private void PintarOuvir(string icone, string nome)
    {
        _ouvir.Content = new Ico { Data = Ui.Rec<Geometry>(icone), Width = 18, Height = 18, Thickness = 2 };
        _ouvir.ToolTip = nome;
        AutomationProperties.SetName(_ouvir, nome);
    }

    private void Servico(string nome, string cor, string onde, Action abrir)
    {
        var g = new Grid();
        var n = Ui.Linha(nome, 16, true);
        var o = Ui.Linha(onde, 14, false, "TextSoft");
        var i = new Ico { Data = Ui.Rec<Geometry>("IcoExternal"), Width = 16, Height = 16 };
        g.Children.Add(n); g.Children.Add(o); g.Children.Add(i);
        var b = Ui.Botao("Servico", g, $"{nome}, {onde}", abrir);
        b.Background = Tinta.Lisa(cor);
        _links.Add((b, n, o, i));
        _teclas.Children.Add(b);
    }

    protected override void Arruma()
    {
        bool minimo = ThemeService.IsMinimum, compacta = Larga && H <= 780;
        int longo = _r.Title.Length;
        // perto do menor tamanho da larga, o vão do meio cede para "Escutar outra" e os serviços caberem inteiros
        const double Texto = 300;
        double meio = Math.Clamp(W * .07 - Math.Max(0, 1120 - W) * .17, 40, 110);
        Nucleo.Lado = Larga && _daLista ? Math.Min(Math.Min(W * (minimo ? .33 : .32), H * .62), W - 304 - meio - Texto - 2 * Margem) : Larga ? Math.Min(W * (minimo ? .33 : .32), H * .62) : _daLista ? H * ((Baixa ? .27 : .29) - (ThemeService.IsWaves ? .015 : 0)) : minimo ? Math.Min(W * .6, H * .31) : Math.Min(W * .66, H * (Baixa ? .34 : .36));
        double vao = Larga ? compacta ? 16 : 24 : Baixa ? 12 : 16;
        if (Larga)
        {
            Linhas(Ui.Estrela());
            Colunas(Ui.Estrela(1.12), new(meio), Ui.Estrela());
            ColumnDefinitions[2].MinWidth = Texto + Margem;
            Nucleo.Na(); Nucleo.Margin = new(Margem, 40, 0, 0);
            _ficha.Na(0, 2); _ficha.VerticalAlignment = VerticalAlignment.Center; _ficha.Margin = new(0, 40, Margem, compacta ? 8 : 24);
        }
        else
        {
            Linhas(Ui.Estrela(), GridLength.Auto);
            Colunas(Ui.Estrela());
            Nucleo.Na(); Nucleo.Margin = new(0, 40, 0, 0);
            _ficha.Na(1); _ficha.VerticalAlignment = VerticalAlignment.Bottom; _ficha.Margin = new(24, 0, 24, Baixa ? 16 : 24);
        }
        _titulo.Tamanho = Larga ? longo > 60 ? 32 : longo > 20 ? Math.Clamp(W * .035, 32, 60) : Math.Clamp(W * .06, 44, 108) : longo > 60 ? Baixa ? 20 : 24 : longo > 20 ? 32 : Math.Clamp(W * .11, 34, 48);
        _artista.Tamanho = Larga ? 24 : 16;
        _artista.Margin = new(0, Larga ? 16 : 8, 0, 0);
        _artista.Entrelinha = Larga ? 1.25 : 1.45;
        foreach (var l in _info.Children.OfType<Letra>())
        {
            l.Alinha = Larga ? TextAlignment.Left : TextAlignment.Center;
            l.HorizontalAlignment = Larga ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        }
        if (_daLista)
        {
            if (_toca.Parent == null) _ficha.Children.Add(_toca.Na(2));
            _toca.HorizontalAlignment = HorizontalAlignment.Center;
            _toca.Margin = new(0, vao, 0, 0);
            _quando!.Visibility = Larga ? Visibility.Collapsed : Visibility.Visible;
        }
        _servicos.Margin = new(0, vao, 0, 0);
        _pe.Margin = new(0, vao + (Larga ? compacta ? 16 : 24 : Baixa ? 8 : 16), 0, 0);

        // uma coluna na janela larga; duas na estreita, com o clipe na linha toda
        _teclas.RowDefinitions.Clear(); _teclas.ColumnDefinitions.Clear();
        for (int i = 0; i < (Larga ? 5 : 3); i++) _teclas.RowDefinitions.Add(new() { Height = GridLength.Auto });
        for (int i = 0; i < (Larga ? 1 : 2); i++) _teclas.ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
        double alt = compacta || Baixa ? 40 : 48;
        for (int i = 0; i < _links.Count; i++)
        {
            var (b, nome, onde, abre) = _links[i];
            // abrir no site é o comum: só o que foge disso aparece escrito
            bool ultimo = i == _links.Count - 1, avisa = onde.Text != T("no site") && (Larga || !Baixa || ultimo), emLinha = Larga || ultimo || !avisa;
            b.Height = alt;
            SetRow(b, Larga ? i : i / 2); SetColumn(b, Larga ? 0 : i % 2); SetColumnSpan(b, ultimo && !Larga ? 2 : 1);
            b.Margin = new(!Larga && i % 2 == 1 ? 2 : 0, (Larga ? i : i / 2) > 0 ? 4 : 0, !Larga && i % 2 == 0 && !ultimo ? 2 : 0, 0);
            abre.Visibility = Larga ? Visibility.Visible : Visibility.Collapsed;
            onde.Visibility = avisa ? Visibility.Visible : Visibility.Collapsed;
            nome.VerticalAlignment = emLinha ? VerticalAlignment.Center : VerticalAlignment.Top;
            nome.HorizontalAlignment = HorizontalAlignment.Left;
            onde.HorizontalAlignment = emLinha ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            onde.VerticalAlignment = VerticalAlignment.Center;
            onde.Margin = emLinha ? new(0, 0, Larga ? 28 : 0, 0) : new(0, 20, 0, 0);
            abre.HorizontalAlignment = HorizontalAlignment.Right;
        }
        if (Larga) Caber();
        Sombrear();
    }

    /// <summary>Nome e artista compridos diminuem até a coluna caber na altura da janela.</summary>
    private void Caber()
    {
        double coluna = Math.Max(ColumnDefinitions[2].MinWidth, (W - 304 - ColumnDefinitions[1].Width.Value) / 2.12);
        for (; _titulo.Tamanho > 28; _titulo.Tamanho = Math.Max(28, _titulo.Tamanho - 4))
        {
            _ficha.Measure(new(coluna, double.PositiveInfinity));
            if (_ficha.DesiredSize.Height <= H) return;
            _artista.Tamanho = Math.Max(16, _artista.Tamanho - 2);
        }
    }

    private void Sombrear()
    {
        if (ThemeService.IsMinimum) return;
        bool sol = ThemeService.IsHorizon;
        SetRow(_sombra, Larga ? 0 : 1); SetRowSpan(_sombra, 1);
        _sombra.Margin = new(0, Larga ? 0 : -44, 0, 0);
        if (Larga)
            _sombra.Background = sol ? Tinta.Degrade(1, 0, 0, 0, (.34, "#0e1428eb"), (.44, "#0e1428bf"), (.54, "#0e142861"), (.63, "#0e14281f"), (.74, "#0e142800")) : Tinta.Degrade(1, 0, 0, 0, (.34, "#070e16f0"), (.62, "#070e1600"));
        else
        {
            double h = Math.Max(300, H * .5);
            _sombra.Background = sol ? Tinta.Degrade(0, 0, 0, 1, (0, "#0e142800"), (70 / h, "#0e1428b8"), (170 / h, "#0e1428eb")) : Tinta.Degrade(0, 0, 0, 1, (0, "#070e1600"), (60 / h, "#070e16c0"), (150 / h, "#070e16f5"));
        }
    }

    /// <summary>
    /// ytm-rs só abre músicas pelo link do vídeo (não aceita busca). O id vem do Shazam; sem ele,
    /// abre o ytm-rs e deixa o nome copiado para colar na busca.
    /// </summary>
    private async void AbrirYtmRs()
    {
        Main.ShowToast(T("Abrindo no ytm-rs…"));
        string? id = await YouTubeVideoLookup.ResolveAsync(AppServices.Http, _r, CancellationToken.None);
        if (id != null)
        {
            if (!ExternalApps.OpenInYtmRs(MusicLinks.YouTubeMusicWatch(id)))
                AppServices.OpenUrl(MusicLinks.YouTubeMusicWatch(id));
            return;
        }
        bool copied = false;
        try { Clipboard.SetText(_r.SearchQuery); copied = true; } catch { }
        if (ExternalApps.OpenInYtmRs(null))
            Main.ShowToast(copied
                ? T("Não achei o link direto. Abri o ytm-rs e copiei o nome: cole na busca (Ctrl + V).")
                : T("Não achei o link direto. Abri o ytm-rs: procure pelo nome da música."));
        else
            AppServices.OpenUrl(MusicLinks.YouTubeMusic(_r));
    }

    private void AbrirSpotify()
    {
        if (!ExternalApps.OpenInSpotify(MusicLinks.SpotifyApp(_r))) AppServices.OpenUrl(MusicLinks.Spotify(_r));
    }

    /// <summary>Clipe: usa o vídeo que o Shazam indica, quando tem; senão, a busca no YouTube.</summary>
    private async void AbrirClipe()
    {
        if (_r.YouTubeVideoUrl == null && _r.ShazamVideoLookupUrl != null)
            await YouTubeVideoLookup.ResolveAsync(AppServices.Http, _r, CancellationToken.None);
        AppServices.OpenUrl(MusicLinks.YouTubeClip(_r));
    }

    private void Copiar()
    {
        try
        {
            Clipboard.SetText($"{_r.Title} - {_r.Artist}");
            Main.ShowToast(T("Nome copiado."));
        }
        catch
        {
            Main.ShowToast(T("Não consegui copiar agora. Tente de novo."));
        }
    }
}
