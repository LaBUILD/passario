using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Cena;
using Passarinho.App.Services;
using Passarinho.Core.Recognition;

namespace Passarinho.App.Views;

/// <summary>O andamento da escuta em palavras e em luz. Vale para a janela e para a mini janela.</summary>
public static class Andamento
{
    private static Listener L => AppServices.Listener;
    private static DateTime _separando;

    /// <summary>Já dá para ver a voz saindo: um segundo depois de a separação começar.</summary>
    public static bool VozSaindo => L.Fase == ListenPhase.Isolating && (DateTime.UtcNow - _separando).TotalSeconds > 1;
    public static void Marcar() { if (L.Fase != ListenPhase.Isolating) _separando = DateTime.MaxValue; else if (_separando == DateTime.MaxValue) _separando = DateTime.UtcNow; }

    public static (string Titulo, string Frase) Textos => App.Current.Chegando != null ? (T("Encontrei"), "") : L.Fase switch
    {
        ListenPhase.Found => (T("Encontrei"), ""),
        ListenPhase.Isolating => (T("Separando a voz"), T("A próxima busca usa só a música, sem a fala.")),
        ListenPhase.Querying => (T("Procurando a música"), L.Isolada ? T("Desta vez só com a música, sem a voz.") : T("Comparando o trecho com o catálogo do serviço.")),
        _ when L.Silencio => (T("Nenhum som tocando ainda"), F($"Dê play no vídeo ou na música. O {AppInfo.Name} começa assim que ouvir algo.")),
        _ when L.Tentativas.Count > 0 => (T("Ainda não reconheci"), T("Continuo escutando. A próxima tentativa sai em alguns segundos.")),
        _ => (T("Escutando"), AppServices.Settings.IsolateMusic ? F($"Tem voz por cima? O {AppInfo.Name} tenta de novo só com a música.") : T("A primeira tentativa sai com alguns segundos de som.")),
    };

    public static Humor Humor(bool sobre)
    {
        var h = new Humor { Tilt = .6f, Ativ = 1, Grav = .28f + (float)Math.Min(.72, L.Segundos / 16) };
        bool achou = App.Current.Chegando != null || L.Fase == ListenPhase.Found;
        h = achou ? h with { Ganho = .25f, Tilt = .2f, Brilho = 1.7f } : L.Fase switch
        {
            ListenPhase.Isolating => h with { Ganho = .9f, Iso = VozSaindo ? 1 : 0 },
            ListenPhase.Querying => h with { Ganho = .75f },
            _ => L.Silencio ? h with { Ganho = .05f, Brilho = .7f, Tilt = .35f } : h with { Ganho = 1 },
        };
        return sobre && !achou ? h with { Ic = 1, Para = 1 } : h;
    }
}

/// <summary>Escutando: o relógio, o que está acontecendo e as tentativas.</summary>
public sealed class ListeningView : CenaView
{
    private readonly Letra _relogio, _titulo, _frase;
    private readonly TextBlock _limite;
    private readonly StackPanel _hora = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _tentativas = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly Grid _lista = new() { MinHeight = 50 };
    private readonly Button _parar;
    private readonly DispatcherTimer _passo = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Listener _l = AppServices.Listener;

    public ListeningView(MainWindow main) : base(main)
    {
        Tocavel(T("Parar de escutar"), Main.Parar);
        _relogio = Ui.Relogio(78);
        _limite = Ui.Linha(_l.LimitSeconds > 0 ? F($"de {Ui.Clock(_l.LimitSeconds)}") : "", 16, false, "TextSoft").Em(10, 0, 0, 6);
        _limite.VerticalAlignment = VerticalAlignment.Bottom;
        _hora.Children.Add(_relogio);
        if (_l.LimitSeconds > 0) _hora.Children.Add(_limite);
        Fala.Children.Add(_hora);
        Fala.Children.Add(_titulo = Ui.Secao("").Em(0, 16));
        Fala.Children.Add(_frase = Ui.Paragrafo("").Em(0, 8));
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_titulo, System.Windows.Automation.AutomationLiveSetting.Polite);

        _lista.Children.Add(_tentativas);
        _parar = Ui.Botao("GhostButton", "IcoStop", T("Parar de escutar"), Main.Parar);
        Lateral = Ui.Pilha(_lista, _parar.Em(0, 16));
        Base.Children.Add(Lateral);

