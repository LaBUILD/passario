using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Passarinho.App.Services;
using Passarinho.Core.Recognition;

namespace Passarinho.App;

/// <summary>As partes que se repetem nas telas: textos, botões, seletores, capas e linhas de música.</summary>
public static class Ui
{
    /// <summary>A cor dos ícones dentro de um botão (muda ao apontar, sem mudar o texto).</summary>
    public static readonly DependencyProperty CorIconeProperty = DependencyProperty.RegisterAttached("CorIcone", typeof(Brush), typeof(Ui), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
    public static Brush? GetCorIcone(DependencyObject o) => (Brush?)o.GetValue(CorIconeProperty);
    public static void SetCorIcone(DependencyObject o, Brush? v) => o.SetValue(CorIconeProperty, v);
    /// <summary>A cor da segunda linha de um cartão (muda quando ele é escolhido).</summary>
    public static readonly DependencyProperty CorApoioProperty = DependencyProperty.RegisterAttached("CorApoio", typeof(Brush), typeof(Ui), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));
    public static Brush? GetCorApoio(DependencyObject o) => (Brush?)o.GetValue(CorApoioProperty);
    public static void SetCorApoio(DependencyObject o, Brush? v) => o.SetValue(CorApoioProperty, v);
    public static readonly DependencyProperty CantoProperty = DependencyProperty.RegisterAttached("Canto", typeof(CornerRadius), typeof(Ui), new FrameworkPropertyMetadata(new CornerRadius(8)));
    public static CornerRadius GetCanto(DependencyObject o) => (CornerRadius)o.GetValue(CantoProperty);
    public static void SetCanto(DependencyObject o, CornerRadius v) => o.SetValue(CantoProperty, v);

    public static T Rec<T>(string chave) => (T)Application.Current.FindResource(chave);
    public static Brush Cor(string chave) => Rec<Brush>(chave);
    private static Style Estilo(string chave) => Rec<Style>(chave);

    // ---------- textos ----------

    private static FontWeight Peso(int w) => FontWeight.FromOpenTypeWeight(w);
    private static T Do<T>(T waves, T horizon, T minimum) => ThemeService.IsWaves ? waves : ThemeService.IsHorizon ? horizon : minimum;

    /// <summary>O nome da tela ou da música.</summary>
    public static Letra Titulo(string t, double tamanho) => new()
    {
        Texto = t, Tamanho = tamanho, Familia = Rec<FontFamily>("TituloFont"), Cor = Cor("Text"), Entrelinha = 1.02,
        Peso = Peso(Do(520, 400, 600)), Espaco = Do(-.03, -.02, -.045), Largura = Do(FontStretches.Expanded, FontStretches.Normal, FontStretches.Normal),
    };
    /// <summary>Título de folha (32 a 40 px) ou de seção (24 px).</summary>
    public static Letra Secao(string t, double tamanho = 24) => new()
    {
        Texto = t, Tamanho = tamanho, Familia = Rec<FontFamily>("TituloFont"), Cor = Cor("Text"), Entrelinha = tamanho > 28 ? 1.08 : 1.2,
        Peso = Peso(Do(540, tamanho > 28 ? 400 : 500, 600)), Espaco = Do(-.02, tamanho > 28 ? -.02 : -.01, -.025), Largura = Do(FontStretches.SemiExpanded, FontStretches.Normal, FontStretches.Normal),
    };
    public static Letra Relogio(double tamanho) => new()
    {
        Texto = "0:00", Tamanho = tamanho, Familia = Rec<FontFamily>("TituloFont"), Cor = Cor("Text"), Entrelinha = .95, Casas = true, Equilibra = false,
        Peso = Peso(Do(420, 400, 600)), Largura = Do(FontStretches.SemiExpanded, FontStretches.Normal, FontStretches.Normal),
    };
    public static Letra Paragrafo(string t, double tamanho = 16, string cor = "TextSoft") => new() { Texto = t, Tamanho = tamanho, Familia = Rec<FontFamily>("BodyFont"), Cor = Cor(cor) };
    /// <summary>Uma linha de texto comum, cortada com reticências se não couber.</summary>
    public static TextBlock Linha(string t, double tamanho = 16, bool forte = false, string? cor = null)
    {
        var b = new TextBlock { Text = t, FontSize = tamanho, TextTrimming = TextTrimming.CharacterEllipsis };
        if (forte) b.FontWeight = FontWeights.SemiBold;
        if (cor != null) b.Foreground = Cor(cor);
        return b;
    }
    /// <summary>Texto de apoio, que quebra em várias linhas.</summary>
    public static TextBlock Nota(string t, string cor = "TextSoft") =>
        new() { Text = t, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Foreground = Cor(cor), MaxWidth = 430, HorizontalAlignment = HorizontalAlignment.Left };

