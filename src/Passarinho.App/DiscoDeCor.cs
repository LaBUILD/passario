using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Passarinho.App.Services;

namespace Passarinho.App;

/// <summary>
/// O painel de cor do Minimum: o botão do tema vira um disco de girar, e a linha de luz em volta dele é o espectro.
/// Girar muda o matiz; as duas ranhuras, a saturação e o brilho.
/// </summary>
public sealed class DiscoDeCor : Peca
{
    // matiz, saturação e brilho ficam à parte: em cinza ou preto o código sozinho perde o matiz
    private readonly Volta _volta;
    private readonly Ranhura _s, _v;
    private bool _pintando;
    public UIElement Foco => _volta;

    public DiscoDeCor(string cor, Action<string> mudou)
    {
        Width = 272; Padding = new(24, 24, 24, 18); CornerRadius = new(12);
        Sombra = new Sombras("inset 0 1px 0 #ffffff1f, 0 0 0 1px #000000, 0 18px 50px #000000d9");
        AutomationProperties.SetName(this, T("Escolher a cor"));
        var (m, s, v) = ThemeService.ParaHsv((Color)ColorConverter.ConvertFromString("#" + cor));
        _volta = new Volta { Value = m, Margin = new(8, 0, 8, 14) };
        _s = new Ranhura { Value = s * 100 };
        _v = new Ranhura { Value = v * 100 };
        AutomationProperties.SetName(_volta, T("Matiz")); AutomationProperties.SetName(_s, T("Saturação")); AutomationProperties.SetName(_v, T("Brilho"));
        Child = Ui.Pilha(_volta, Ui.Linha(T("Saturação"), 13, false, "TextSoft"), _s.Em(-4, 0, -4, 4), Ui.Linha(T("Brilho"), 13, false, "TextSoft"), _v.Em(-4, 0, -4));
        void Mudou(object o, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_pintando) return;
            Pintar();
            var c = ThemeService.DeHsv(_volta.Value, _s.Value / 100, _v.Value / 100);
            mudou($"{c.R:X2}{c.G:X2}{c.B:X2}");
        }
        _volta.ValueChanged += Mudou; _s.ValueChanged += Mudou; _v.ValueChanged += Mudou;
        Pintar();
    }

    private void Pintar()
    {
        _pintando = true;
        double m = _volta.Value, s = _s.Value / 100, v = _v.Value / 100;
        Color c = ThemeService.DeHsv(m, s, v), puro = ThemeService.DeHsv(m, 1, 1);
        _volta.Cor = c;
        _s.Cor = _v.Cor = c;
        _s.Trilho = new LinearGradientBrush(ThemeService.DeHsv(0, 0, v), ThemeService.DeHsv(m, 1, v), 0);
        _v.Trilho = new LinearGradientBrush(Colors.Black, ThemeService.DeHsv(m, s, 1), 0);
        _volta.InvalidateVisual(); _s.InvalidateVisual(); _v.InvalidateVisual();
        _volta.Girou(puro);
        // a cor escolhida ilumina o painel por dentro
        var g = new DrawingGroup();
        var tudo = new RectangleGeometry(new Rect(0, 0, 272, 380));
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(Tinta.Css("#212124"), Tinta.Css("#161618"), 90), null, tudo));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush(Tinta.Com(c, .15), Tinta.Com(c, 0)) { MappingMode = BrushMappingMode.Absolute, Center = new(136, 128), GradientOrigin = new(136, 128), RadiusX = 190, RadiusY = 190 }, null, tudo));
        Background = new DrawingBrush(g) { Stretch = Stretch.Fill };
        _pintando = false;
    }

    /// <summary>Um Slider (teclado e leitor de tela já prontos) com desenho e mouse próprios.</summary>
    internal abstract class Controle : Slider
    {
        public Color Cor;
        protected Controle() { Template = new ControlTemplate(typeof(Slider)); FocusVisualStyle = null; Focusable = true; IsSnapToTickEnabled = false; }
        protected abstract void Ir(Point p);
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Ir(e.GetPosition(this)); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Ir(e.GetPosition(this)); }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); InvalidateVisual(); }
        protected bool MostraFoco => IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;

        /// <summary>A conta: uma bolinha de vidro com a cor, borda clara e brilho em volta.</summary>
        protected static void Conta(DrawingContext dc, Point p, double raio, Color c, double alcance, double forca)
        {
            dc.DrawEllipse(new RadialGradientBrush(new GradientStopCollection { new(Tinta.Com(c, forca), raio / alcance * .8), new(Tinta.Com(c, 0), 1) }), null, p, alcance, alcance);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(200, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)), null, new(p.X, p.Y + 2), raio + 4, raio + 4);
            dc.DrawEllipse(Tinta.Lisa(c), null, p, raio - 1, raio - 1);
            dc.DrawEllipse(new RadialGradientBrush(Tinta.Css("#ffffff80"), Tinta.Css("#ffffff00")) { Center = new(.5, .15), GradientOrigin = new(.5, .15), RadiusX = .6, RadiusY = .6 }, null, p, raio - 2, raio - 2);
            dc.DrawEllipse(null, new Pen(Tinta.Lisa("#f4f4f4"), 2.5), p, raio - 1.25, raio - 1.25);
        }
    }

    private sealed class Volta : Controle
    {
        private const double Lado = 208;
        private static readonly Color[] Espectro = { Colors.Red, Colors.Yellow, Colors.Lime, Colors.Cyan, Colors.Blue, Colors.Magenta, Colors.Red };
        // tudo que gira ou brilha é camada parada com uma rotação por cima
        private readonly RotateTransform _giro = new(0, .5, .5), _giroBorda = new();
        private readonly Grid _camadas = new() { IsHitTestVisible = false };
        private readonly Peca _corpo;
        private readonly Topo _topo;

        public Volta()
        {
            Width = Height = Lado; Maximum = 359; SmallChange = 1; LargeChange = 15; Cursor = Cursors.Hand;
            var cores = new (double, Color)[7];
            for (int i = 0; i < 7; i++) cores[i] = (i / 6.0, Espectro[i]);
            // a volta é mais forte onde a cor está
            var mascara = Tinta.Volta(208, 0, new[] { (0, Colors.Black), (70 / 360.0, Tinta.Css("#00000099")), (290 / 360.0, Tinta.Css("#00000099")), (1, Colors.Black) }).Clone();
            mascara.RelativeTransform = _giro;
            const double R = Lado / 2;
            Border Anel(double de, double ate) => new() { Background = Tinta.Volta(416, 0, cores, de / R, ate / R), OpacityMask = mascara };

            _camadas.Children.Add(new Peca
            {
                CornerRadius = new(R), Sombra = new Sombras("inset 0 3px 9px #000000, 0 1px 0 #ffffff1c"),
                Background = new RadialGradientBrush(new GradientStopCollection { new(Tinta.Css("#060607"), 90 / R), new(Tinta.Css("#0b0b0c"), 103 / R) }),
            });
            var aura = Anel(87, 97);
            aura.Effect = new BlurEffect { Radius = 18, RenderingBias = RenderingBias.Performance };
            aura.Opacity = .85;
            _camadas.Children.Add(aura);
            _camadas.Children.Add(Anel(90, 94));
            _camadas.Children.Add(_corpo = new Peca { Margin = new(30), CornerRadius = new(74), Sombra = new Sombras("inset 0 1.5px 0 #ffffff3d, inset 0 -1px 0 #000000, 0 7px 16px #000000, 0 0 0 5px #0a0a0b") });
            // a borda serrilhada gira junto com o disco
            Color cl = Tinta.Css("#ffffff30"), es = Tinta.Css("#00000080");
            _camadas.Children.Add(new Border
            {
                Margin = new(30), RenderTransformOrigin = new(.5, .5), RenderTransform = _giroBorda,
                Background = Tinta.Volta(444, 0, new[] { (0, cl), (.3, cl), (.45, es), (.85, es), (1, cl) }, 67 / 74.0, 1, 90),
            });
            _camadas.Children.Add(new Border { Margin = new(37), CornerRadius = new(67), Background = Grao(), BorderBrush = Tinta.Lisa("#ffffff14"), BorderThickness = new(0, 1, 0, 0) });
            _camadas.Children.Add(_topo = new Topo { Dono = this });
            AddVisualChild(_camadas);
        }

        /// <summary>O grão do metal escovado.</summary>
        private static ImageBrush Grao()
        {
            var r = new Random(7);
            var px = new byte[160 * 160 * 4];
            for (int i = 0; i < px.Length; i += 4) { byte a = (byte)r.Next(0, 16); bool claro = r.Next(2) == 0; px[i] = px[i + 1] = px[i + 2] = claro ? a : (byte)0; px[i + 3] = a; }
            return new ImageBrush(BitmapSource.Create(160, 160, 96, 96, PixelFormats.Pbgra32, null, px, 640)) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new(0, 0, 160, 160) };
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int i) => _camadas;
        protected override Size MeasureOverride(Size s) { _camadas.Measure(new(Lado, Lado)); return new(Lado, Lado); }
        protected override Size ArrangeOverride(Size s) { _camadas.Arrange(new(0, 0, Lado, Lado)); return new(Lado, Lado); }
        protected override HitTestResult? HitTestCore(PointHitTestParameters h) => (h.HitPoint - new Point(Lado / 2, Lado / 2)).Length <= Lado / 2 ? new PointHitTestResult(this, h.HitPoint) : null;

        public void Girou(Color puro)
        {
            double a = Value * Math.PI / 180;
            _giro.Angle = _giroBorda.Angle = Value;
            var g = new DrawingGroup();
            var tudo = new RectangleGeometry(new Rect(0, 0, 1, 1));
            g.Children.Add(new GeometryDrawing(new LinearGradientBrush(Tinta.Css("#303034"), Tinta.Css("#18181a"), 90), null, tudo));
            var luz = new Point(.5 + .62 * Math.Sin(a), .5 - .62 * Math.Cos(a));
            g.Children.Add(new GeometryDrawing(new RadialGradientBrush(Tinta.Com(Cor, .42), Tinta.Com(Cor, 0)) { Center = luz, GradientOrigin = luz, RadiusX = .8, RadiusY = .8 }, null, tudo));
            _corpo.Background = new DrawingBrush(g);
            _topo.Puro = puro;
            _topo.InvalidateVisual();
        }

        protected override void Ir(Point p) => Value = (Math.Atan2(p.X - Lado / 2, Lado / 2 - p.Y) * 180 / Math.PI + 360) % 360;

        protected override void OnKeyDown(KeyEventArgs e)
        {
            // o espectro é um círculo: passar do fim volta ao começo
            int passo = e.Key switch { Key.Right or Key.Up => 1, Key.Left or Key.Down => -1, _ => 0 };
            if (passo == 0) { base.OnKeyDown(e); _topo.InvalidateVisual(); return; }
            e.Handled = true;
            Value = (Value + passo + 360) % 360;
            _topo.InvalidateVisual();
        }

        private sealed class Topo : FrameworkElement
        {
            public Color Puro;
            public required Volta Dono;
            protected override void OnRender(DrawingContext dc)
            {
                double a = Dono.Value * Math.PI / 180;
                var p = new Point(Lado / 2 + 92 * Math.Sin(a), Lado / 2 - 92 * Math.Cos(a));
                Conta(dc, p, 12, Puro, 32, .8);
                if (Dono.MostraFoco) dc.DrawEllipse(null, new Pen(Tinta.Lisa("#f4f4f4"), 2), p, 16, 16);
            }
        }
    }

    internal sealed class Ranhura : Controle
    {
        public Brush? Trilho;
        public Ranhura() { Height = 32; Maximum = 100; SmallChange = 1; LargeChange = 10; Cursor = Cursors.Hand; }
        protected override Size MeasureOverride(Size s) => new(0, 32);
        protected override void Ir(Point p) => Value = Math.Clamp((p.X - 11) / Math.Max(1, ActualWidth - 22), 0, 1) * 100;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, y = 16;
            if (w < 30) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, 32));
            dc.DrawRoundedRectangle(Tinta.Lisa("#ffffff1f"), null, new Rect(0, y - 4, w, 10), 5, 5);
            dc.DrawRoundedRectangle(Tinta.Lisa("#060607"), null, new Rect(0, y - 5, w, 10), 5, 5);
            dc.DrawRoundedRectangle(Trilho, null, new Rect(3, y - 2, w - 6, 4), 2, 2);
            Conta(dc, new(11 + (w - 22) * Value / 100, y), 11, Cor, 24, .7);
            if (MostraFoco) dc.DrawRoundedRectangle(null, new Pen(Tinta.Lisa("#f4f4f4"), 2), new Rect(1, 1, w - 2, 30), 8, 8);
        }
    }
}

