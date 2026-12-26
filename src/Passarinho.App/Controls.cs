using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Passarinho.App;

/// <summary>Ícone de traço desenhado num quadro 24×24. Pega a cor do botão onde está (<see cref="Ui.CorIconeProperty"/>) ou a do texto.</summary>
public sealed class Ico : FrameworkElement
{
    private static FrameworkPropertyMetadata Desenha(object? v) => new(v, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(nameof(Data), typeof(object), typeof(Ico), Desenha(null));
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(Ico), Desenha(null));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(Ico), Desenha(1.6));

    /// <summary>O desenho (Geometry). É object para poder vir do Tag de um botão.</summary>
    public object? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public Brush? Brush { get => (Brush?)GetValue(BrushProperty); set => SetValue(BrushProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public Ico() { Width = Height = 18; }
    /// <summary>Preenchido por dentro (a estrela marcada).</summary>
    public bool Cheio { get; init; }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == Ui.CorIconeProperty || e.Property == TextElement.ForegroundProperty) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Data is not Geometry g) return;
        double s = Math.Min(ActualWidth, ActualHeight) / 24;
        dc.PushTransform(new ScaleTransform(s, s));
        var cor = Brush ?? Ui.GetCorIcone(this) ?? TextElement.GetForeground(this);
        dc.DrawGeometry(Cheio ? cor : null, new Pen(cor, Thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
        dc.Pop();
    }
}

/// <summary>O passarinho de óculos e headset (a marca), em vetor: os mesmos traços de Redesign-Nucleo/marca/passario-simbolo.svg.</summary>
public sealed class BirdIcon : FrameworkElement
{
    private static FrameworkPropertyMetadata Desenha(object v) => new(v, FrameworkPropertyMetadataOptions.AffectsRender);
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(BirdIcon), Desenha(Brushes.Black));
    public static readonly DependencyProperty CutProperty = DependencyProperty.Register(nameof(Cut), typeof(Brush), typeof(BirdIcon), Desenha(Brushes.White));

    /// <summary>Cor do desenho.</summary>
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary>Cor dos recortes (óculos). Deve ser a cor do fundo onde o ícone está.</summary>
    public Brush Cut { get => (Brush)GetValue(CutProperty); set => SetValue(CutProperty, value); }

    private const string Fone = "M181 270C180 257 166 256 164 269 161 294 166 323 181 346 188 356 202 348 197 337 185 315 181 293 181 270Z M153 258C149 291 154 326 171 354 175 362 169 368 161 366 130 358 107 330 107 298 107 272 121 252 139 246 148 243 154 249 153 258Z";
    private static readonly Geometry Corpo = Le("M140 262C140 174 204 121 290 121S440 174 440 262H426C424 194 365 151 290 151S156 194 154 262Z M233 350A100 100 0 1 1 347 350Q337 359 333 368L290 450 247 368Q243 359 233 350Z");
    private static readonly Geometry FoneE = Le(Fone), FoneD = Espelho(FoneE);
    private static readonly Geometry Oculos = Le("M209 243H371A4 4 0 0 1 371 258H209A4 4 0 0 1 209 243Z M205 255H282V262C282 285 265 300 243.5 300S205 285 205 262ZM298 255H375V262C375 285 358 300 336.5 300S298 285 298 262Z");

    private static Geometry Le(string d) { var g = Geometry.Parse("F1 " + d); g.Freeze(); return g; }
    private static Geometry Espelho(Geometry g) { var c = g.Clone(); c.Transform = new MatrixTransform(-1, 0, 0, 1, 580, 0); c.Freeze(); return c; }

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Min(ActualWidth / 380, ActualHeight / 336);
        dc.PushTransform(new MatrixTransform(s, 0, 0, s, (ActualWidth - 380 * s) / 2 - 100 * s, (ActualHeight - 336 * s) / 2 - 116 * s));
        foreach (var g in new[] { Corpo, FoneE, FoneD }) dc.DrawGeometry(Fill, null, g);
        dc.DrawGeometry(Cut, null, Oculos);
        dc.Pop();
    }
}