    // ---------- botões ----------

    public static Ico Icone(string nome, double lado = 18) => new() { Data = Rec<Geometry>(nome), Width = lado, Height = lado };

    public static Button Botao(string estilo, string? icone, string texto, Action faz)
    {
        bool menor = estilo == "TeclaMenor";
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        if (icone != null) { var i = Icone(icone, menor ? 16 : 18); i.Margin = new(0, 0, menor ? 8 : 10, 0); p.Children.Add(i); }
        p.Children.Add(new TextBlock { Text = texto, VerticalAlignment = VerticalAlignment.Center });
        return Botao(estilo, p, texto, faz);
    }
    public static Button Botao(string estilo, object conteudo, string nome, Action faz)
    {
        var b = new Button { Style = Estilo(estilo), Content = conteudo };
        AutomationProperties.SetName(b, nome);
        b.Click += (_, _) => faz();
        return b;
    }
    public static Button SoIcone(string estilo, string icone, string nome, Action faz, double lado = 48)
    {
        var b = Botao(estilo, Icone(icone), nome, faz);
        b.Width = lado; b.Height = lado; b.MinHeight = 0; b.Padding = new(0); b.ToolTip = nome;
        return b;
    }
    /// <summary>Troca o texto de um botão feito aqui.</summary>
    public static void Renomear(Button b, string texto, string? icone = null)
    {
        if (b.Content is not StackPanel p) return;
        ((TextBlock)p.Children[^1]).Text = texto;
        if (icone != null && p.Children[0] is Ico i) i.Data = Rec<Geometry>(icone);
        AutomationProperties.SetName(b, texto);
    }

    public static ContentControl Aro(string icone, double lado = 36, bool aceso = true, double traco = 16, double espessura = 1.6) =>
        new() { Style = Estilo(aceso ? "Aro" : "AroApagado"), Width = lado, Height = lado, IsTabStop = false, Content = new Ico { Data = Rec<Geometry>(icone), Width = traco, Height = traco, Thickness = espessura } };

    /// <summary>Cartão de duas linhas para a lista de fontes.</summary>
    public static RadioButton Fonte(string icone, string nome, string detalhe, bool marcada, Action faz)
    {
        var apoio = Linha(detalhe, 14);
        apoio.SetBinding(TextBlock.ForegroundProperty, new Binding { Path = new PropertyPath(CorApoioProperty), RelativeSource = RelativeSource.Self });
        apoio.Margin = new(0, 2, 0, 0);
        var r = new RadioButton { Style = Estilo("Fonte"), Tag = Rec<Geometry>(icone), IsChecked = marcada, GroupName = "fonte", Content = Pilha(Linha(nome, 16, true), apoio) };
        AutomationProperties.SetName(r, $"{nome}, {detalhe}");
        r.Checked += (_, _) => faz();
        return r;
    }

    public static StackPanel Pilha(params UIElement[] itens) { var p = new StackPanel(); foreach (var i in itens) p.Children.Add(i); return p; }
    public static T Em<T>(this T e, double esquerda = 0, double topo = 0, double direita = 0, double base_ = 0) where T : FrameworkElement { e.Margin = new(esquerda, topo, direita, base_); return e; }
    public static T Na<T>(this T e, int linha = 0, int coluna = 0) where T : UIElement { Grid.SetRow(e, linha); Grid.SetColumn(e, coluna); return e; }
    public static GridLength Estrela(double n = 1) => new(n, GridUnitType.Star);