/// <summary>O volume do trecho: nome, porcentagem e barra. Quando a barra para, um acorde curto toca nesse volume.</summary>
public sealed class VolumeDoTrecho : StackPanel
{
    private readonly DiscoDeCor.Ranhura _barra;
    private readonly TextBlock _valor = Ui.Linha("", 16, false, "TextSoft");

    public VolumeDoTrecho()
    {
        var s = AppServices.Settings;
        // no zero o trecho pareceria quebrado
        _barra = new() { Minimum = 5, SmallChange = 5, Value = s.VolumeTrecho, Cor = ((SolidColorBrush)Ui.Cor("Accent")).Color };
        AutomationProperties.SetName(_barra, T("Volume do trecho"));
        var topo = new DockPanel();
        DockPanel.SetDock(_valor, Dock.Right);
        topo.Children.Add(_valor); topo.Children.Add(Ui.Linha(T("Volume do trecho"), 16, true));
        Children.Add(topo); Children.Add(_barra.Em(0, 4));
        var parou = new DispatcherTimer { Interval = TimeSpan.FromSeconds(.25) };
        parou.Tick += (_, _) =>
        {
            if (_barra.IsMouseCaptured) return;
            parou.Stop();
            AppServices.SaveSettings();
            if (IsVisible) Audio.Previa.Amostra();
        };
        _barra.ValueChanged += (_, _) => { s.VolumeTrecho = (int)Math.Round(_barra.Value); s.ViuVolume = true; Pintar(); parou.Stop(); parou.Start(); };
        Pintar();
    }

    private void Pintar()
    {
        double p = _barra.Value / 100;
        _valor.Text = $"{Math.Round(_barra.Value)}%";
        _barra.Trilho = new LinearGradientBrush(new GradientStopCollection { new(_barra.Cor, p), new(Tinta.Com(_barra.Cor, 0), p) }, 0);
        _barra.InvalidateVisual();
    }
}
