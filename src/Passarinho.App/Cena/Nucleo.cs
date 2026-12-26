using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Passarinho.App.Cena;

/// <summary>O que o núcleo mostra em cada estado. Os nomes são os do protótipo (Redesign-Nucleo/app.js, humor).</summary>
public readonly record struct Humor
{
    public Humor() { }
    public float Tilt { get; init; } = .1f;
    public float Lig { get; init; } = 1;
    public float Ativ { get; init; }
    public float Ganho { get; init; }
    public float Capa { get; init; }
    public float Iso { get; init; }
    public float Err { get; init; }
    public float Ic { get; init; }
    public float Para { get; init; }
    public float Luz { get; init; } = 1;
    public float Grav { get; init; } = .28f;
    public float Brilho { get; init; } = 1;
}

/// <summary>
/// A cena de um tema: desenha em Direct3D (cena em HDR, brilho em cinco níveis, revelação) e mostra num <see cref="Tela"/>.
/// Desligada, ou parada no Minimum, não desenha nenhum quadro.
/// </summary>
public sealed unsafe class Nucleo : IDisposable
{
    private sealed record Arte(string Nome, double Ritmo, double Calma, double Quadro, bool Dorme);
    private static Arte Da(string tema) => tema switch
    {
        // 25% menos animado que o Waves, com o espectro amaciado: nada pisca, tudo ondula
        "Horizon" => new("horizon", .75, 5, 30, false),
        // parado, a imagem é fixa
        "Minimum" => new("minimum", .6, 9, 30, true),
        _ => new("waves", 1, 0, 14.5, false),
    };

    // posições em _p (agora) e _a (alvo)
    private const int X = 0, Y = 1, S = 2, Tilt = 3, Lig = 4, Ativ = 5, Capa = 6, Iso = 7, Err = 8, Ic = 9, Para = 10, Luz = 11, Grav = 12, Press = 13, Brilho = 14, Ganho = 15, L1 = 16, L2 = 19, L3 = 22, Total = 25;
    private static readonly double[] V = { 5.5, 5.5, 5.5, 2.6, 2.2, 2.4, 1.7, 1.5, 4, 7, 9, 5, .9, 7, 4, 3, 2.4, 2.4, 2.4, 2.4, 2.4, 2.4, 2.4, 2.4, 2.4 };

    private readonly Arte _arte;
    private readonly double[] _p = new double[Total], _a = new double[Total];
    private readonly double[] _macio = new double[64];
    private readonly float[] _eco = new float[128], _u = new float[Placa.Uniformes];
    private readonly Half[] _dados = new Half[256];
    private double _miraX, _miraY, _alvoMiraX, _alvoMiraY, _fluxo, _t, _fila;
    private bool _mexe, _rodando, _oculto = true;
    private TimeSpan _antes = TimeSpan.MinValue, _ultimo;

    public Som Som { get; } = new();
    private readonly Image _img = new() { Stretch = Stretch.Fill, SnapsToDevicePixels = true };
    /// <summary>O quadro que ocupa o lugar da cena (a imagem sozinha não teria tamanho antes do primeiro desenho).</summary>
    public Grid Tela { get; } = new() { IsHitTestVisible = false };
    /// <summary>Movimento reduzido no Windows: um retrato parado de cada estado.</summary>
    public bool Parado { get; set; } = !SystemParameters.ClientAreaAnimation;
    /// <summary>Quadros já desenhados e o tempo da placa por quadro, em milissegundos (para medir).</summary>
    public int Quadros { get; private set; }
    public double Ms { get; private set; }

    // ---------- placa ----------
    private struct Nivel { public IntPtr T, Le, Rt; public int W, H; }
    private Placa? _placa;
    private bool _semCena;
    private readonly Nivel[] _n = new Nivel[6];
    private Nivel _fim, _som;
    private IntPtr _capaTex;
    private readonly IntPtr[] _copia = new IntPtr[2], _tempo = new IntPtr[3];
    private int _vez;
    private WriteableBitmap? _bmp;
    private int _lw, _lh, _conta;
    private double _w, _h, _escala = 1, _d = 1;
    private bool _medindo;
    private (byte[] Px, int W, int H)? _capa;

    public Nucleo(string tema)
    {
        _arte = Da(tema);
        _p[S] = 90; _p[Luz] = _p[Brilho] = _p[Ic] = 1; _p[Grav] = .28;
        Array.Copy(_p, _a, Total);
        Tela.Children.Add(_img);
        Tela.SizeChanged += (_, e) => { _w = e.NewSize.Width; _h = e.NewSize.Height; Dimensionar(); Acordar(); };
    }