    // ---------- capas ----------

    /// <summary>Capa pequena carregada da internet, com fundo neutro enquanto carrega ou se faltar. No Horizon é uma foto revelada, com margem de papel.</summary>
    public static Border Cover(string? url, double lado)
    {
        var canto = Rec<CornerRadius>("RCapa");
        bool foto = ThemeService.IsHorizon;
        var dentro = new Border { Background = Cor("Surface2"), CornerRadius = foto ? new(1) : canto };
        var b = new Border { CornerRadius = canto, Child = dentro };
        if (!double.IsNaN(lado)) b.Width = b.Height = lado;
        if (foto) { b.Background = Tinta.Lisa("#f3e8d4"); b.Padding = new(2); }
        if (string.IsNullOrEmpty(url)) return b;
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(url);
            img.DecodePixelWidth = (int)(double.IsNaN(lado) ? 180 : Math.Min(600, lado * 2));
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.EndInit();
            void Pronta()
            {
                ImageBrush P(BitmapSource s) { var p = new ImageBrush(s) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(p, BitmapScalingMode.HighQuality); return p; }
                if (!foto) { dentro.Background = P(img); return; }
                // desbotada; ao apontar, volta às cores originais
                dentro.Background = P(Desbotar(img));
                var original = P(img);
                original.Opacity = 0;
                var cor = new Border { CornerRadius = new(1), Background = original };
                dentro.Child = cor;
                b.MouseEnter += (_, _) => original.Vai(Brush.OpacityProperty, original.Opacity, 1, .4);
                b.MouseLeave += (_, _) => original.Vai(Brush.OpacityProperty, original.Opacity, 0, .4);
            }
            if (img.IsDownloading) img.DownloadCompleted += (_, _) => Pronta(); else Pronta();
        }
        catch
        {
            // endereço inválido: fica o fundo neutro
        }
        return b;
    }

    /// <summary>sepia(.26) saturate(.88) contrast(.92) brightness(1.04), como no protótipo.</summary>
    private static BitmapSource Desbotar(BitmapSource s)
    {
        var f = new FormatConvertedBitmap(s, PixelFormats.Bgr32, null, 0);
        int w = f.PixelWidth, h = f.PixelHeight;
        var px = new byte[w * h * 4];
        f.CopyPixels(px, w * 4, 0);
        static byte C(double v) => (byte)Math.Clamp(((v - 127.5) * .92 + 127.5) * 1.04, 0, 255);
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i], g = px[i + 1], r = px[i + 2];
            double sr = r * .74 + (.393 * r + .769 * g + .189 * b) * .26, sg = g * .74 + (.349 * r + .686 * g + .168 * b) * .26, sb = b * .74 + (.272 * r + .534 * g + .131 * b) * .26;
            double l = .213 * sr + .715 * sg + .072 * sb;
            px[i] = C(l + (sb - l) * .88); px[i + 1] = C(l + (sg - l) * .88); px[i + 2] = C(l + (sr - l) * .88);
        }
        var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        o.Freeze();
        return o;
    }

    // ---------- datas ----------

    public static string Hora(DateTimeOffset t) => t.ToLocalTime().ToString(Idioma.Ingles ? "h:mm tt" : "HH:mm", Idioma.Cultura);
    public static string Dia(DateTimeOffset t)
    {
        var d = t.ToLocalTime().Date;
        return d == DateTime.Today ? T("Hoje") : d == DateTime.Today.AddDays(-1) ? T("Ontem") : d.ToString(Idioma.Ingles ? "MMMM d, yyyy" : "d 'de' MMMM 'de' yyyy", Idioma.Cultura);
    }
    public static string Clock(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.TotalHours >= 1 ? ts.ToString(@"h\:mm\:ss") : $"{(int)ts.TotalMinutes}:{ts.Seconds:00}";
    }
}

