using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Passarinho.App.Audio;
using Passarinho.App.Services;

namespace Passarinho.App.Views;

/// <summary>De onde vem o som e por quanto tempo escutar.</summary>
public sealed class SourceView : FolhaView
{
    private readonly DispatcherTimer _atualiza = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly RadioButton _pc;
    private readonly StackPanel _programas = new();
    private readonly Grid _corpo = new(), _pe = new() { MaxWidth = 1120, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _primeira, _segunda, _tempo;
    private readonly Button _escutar;
    private List<AudioProgram> _lista = new();
    private AudioProgram? _escolhido;
    private bool _programa, _ocupado;

    public SourceView(MainWindow main) : base(main, T("O que você quer escutar?"))
    {
        _programa = AudioEnvironment.SupportsProcessCapture && AppServices.Settings.LastSource != "pc";
        _pc = Ui.Fonte("IcoMonitor", T("PC inteiro"), T("Tudo que sai nas caixas de som"), !_programa, () => { _programa = false; Pintar(); });
        _primeira = Ui.Pilha(_pc);
        _segunda = Ui.Pilha(Ui.Linha(T("Ou só um programa"), 16, true).Em(0, 0, 0, 16), _programas);
        _corpo.Children.Add(_primeira); _corpo.Children.Add(_segunda);
        Rola.Content = _corpo;
        Children.Add(Rola.Na(1));

        _tempo = Ui.Pilha(Ui.Linha(T("Por quanto tempo"), 16, true), Segmentos.Tempo(Pintar).Em(0, 16));
        _escutar = Ui.Botao("PrimaryButton", "IcoWave", T("Escutar o PC inteiro"), Escutar);
        _escutar.VerticalAlignment = VerticalAlignment.Bottom;
        _pe.Children.Add(_tempo); _pe.Children.Add(_escutar);
        Children.Add(_pe.Na(2));

        if (AudioEnvironment.SupportsProcessCapture)
        {
            _atualiza.Tick += async (_, _) => await Procurar();
            _atualiza.Start();
            _ = Procurar();
        }
        else _segunda.Visibility = Visibility.Collapsed; // só o Windows 11 sabe escutar um programa
        Pintar();
    }

    public override void Focar() => (_programa ? (UIElement)_escutar : _pc).Focus();

    private async Task Procurar()
    {
        if (_ocupado) return;
        _ocupado = true;
        try
        {
            var antes = _lista;
            _lista = await Task.Run(AudioEnvironment.ListPlayingPrograms);
            var s = AppServices.Settings;
            _escolhido = _lista.FirstOrDefault(p => p.ProcessId == _escolhido?.ProcessId) ?? _lista.FirstOrDefault(p => p.ProcessName == s.LastProcessName || p.DisplayName == s.LastSource);
            // só redesenha se mudou, para não tirar o foco de quem usa o teclado
            if (_programas.Children.Count == 0 || !antes.Select(p => (p.ProcessId, p.Detail)).SequenceEqual(_lista.Select(p => (p.ProcessId, p.Detail)))) Listar();
            Pintar();
        }
        finally { _ocupado = false; }
    }

    private void Listar()
    {
        _programas.Children.Clear();
        if (_lista.Count == 0) _programas.Children.Add(Ui.Nota(T("Nenhum programa está tocando som agora. Dê play no vídeo ou na música e ele aparece aqui.")));
        foreach (var p in _lista)
            _programas.Children.Add(Ui.Fonte("IcoWave", p.DisplayName, string.IsNullOrWhiteSpace(p.Detail) ? p.ProcessName + ".exe" : p.Detail,
                _programa && _escolhido?.ProcessId == p.ProcessId, () => { _programa = true; _escolhido = p; Pintar(); }).Em(0, _programas.Children.Count > 0 ? 8 : 0));
    }

    private void Pintar()
    {
        if (_escutar == null) return; // ainda montando
        int s = AppServices.Settings.DefaultSeconds;
        bool falta = _programa && _escolhido == null;
        _escutar.IsEnabled = !falta;
        Ui.Renomear(_escutar, falta ? T("Escolha um programa acima") : F($"Escutar {(_programa ? T("o ") + _escolhido!.DisplayName : T("o PC inteiro"))}{(s > 0 ? F($" por {s} s") : "")}"));
    }

    private void Escutar() => Main.StartListening(_programa && _escolhido is { } p ? new SourceChoice(false, p.ProcessId, p.DisplayName, p.ProcessName) : SourceChoice.Pc, AppServices.Settings.DefaultSeconds);

    protected override void Arruma()
    {
        base.Arruma();
        double m = Margem, largura = Math.Min(1120, Principal - 2 * m);
        _corpo.Margin = new(m, 8, m - 10, 24);
        _corpo.MaxWidth = 1120; _corpo.HorizontalAlignment = HorizontalAlignment.Left; _corpo.Width = largura;
        _pe.Margin = new(m, 16, m, Larga ? 56 : 24);
        _pe.Width = largura;
        foreach (var g in new[] { _corpo, _pe })
        {
            g.ColumnDefinitions.Clear(); g.RowDefinitions.Clear();
            var (a, b) = g == _corpo ? ((FrameworkElement)_primeira, (FrameworkElement)_segunda) : (_tempo, _escutar);
            if (Larga)
            {
                g.ColumnDefinitions.Add(new() { Width = Ui.Estrela() }); g.ColumnDefinitions.Add(new() { Width = new(64) }); g.ColumnDefinitions.Add(new() { Width = Ui.Estrela() });
                a.Na(); b.Na(0, 2).Em();
            }
            else
            {
                g.RowDefinitions.Add(new() { Height = GridLength.Auto }); g.RowDefinitions.Add(new() { Height = GridLength.Auto });
                a.Na(); b.Na(1).Em(0, g == _corpo ? 32 : 24);
            }
        }
    }

    public override void Dispose() => _atualiza.Stop();
}
