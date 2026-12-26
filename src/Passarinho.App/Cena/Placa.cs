using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Passarinho.App.Cena;

/// <summary>
/// O mínimo do Direct3D 11 que as cenas usam, chamado direto pela tabela de funções do COM (o número é a posição na tabela).
/// Uma placa para as duas janelas; some quando nenhuma cena está à vista, para o app parado não segurar memória de vídeo.
/// </summary>
internal sealed unsafe class Placa : IDisposable
{
    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int tipo, IntPtr software, uint flags, uint* niveis, uint n, uint sdk, out IntPtr dev, out uint nivel, out IntPtr ctx);

    [StructLayout(LayoutKind.Sequential)]
    private struct DescTex { public uint W, H, Mips, Camadas, Formato, Amostras, Qualidade, Uso, Liga, Cpu, Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Dados { public void* P; public uint Linha, Fatia; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Vista { public float X, Y, W, H, Min, Max; }

    public const uint RGBA16F = 10, R16F = 54, BGRA8 = 87;
    private const uint Leitura = 8, Alvo = 0x20;

    private static Placa? _atual;
    private static int _usos;

    public IntPtr Dev, Ctx;
    public bool Lenta { get; private set; }       // desenhada pelo processador: não há placa de vídeo
    private IntPtr _vs, _constantes, _liso, _soma;
    public IntPtr Logo { get; private set; }
    private readonly System.Collections.Generic.Dictionary<string, IntPtr> _ps = new();

    public static Placa Pegar()
    {
        var p = _atual ??= new Placa();
        _usos++;
        return p;
    }

    /// <summary>A última cena que larga a placa a desmonta. Perdida, ela sai de cena já, e a próxima cria outra.</summary>
    public void Largar(bool perdida)
    {
        if (_atual != this) { if (--_orfaos <= 0) Dispose(); return; }
        _usos--;
        if (perdida) { _orfaos = _usos; _atual = null; _usos = 0; if (_orfaos == 0) Dispose(); }
        else if (_usos == 0) { _atual = null; Dispose(); }
    }
    private int _orfaos;

    private Placa()
    {
        uint* niveis = stackalloc uint[] { 0xb000, 0xa100, 0xa000 };
        const int comPlaca = 1, semPlaca = 5; const uint bgra = 0x20;
        int hr = D3D11CreateDevice(0, comPlaca, 0, bgra, niveis, 3, 7, out Dev, out _, out Ctx);
        if (hr < 0) { Lenta = true; Certo(D3D11CreateDevice(0, semPlaca, 0, bgra, niveis, 3, 7, out Dev, out _, out Ctx)); }

        var vs = Codigo("vertice");
        fixed (byte* b = vs) { IntPtr r; Certo(((delegate* unmanaged<IntPtr, void*, nint, IntPtr, IntPtr*, int>)F(Dev, 12))(Dev, b, vs.Length, 0, &r)); _vs = r; }

        uint* cb = stackalloc uint[] { Uniformes * 4, 0, 4, 0, 0, 0 };
        { IntPtr r; Certo(((delegate* unmanaged<IntPtr, void*, void*, IntPtr*, int>)F(Dev, 3))(Dev, cb, null, &r)); _constantes = r; }

        // amostra linear (0x15), sem repetir nas bordas (3)
        uint* sa = stackalloc uint[13]; new Span<uint>(sa, 13).Clear();
        sa[0] = 0x15; sa[1] = sa[2] = sa[3] = 3; sa[5] = 1; sa[6] = 1; ((float*)sa)[12] = float.MaxValue;
        { IntPtr r; Certo(((delegate* unmanaged<IntPtr, void*, IntPtr*, int>)F(Dev, 23))(Dev, sa, &r)); _liso = r; }

        // soma: um + um
        uint* bl = stackalloc uint[66]; new Span<uint>(bl, 66).Clear();
        bl[2] = 1; bl[3] = 2; bl[4] = 2; bl[5] = 1; bl[6] = 2; bl[7] = 2; bl[8] = 1; bl[9] = 15;
        { IntPtr r; Certo(((delegate* unmanaged<IntPtr, void*, IntPtr*, int>)F(Dev, 20))(Dev, bl, &r)); _soma = r; }

        var png = new BitmapImage(new Uri("pack://application:,,,/Cena/logo.png"));
        var px = new byte[png.PixelWidth * png.PixelHeight * 4];
        new FormatConvertedBitmap(png, PixelFormats.Bgra32, null, 0).CopyPixels(px, png.PixelWidth * 4, 0);
        Logo = Imagem(px, png.PixelWidth, png.PixelHeight);

        IntPtr c = Ctx, v0 = _constantes, s0 = _liso;
        ((delegate* unmanaged<IntPtr, uint, void>)F(c, 24))(c, 4);                 // triângulos
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)F(c, 11))(c, _vs, 0, 0);
        ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)F(c, 16))(c, 0, 1, &v0);
        ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)F(c, 10))(c, 0, 1, &s0);
    }

    public const int Uniformes = 44;

    private static void* F(IntPtr obj, int i) => (*(void***)obj)[i];
    public static void Certo(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    public static void Solta(ref IntPtr p) { if (p != 0) Marshal.Release(p); p = 0; }

    private static byte[] Codigo(string nome)
    {
        using var s = Application.GetResourceStream(new Uri($"pack://application:,,,/Cena/{nome}.cso")).Stream;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    private IntPtr Programa(string nome)
    {
        if (_ps.TryGetValue(nome, out var p)) return p;
        var c = Codigo(nome);
        fixed (byte* b = c) Certo(((delegate* unmanaged<IntPtr, void*, nint, IntPtr, IntPtr*, int>)F(Dev, 15))(Dev, b, c.Length, 0, &p));
        return _ps[nome] = p;
    }

    /// <summary>Textura e o que se liga a ela: leitura no shader e, se pedido, destino de desenho.</summary>
    public void Textura(int w, int h, uint formato, bool destino, bool mips, out IntPtr tex, out IntPtr le, out IntPtr rt)
    {
        var d = new DescTex { W = (uint)w, H = (uint)h, Mips = mips ? 0u : 1u, Camadas = 1, Formato = formato, Amostras = 1, Liga = Leitura | (destino || mips ? Alvo : 0), Extra = mips ? 1u : 0u };
        IntPtr t, r = 0, x = 0;
        Certo(((delegate* unmanaged<IntPtr, void*, void*, IntPtr*, int>)F(Dev, 5))(Dev, &d, null, &t));
        Certo(((delegate* unmanaged<IntPtr, IntPtr, void*, IntPtr*, int>)F(Dev, 7))(Dev, t, null, &r));
        if (destino) Certo(((delegate* unmanaged<IntPtr, IntPtr, void*, IntPtr*, int>)F(Dev, 9))(Dev, t, null, &x));
        tex = t; le = r; rt = x;
    }

    /// <summary>Imagem BGRA com as reduções prontas. Devolve só a leitura.</summary>
    public IntPtr Imagem(byte[] bgra, int w, int h)
    {
        Textura(w, h, BGRA8, false, true, out var t, out var le, out _);
        fixed (byte* p = bgra) Enviar(t, p, w * 4);
        ((delegate* unmanaged<IntPtr, IntPtr, void>)F(Ctx, 54))(Ctx, le);
        Solta(ref t);
        return le;
    }

    public IntPtr Copia(int w, int h)
    {
        var d = new DescTex { W = (uint)w, H = (uint)h, Mips = 1, Camadas = 1, Formato = BGRA8, Amostras = 1, Uso = 3, Cpu = 0x20000 };
        IntPtr t;
        Certo(((delegate* unmanaged<IntPtr, void*, void*, IntPtr*, int>)F(Dev, 5))(Dev, &d, null, &t));
        return t;
    }

    public void Enviar(IntPtr recurso, void* dados, int linha) =>
        ((delegate* unmanaged<IntPtr, IntPtr, uint, void*, void*, uint, uint, void>)F(Ctx, 48))(Ctx, recurso, 0, null, dados, (uint)linha, 0);

    public void Copiar(IntPtr para, IntPtr de) => ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)F(Ctx, 47))(Ctx, para, de);

    public void* Abrir(IntPtr tex, out int linha)
    {
        Dados d;
        Certo(((delegate* unmanaged<IntPtr, IntPtr, uint, uint, uint, void*, int>)F(Ctx, 14))(Ctx, tex, 0, 1, 0, &d));
        linha = (int)d.Linha;
        return d.P;
    }
    public void Fechar(IntPtr tex) => ((delegate* unmanaged<IntPtr, IntPtr, uint, void>)F(Ctx, 15))(Ctx, tex, 0);

    /// <summary>Uma passada: o programa pinta o destino inteiro, lendo as texturas na ordem de comum.hlsli.</summary>
    public void Pintar(string programa, float[] u, IntPtr destino, int w, int h, bool somar, ReadOnlySpan<IntPtr> le)
    {
        IntPtr c = Ctx, rt = destino;
        IntPtr* t = stackalloc IntPtr[5];
        new Span<IntPtr>(t, 5).Clear();
        var liga = (delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)F(c, 8);
        liga(c, 0, 5, t);                                                          // solta o que era destino no passo anterior
        ((delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)F(c, 33))(c, 1, &rt, 0);
        for (int i = 0; i < le.Length; i++) t[i] = le[i];
        liga(c, 0, 5, t);
        fixed (float* p = u) Enviar(_constantes, p, 0);
        var v = new Vista { W = w, H = h, Max = 1 };
        ((delegate* unmanaged<IntPtr, uint, void*, void>)F(c, 44))(c, 1, &v);
        ((delegate* unmanaged<IntPtr, IntPtr, float*, uint, void>)F(c, 35))(c, somar ? _soma : 0, null, 0xffffffff);
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)F(c, 9))(c, Programa(programa), 0, 0);
        ((delegate* unmanaged<IntPtr, uint, uint, void>)F(c, 13))(c, 3, 0);
    }

    // relógio da placa: 2 = instante, 3 = frequência e validade
    public IntPtr Relogio(uint tipo) { ulong d = tipo; IntPtr q; Certo(((delegate* unmanaged<IntPtr, void*, IntPtr*, int>)F(Dev, 24))(Dev, &d, &q)); return q; }
    public void Comeca(IntPtr q) => ((delegate* unmanaged<IntPtr, IntPtr, void>)F(Ctx, 27))(Ctx, q);
    public void Termina(IntPtr q) => ((delegate* unmanaged<IntPtr, IntPtr, void>)F(Ctx, 28))(Ctx, q);
    public bool Le(IntPtr q, void* para, uint n) => ((delegate* unmanaged<IntPtr, IntPtr, void*, uint, uint, int>)F(Ctx, 29))(Ctx, q, para, n, 1) == 0;

    public void Dispose()
    {
        foreach (var p in _ps.Values) Marshal.Release(p);
        _ps.Clear();
        var logo = Logo; Solta(ref logo); Logo = 0;
        Solta(ref _soma); Solta(ref _liso); Solta(ref _constantes); Solta(ref _vs);
        if (Ctx != 0) ((delegate* unmanaged<IntPtr, void>)F(Ctx, 110))(Ctx);       // solta o que ainda estava ligado
        Solta(ref Ctx); Solta(ref Dev);
    }
}