/// <summary>Uma escolha entre poucas opções: a peça acesa corre dentro do poço até a que foi escolhida.</summary>
public sealed class Segmentos : Peca
{
    private readonly Grid _g = new();
    private readonly Peca _acesa;
    private readonly TranslateTransform _t = new();
    private readonly List<RadioButton> _itens = new();
    private int _i;

    public Segmentos(string nome, IReadOnlyList<(string Texto, double Peso, string? Dica)> opcoes, int atual, Action<int> escolheu)
    {
        Background = Ui.Cor("Poco"); Sombra = Ui.Rec<Sombras>("BordaPoco"); CornerRadius = Ui.Rec<CornerRadius>("RSeg"); Padding = new(4);
        AutomationProperties.SetName(this, nome);
        _acesa = new Peca { Background = Ui.Cor("Acrilico"), Sombra = Ui.Rec<Sombras>("Aceso"), CornerRadius = Ui.Rec<CornerRadius>("RSegDentro"), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = _t };
        Grid.SetColumnSpan(_acesa, opcoes.Count);
        _g.Children.Add(_acesa);
        string grupo = Guid.NewGuid().ToString();
        for (int i = 0; i < opcoes.Count; i++)
        {
            int n = i;
            _g.ColumnDefinitions.Add(new() { Width = Ui.Estrela(opcoes[i].Peso) });
            var r = new RadioButton { Style = Ui.Rec<Style>("Segment"), Content = opcoes[i].Texto, GroupName = grupo, IsChecked = i == atual, ToolTip = opcoes[i].Dica }.Na(0, i);
            AutomationProperties.SetName(r, opcoes[i].Texto);
            r.Checked += (_, _) => { if (_i == n) return; _i = n; Correr(true); escolheu(n); };
            _itens.Add(r);
            _g.Children.Add(r);
        }
        _i = atual;
        Child = _g;
        _g.SizeChanged += (_, _) => Correr(false);
    }

    /// <summary>Volta para uma opção sem avisar ninguém.</summary>
    public void Marcar(int i) { if (_i == i) return; _i = i; _itens[i].IsChecked = true; Correr(true); }

    private void Correr(bool anima)
    {
        if (_i < 0 || _i >= _g.ColumnDefinitions.Count) return;
        double x = _g.ColumnDefinitions.Take(_i).Sum(c => c.ActualWidth), de = _t.X;
        _acesa.Width = _g.ColumnDefinitions[_i].ActualWidth;
        if (anima) _t.Vai(TranslateTransform.XProperty, de, x, ThemeService.IsHorizon ? .45 : .32);
        else { _t.BeginAnimation(TranslateTransform.XProperty, null); _t.X = x; }
    }

    private static readonly int[] Tempos = { 0, 15, 30, 45, 67 };
    /// <summary>O tempo de escuta, que fica salvo.</summary>
    public static Segmentos Tempo(Action? mudou = null) => new(T("Tempo de escuta"),
        Tempos.Select(s => (s == 0 ? "Manual" : $"{s} s", s == 0 ? 1.5 : 1.0, (string?)(s == 0 ? T("Escuta até você parar ou até encontrar a música") : F($"Escuta por até {s} segundos")))).ToList(),
        Math.Max(0, Array.IndexOf(Tempos, AppServices.Settings.DefaultSeconds)),
        i => { AppServices.Settings.DefaultSeconds = Tempos[i]; AppServices.SaveSettings(); mudou?.Invoke(); });
}

/// <summary>As músicas encontradas, da mais nova para a mais antiga, separadas por dia, com a busca em cima. Só monta as linhas que aparecem.</summary>
public sealed class ListaMusicas : Grid
{
    /// <summary>A mesma busca vale para a lateral e para a tela.</summary>
    private static string _busca = "";
    private static bool _soFavoritas;
    private readonly Button _estrela;
    private readonly Itens _lista;
    private readonly TextBox _campo;
    private readonly StackPanel _vazio = new() { Margin = new(0, 16, 0, 0) };
    private readonly TextBlock _dica;