        _l.Status += Andou;
        _passo.Tick += (_, _) => Passo();
        _passo.Start();
        Pintar();
    }

    protected override (double, double) Estreito => (.47, .27);
    protected override (double, double) NaLarga => ThemeService.IsHorizon ? (.26, .37) : ThemeService.IsMinimum ? (.22, .42) : (.29, .36);
    protected override double Sobe => -.02;
    public override Action? Voltar => Main.Parar;
    public override Humor Humor => Andamento.Humor(Sobre);
    public override void Focar() => _parar.Focus();
    private void Andou(ListenStatus st) => Pintar();

    private bool _saindo;
    private void Passo()
    {
        _relogio.Texto = Ui.Clock(_l.Segundos);
        // o disco vai sendo gravado, e a voz começa a sair um instante depois
        if (Andamento.VozSaindo != _saindo || (int)(_l.Segundos * 10) % 10 == 0) { _saindo = Andamento.VozSaindo; Main.Animar(); }
    }

    public void Pintar()
    {
        Andamento.Marcar();
        (_titulo.Texto, _frase.Texto) = Andamento.Textos;
        _tentativas.Children.Clear();
        foreach (var t in _l.Tentativas.TakeLast(3))
        {
            string cor = t.Achou == null ? "Text" : "Faint";
            var g = new DockPanel { Margin = new(0, 2, 0, 2) };
            var fim = Ui.Linha(t.Achou switch { true => T("achou"), false => T("não achou"), _ => _l.Fase == ListenPhase.Isolating ? T("separando") : T("procurando") }, 14, false, cor);
            DockPanel.SetDock(fim, Dock.Right);
            g.Children.Add(fim);
            g.Children.Add(Ui.Linha(F($"{t.N}ª tentativa, {(t.Isolada ? T("só a música") : T("som original"))}"), 14, false, cor));
            _tentativas.Children.Add(g);
        }
        Main.Animar();
    }

    protected override void Arruma()
    {
        _relogio.Tamanho = Larga ? Math.Clamp(W * .094, 84, 150) : Math.Clamp(W * .18, 60, 78);
        _frase.MaxWidth = LarguraFrase;
        _frase.MinHeight = Larga ? 0 : 46;
        base.Arruma();
        _hora.HorizontalAlignment = Larga ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Lateral!.Width = LarguraLateral;
    }

    public override void Dispose()
    {
        _passo.Stop();
        _l.Status -= Andou;
    }
}

/// <summary>Como a escuta terminou sem música.</summary>
public sealed record Fim(bool Erro, string Titulo, string Texto)
{
    public static Fim Nada => new(false, T("Não encontrei"), T("Tente de novo com o som um pouco mais alto, ou num trecho em que a música apareça mais."));
}

/// <summary>Não encontrou, ou deu erro: tentar de novo e consertar.</summary>
public sealed class EndView : CenaView
{
    private readonly Fim _fim;
    private readonly Letra _titulo, _frase;
    private readonly Button _deNovo;

    public EndView(MainWindow main, Fim fim) : base(main)
    {
        _fim = fim;
        Tocavel(T("Tentar de novo"), Main.TentarDeNovo);
        Fala.Children.Add(_titulo = Ui.Titulo(fim.Titulo, 48));
        Fala.Children.Add(_frase = Ui.Paragrafo(fim.Texto).Em(0, 8));
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_titulo, System.Windows.Automation.AutomationLiveSetting.Assertive);
        _deNovo = Ui.Botao("PrimaryButton", "IcoReset", T("Tentar de novo"), Main.TentarDeNovo);
        bool shazam = fim.Erro;
        var outra = shazam ? Ui.Botao("GhostButton", "IcoRepair", T("Reparar o ShazamIO"), Main.OfferShazamInstall) : Ui.Botao("GhostButton", "IcoSettings", T("Mudar fonte ou tempo"), Main.ShowSource);
        Lateral = Ui.Pilha(_deNovo, outra.Em(0, ThemeService.IsMinimum ? 24 : 16));
        Base.Children.Add(Lateral);
    }

    public override Humor Humor => _fim.Erro ? new() { Ic = 1, Tilt = .2f, Err = 1, Brilho = .8f } : new() { Ic = 1, Tilt = .2f, Brilho = .45f, Luz = .85f };
    public override void Focar() => _deNovo.Focus();

    protected override void Arruma()
    {
        // no Waves largo o texto divide a linha com os botões: a frase inteira precisa de letra menor
        _titulo.Tamanho = Larga && ThemeService.IsWaves ? Math.Clamp(W * .044, 40, 80) : TamanhoTitulo(W, Larga);
        _frase.MaxWidth = LarguraFrase;
        base.Arruma();
        Lateral!.Width = LarguraLateral;
    }
}