    /// <summary>Fora de vista, a cena larga a placa e a memória dela.</summary>
    public bool Oculto
    {
        get => _oculto;
        set
        {
            if (_oculto == value) return;
            _oculto = value;
            if (value) { Parar(); Soltar(false); _bmp = null; _img.Source = null; }
            else { _semCena = false; Dimensionar(); Acordar(); }
        }
    }

    public void Lugar(double x, double y, double raio, bool ja)
    {
        if (raio <= 0) return;
        _a[X] = x; _a[Y] = y; _a[S] = raio;
        if (ja) { _p[X] = x; _p[Y] = y; _p[S] = raio; }
        Acordar();
    }

    public void Alvo(in Humor h, bool ja = false)
    {
        _a[Tilt] = h.Tilt; _a[Lig] = h.Lig; _a[Ativ] = h.Ativ; _a[Ganho] = h.Ganho; _a[Capa] = h.Capa; _a[Iso] = h.Iso; _a[Err] = h.Err;
        _a[Ic] = h.Ic; _a[Luz] = h.Luz; _a[Grav] = h.Grav; _a[Brilho] = h.Brilho;
        // o "parar" nasce já pronto e some com a mesma forma: misturando aos poucos, a logo piscava no lugar dele
        if (h.Ic > 0 || ja) { _a[Para] = h.Para; if (_p[Ic] < .05) _p[Para] = h.Para; }
        if (ja) Array.Copy(_a, Tilt, _p, Tilt, Ganho - Tilt + 1);
        Acordar();
    }

    public void Luzes(Color a, Color b, Color c, bool ja = false)
    {
        void Poe(int i, Color k) { _a[i] = Math.Pow(k.R / 255.0, 2.2); _a[i + 1] = Math.Pow(k.G / 255.0, 2.2); _a[i + 2] = Math.Pow(k.B / 255.0, 2.2); }
        Poe(L1, a); Poe(L2, b); Poe(L3, c);
        if (ja) Array.Copy(_a, L1, _p, L1, 9);
        Acordar();
    }

    /// <summary>A capa que se forma no núcleo, em BGRA. Sem ela, um degradê com as cores da luz.</summary>
    public void Vestir((byte[] Px, int W, int H)? capa)
    {
        _capa = capa;
        Placa.Solta(ref _capaTex);
        if (capa is { } c && _placa != null) _capaTex = _placa.Imagem(c.Px, c.W, c.H);
        Acordar();
    }

    public void Tocar() { _p[Press] = 1; Acordar(); }
    public void Mirar(double x, double y) { _alvoMiraX = x; _alvoMiraY = y; Acordar(); }

    public void Acordar()
    {
        if (_oculto || _rodando || _semCena || _w < 1 || _h < 1) return;
        _antes = TimeSpan.MinValue;
        _rodando = true;
        CompositionTarget.Rendering += Quadro;
    }

    public void Parar()
    {
        if (!_rodando) return;
        _rodando = false;
        CompositionTarget.Rendering -= Quadro;
    }

    private void Quadro(object? sender, EventArgs e)
    {
        var agora = ((RenderingEventArgs)e).RenderingTime;
        if (agora == _ultimo) return;                              // o WPF às vezes avisa duas vezes do mesmo quadro
        _ultimo = agora;
        bool quieto = _p[Ativ] < .01 && _a[Ativ] < .01 && _p[Ganho] < .01;
        double min = quieto && !_mexe ? 30 : _arte.Quadro, bruto = _antes == TimeSpan.MinValue ? 1000 : (agora - _antes).TotalMilliseconds;
        if (bruto < min) return;
        double dt = Math.Min(.05, (_antes == TimeSpan.MinValue ? 16 : bruto) / 1000);
        _antes = agora;

        double mexe = 0;
        double Vai(double de, double para, double v)
        {
            double d = para - de;
            mexe = Math.Max(mexe, Math.Abs(d) / (1 + Math.Abs(para)));
            return Parado ? para : de + d * (1 - Math.Exp(-dt * v * _arte.Ritmo));
        }
        for (int i = 0; i < Total; i++) _p[i] = Vai(_p[i], _a[i], V[i]);
        _miraX = Vai(_miraX, _alvoMiraX, 4); _miraY = Vai(_miraY, _alvoMiraY, 4);
        _mexe = mexe > .002;

        if (!Parado) Avancar(dt);
        else { Som.T = 2.7; _t = _fluxo = 0; for (int i = 0; i < 80; i++) Avancar(1 / 60.0); }

        bool segue = _mexe || (!Parado && ((_p[Lig] > .01 && !_arte.Dorme) || _p[Ativ] > .01));
        try
        {
            Desenhar(!segue);
            _falhas = 0;
        }
        catch (Exception ex)
        {
            // placa reiniciada ou trocada: monta tudo de novo no próximo quadro. Insistiu em falhar, o app segue sem a cena
            Soltar(true);
            if (++_falhas > 2) { _semCena = true; Parar(); CrashLog.Write(ex); }
            return;
        }
        if (!segue) Parar();
    }
    private int _falhas;