    public ListaMusicas(Action<RecognitionResult> abrir, bool lateral, double margem)
    {
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new() { Height = Ui.Estrela() });
        ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _estrela = Ui.SoIcone("GhostButton", "IcoStar", T("Mostrar só as favoritas"), () => { _soFavoritas = !_soFavoritas; Montar(); }).Em(8, 0, 0, 8).Na(0, 1);
        _campo = new TextBox { Style = Ui.Rec<Style>("Field"), Padding = new(42, 0, 12, 0), Text = _busca, Margin = new(0, 0, 0, 8) };
        AutomationProperties.SetName(_campo, T("Procurar nas encontradas"));
        _dica = Ui.Linha(lateral ? T("Música ou artista") : T("Buscar música ou artista"),16, false, "Faint").Em(44, 0, 0, 8);
        _dica.VerticalAlignment = VerticalAlignment.Center; _dica.IsHitTestVisible = false;
        var lupa = Ui.Icone("IcoSearch").Em(14, 0, 0, 8);
        lupa.HorizontalAlignment = HorizontalAlignment.Left; lupa.VerticalAlignment = VerticalAlignment.Center; lupa.IsHitTestVisible = false; lupa.Brush = Ui.Cor("TextSoft");
        _lista = new Itens(abrir, lateral, margem).Na(1);
        SetColumnSpan(_lista, 2); SetColumnSpan(_vazio, 2);
        Children.Add(_campo); Children.Add(_dica); Children.Add(lupa); Children.Add(_estrela); Children.Add(_lista); Children.Add(_vazio.Na(1));
        _campo.TextChanged += (_, _) => { _busca = _campo.Text; Montar(); };
        _campo.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && _campo.Text.Length > 0) { _campo.Clear(); e.Handled = true; } };
        Montar();
    }

    public void Focar() { _campo.Focus(); _campo.SelectAll(); }
    public static void LimparBusca() => _busca = "";
    /// <summary>A lista por onde as setas do resultado andam: só as favoritas, quando é o que está à mostra.</summary>
    public static IList<RecognitionResult> Ordem(RecognitionResult aberta) =>
        _soFavoritas && aberta.Favorita ? AppServices.History.Items.Where(x => x.Favorita).ToList() : AppServices.History.Items;
    /// <summary>A música aberta agora fica marcada.</summary>
    public RecognitionResult? Atual { set { _lista.Atual = value; Montar(); } }

    /// <summary>Procura sem ligar para acentos nem maiúsculas.</summary>
    public static string Simples(string s) => new(s.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant).ToArray());

    public void Montar()
    {
        if (_campo.Text != _busca) { _campo.Text = _busca; return; }
        _dica.Visibility = _busca.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var todas = AppServices.History.Items;
        string q = Simples(_busca.Trim());
        var linhas = new List<object>();
        string? dia = null;
        bool tem = todas.Any(x => x.Favorita);
        _soFavoritas &= tem;
        // o filtro só aparece depois da primeira favorita
        _estrela.Visibility = tem ? Visibility.Visible : Visibility.Collapsed;
        _estrela.Content = new Ico { Data = Ui.Rec<Geometry>("IcoStar"), Cheio = _soFavoritas };
        _estrela.ToolTip = _soFavoritas ? T("Mostrar todas") : T("Mostrar só as favoritas");
        AutomationProperties.SetName(_estrela, (string)_estrela.ToolTip);
        foreach (var r in todas)
        {
            if (_soFavoritas && !r.Favorita) continue;
            if (q.Length > 0 && !Simples(r.Title + " " + r.Artist).Contains(q)) continue;
            var d = Ui.Dia(r.FoundAt);
            if (d != dia) linhas.Add(dia = d);
            linhas.Add(r);
        }
        _lista.ItemsSource = linhas;
        if (q.Length == 0) Audio.Previa.Preparar(linhas.OfType<RecognitionResult>().Take(10).ToArray()); // as do topo já ficam prontas para o play
        _vazio.Children.Clear();
        if (linhas.Count > 0) return;
        _vazio.Children.Add(Ui.Linha(todas.Count == 0 ? T("Nenhuma música ainda") : F($"Nada com “{_busca.Trim()}”"), 16, true));
        if (todas.Count == 0) { _vazio.Children.Add(Ui.Nota(F($"As músicas que o {AppInfo.Name} encontrar ficam guardadas aqui.")).Em(0, 4)); return; }
        var limpa = Ui.Botao("TeclaMenor", null, T("Limpar busca"), () => { _campo.Clear(); _campo.Focus(); }).Em(0, 16);
        limpa.HorizontalAlignment = HorizontalAlignment.Left;
        _vazio.Children.Add(limpa);
    }

    private sealed class Itens : ItemsControl
    {
        private readonly Action<RecognitionResult> _abrir;
        private readonly bool _lateral;
        public RecognitionResult? Atual;

        public Itens(Action<RecognitionResult> abrir, bool lateral, double margem)
        {
            _abrir = abrir; _lateral = lateral;
            // a barra de rolagem fica na beirada, fora da margem do texto
            Margin = new(-margem, 0, -margem, 0);
            Focusable = false;
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
            VirtualizingPanel.SetIsVirtualizing(this, true);
            var painel = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
            painel.SetValue(MarginProperty, new Thickness(margem, 0, margem - 10, 24));
            ItemsPanel = new ItemsPanelTemplate(painel);
            var rola = new FrameworkElementFactory(typeof(ScrollViewer));
            rola.SetValue(ScrollViewer.CanContentScrollProperty, true);
            rola.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Visible);
            rola.SetValue(FocusableProperty, false);
            rola.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = rola };
        }

        protected override DependencyObject GetContainerForItemOverride() => new ContentControl { Focusable = false };
        protected override bool IsItemItsOwnContainerOverride(object item) => false;
        protected override void ClearContainerForItemOverride(DependencyObject e, object item) => ((ContentControl)e).Content = null;
        protected override void PrepareContainerForItemOverride(DependencyObject e, object item) =>
            ((ContentControl)e).Content = item is RecognitionResult r ? Linha(r) : Dia((string)item, ReferenceEquals(item, Items[0]));

        private static TextBlock Dia(string d, bool primeiro)
        {
            var t = Ui.Linha(d, 14, false, "Faint").Em(0, primeiro ? 8 : 24, 0, 8);
            t.FontWeight = FontWeights.Medium;
            AutomationProperties.SetHeadingLevel(t, AutomationHeadingLevel.Level3);
            return t;
        }

        private Button Linha(RecognitionResult r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
            g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            double vao = _lateral ? 12 : 16;
            g.Children.Add(Ui.Cover(r.CoverUrl, _lateral ? 44 : 48));
            var nome = Ui.Pilha(Ui.Linha(r.Title, 16, true), Ui.Linha(r.Artist, 14, false, "TextSoft").Em(0, 2)).Em(vao, 0, vao).Na(0, 1);
            nome.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(nome);
            var hora = Ui.Linha(Ui.Hora(r.FoundAt), 14, false, "Faint").Na(0, 2);
            hora.VerticalAlignment = VerticalAlignment.Center;
            if (r.Favorita)
            {
                var marca = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }.Na(0, 2);
                marca.Children.Add(new Ico { Data = Ui.Rec<Geometry>("IcoStar"), Width = 12, Height = 12, Cheio = true, Brush = Ui.Cor("TextSoft"), Margin = new(0, 0, 6, 0) });
                marca.Children.Add(hora);
                g.Children.Add(marca);
            }
            else g.Children.Add(hora);
            var b = Ui.Botao("Musica", g, $"{r.Title}, {r.Artist}", () => _abrir(r));
            b.Margin = new(-8, 0, -8, 0);
            if (ReferenceEquals(r, Atual)) b.Background = Ui.Cor("Vidro2");
            return b;
        }
    }
}