    private void Avancar(double dt)
    {
        Som.Passo(dt, _p[Ganho]);
        dt *= _arte.Ritmo;
        if (_arte.Calma > 0) for (int i = 0; i < 64; i++) _macio[i] += (Som.B[i] - _macio[i]) * (1 - Math.Exp(-dt * _arte.Calma));
        _t += dt;
        _fluxo += dt * (.16 + _p[Ativ] * (.35 + Som.Grave * 1.5 + Som.Batida * 1.6));
        // o eco anda para fora em passo fixo: cada amostra vira um anel
        _fila += dt * 62;
        while (_fila >= 1)
        {
            _fila--;
            Array.Copy(_eco, 0, _eco, 1, 127);
            _eco[0] += (Math.Min(1, Som.Grave * 1.5f + Som.Medio * .5f) - _eco[0]) * .22f;
        }
    }

    private void Dimensionar()
    {
        if (_oculto || _w < 1 || _h < 1) return;
        double dpi = VisualTreeHelper.GetDpi(Tela).DpiScaleX, teto = Math.Sqrt(2_400_000 / (_w * _h));
        _d = Math.Min(Math.Min(2, Math.Min(dpi, 1.5) * _escala), teto);
        int w = Math.Max(2, (int)Math.Round(_w * _d)), h = Math.Max(2, (int)Math.Round(_h * _d));
        if (_placa != null && w == _lw && h == _lh) return;
        _lw = w; _lh = h;
        SoltarNiveis();
    }

    private void Montar()
    {
        if (_placa == null)
        {
            _placa = Placa.Pegar();
            if (_placa.Lenta && _escala == 1) { _escala = .4; Dimensionar(); }
            _placa.Textura(128, 2, Placa.R16F, false, false, out _som.T, out _som.Le, out _);
            if (_capa is { } c) _capaTex = _placa.Imagem(c.Px, c.W, c.H);
            _tempo[0] = _placa.Relogio(3); _tempo[1] = _placa.Relogio(2); _tempo[2] = _placa.Relogio(2);
        }
        if (_n[0].T != 0) return;
        for (int i = 0, x = _lw, y = _lh; i < 6; i++, x = Math.Max(1, x / 2), y = Math.Max(1, y / 2))
        {
            _n[i].W = x; _n[i].H = y;
            _placa.Textura(x, y, Placa.RGBA16F, true, false, out _n[i].T, out _n[i].Le, out _n[i].Rt);
        }
        _placa.Textura(_lw, _lh, Placa.BGRA8, true, false, out _fim.T, out _fim.Le, out _fim.Rt);
        _copia[0] = _placa.Copia(_lw, _lh); _copia[1] = _placa.Copia(_lw, _lh);
        _vez = 0;
        _bmp = new WriteableBitmap(_lw, _lh, 96, 96, PixelFormats.Bgr32, null);
        _img.Source = _bmp;
    }

    private void Desenhar(bool ultimo)
    {
        Montar();
        var pl = _placa!;
        var p = _p;
        var s = Som;
        double f = _arte.Ritmo;
        bool calma = _arte.Calma > 0;
        double B(int i) => calma ? _macio[i] * f : s.B[i];
        double grave = s.Grave * (calma ? f : 1), medio = s.Medio * (calma ? f : 1), agudo = s.Agudo * (calma ? f : 1), batida = s.Batida * (calma ? .3 : 1);
        for (int i = 0; i < 128; i++)
        {
            double x = i / 127.0 * 63; int k = Math.Min(62, (int)x);
            _dados[i] = (Half)(B(k) + (B(k + 1) - B(k)) * (x - k));
            _dados[128 + i] = (Half)_eco[i];
        }
        fixed (Half* h = _dados) pl.Enviar(_som.T, h, 256);

        // a ordem é a de comum.hlsli
        double d = _d, resp = .5 - .5 * Math.Cos(_t * 1.15);
        double energia = (p[Lig] * (1 - p[Ativ]) * (.16 + .20 * resp) + p[Ativ] * (.22 + grave * .75 + batida * .30)) * p[Brilho];
        int j = 0;
        void U(double v) => _u[j++] = (float)v;
        void C(int i, double w) { U(p[i]); U(p[i + 1]); U(p[i + 2]); U(w); }
        U(_lw); U(_lh); U(p[X] * d); U((_h - p[Y]) * d);
        U(_miraX); U(_miraY); U(p[S] * d); U(p[Tilt]);
        U(_fluxo); U(grave * p[Ativ]); U(p[Lig]); U(p[Ativ]);
        U(energia); U(batida); U(medio * p[Ativ]); U(agudo * p[Ativ]);
        U(p[Capa]); U(_capaTex != 0 ? 1 : 0); U(p[Iso]); U(p[Err]);
        U(p[Ic]); U(p[Para]); U(p[Grav]); U(p[Press]);
        C(L1, p[Brilho]); C(L2, p[Luz]); C(L3, Parado ? 0 : _t * 60 % 97);
        j += 4;
        double raio = Math.Max(1, p[S] * d);
        U(Math.Max(0, Math.Log2(512 / (1.24 * raio)) - (_arte.Dorme ? 1 : 0)));          // no Minimum a logo é gravada: um passo mais nítida
        U(Math.Max(0, Math.Log2((_capa?.W ?? 1) / (2 * raio))));

        bool mede = !_medindo && _vez % 8 == 0;
        if (mede) { pl.Comeca(_tempo[0]); pl.Termina(_tempo[1]); }
        pl.Pintar(_arte.Nome, _u, _n[0].Rt, _lw, _lh, false, stackalloc[] { _som.Le, _capaTex, pl.Logo });
        for (int i = 1; i < 6; i++)
        {
            Px(_n[i - 1], i == 1 ? .55f : 0, 0);
            pl.Pintar("desce", _u, _n[i].Rt, _n[i].W, _n[i].H, false, stackalloc[] { 0, 0, 0, _n[i - 1].Le });
        }
        for (int i = 5; i > 1; i--)
        {
            Px(_n[i], 0, .95f);
            pl.Pintar("sobe", _u, _n[i - 1].Rt, _n[i - 1].W, _n[i - 1].H, true, stackalloc[] { 0, 0, 0, _n[i].Le });
        }
        pl.Pintar(_arte.Nome + "-revela", _u, _fim.Rt, _lw, _lh, false, stackalloc[] { 0, 0, 0, _n[0].Le, _n[1].Le });
        if (mede) { pl.Termina(_tempo[2]); pl.Termina(_tempo[0]); _medindo = true; }

        // shortcut: a imagem passa pela memória até o WPF (some em 4K a 60 quadros); se pesar, trocar por D3DImage
        int vez = _vez++;
        pl.Copiar(_copia[vez % 2], _fim.T);
        if (ultimo || vez == 0) Mostrar(_copia[vez % 2]);
        else Mostrar(_copia[(vez + 1) % 2]);                       // o quadro anterior já está pronto: não faz a placa esperar
        Quadros++;
        if (!mede) Adaptar();
    }

    private void Px(in Nivel n, float corte, float peso) { _u[36] = 1f / n.W; _u[37] = 1f / n.H; _u[38] = corte; _u[39] = peso; }

    private void Mostrar(IntPtr copia)
    {
        var p = _placa!.Abrir(copia, out int linha);
        try { _bmp!.WritePixels(new Int32Rect(0, 0, _lw, _lh), (IntPtr)p, linha * _lh, linha); }
        finally { _placa.Fechar(copia); }
    }

    /// <summary>Resolução interna: baixa até o quadro caber numa placa fraca, e volta se sobrar folga.</summary>
    private void Adaptar()
    {
        if (!_medindo) return;
        ulong a, b; ulong* f = stackalloc ulong[2];
        if (!_placa!.Le(_tempo[0], f, 16) || !_placa.Le(_tempo[1], &a, 8) || !_placa.Le(_tempo[2], &b, 8)) return;
        _medindo = false;
        if ((uint)f[1] != 0 || f[0] == 0 || _p[Lig] < .5) return;
        double ms = (b - a) * 1000.0 / f[0];
        Ms = Ms == 0 ? ms : Ms + (ms - Ms) * .25;
        double nova = Ms > 9 ? Math.Max(.4, _escala * Math.Sqrt(6 / Ms)) : Ms < 2.2 ? Math.Min(1, _escala * 1.25) : _escala;
        if (++_conta <= (Ms > 25 ? 1 : 6) || nova == _escala) return;
        _escala = nova; _conta = 0; Ms = 0;
        Dimensionar();
    }

    private void SoltarNiveis()
    {
        for (int i = 0; i < 6; i++) { Placa.Solta(ref _n[i].Rt); Placa.Solta(ref _n[i].Le); Placa.Solta(ref _n[i].T); }
        Placa.Solta(ref _fim.Rt); Placa.Solta(ref _fim.Le); Placa.Solta(ref _fim.T);
        Placa.Solta(ref _copia[0]); Placa.Solta(ref _copia[1]);
    }

    private void Soltar(bool perdida)
    {
        SoltarNiveis();
        Placa.Solta(ref _som.Le); Placa.Solta(ref _som.T); Placa.Solta(ref _capaTex);
        for (int i = 0; i < 3; i++) Placa.Solta(ref _tempo[i]);
        _medindo = false;
        var pl = _placa;
        _placa = null;
        pl?.Largar(perdida);
    }

    public void Dispose() => Oculto = true;
}
