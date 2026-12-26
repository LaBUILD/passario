using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Passarinho.App.Services;

namespace Passarinho.App.Views;

/// <summary>Todas as músicas encontradas, com busca (na janela larga elas ficam ao lado, e esta tela não é usada).</summary>
public sealed class HistoryView : FolhaView
{
    private readonly ListaMusicas _lista;
    private readonly Button _limpar;

    public HistoryView(MainWindow main) : base(main, T("Encontradas"))
    {
        Tocavel(T("Voltar à página inicial"), Main.ShowHome);
        _lista = new ListaMusicas(Main.ShowResultFromHistory, false, 24);
        Children.Add(_lista.Na(1));
        _limpar = Ui.Botao("TeclaMenor", "IcoTrash", T("Limpar"), Main.Limpar).Em(24, 16, 24, 24);
        _limpar.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(_limpar.Na(2));
        Atualizar();
    }

    public void Buscar() => _lista.Focar();
    public override void Atualizar()
    {
        _limpar.Visibility = AppServices.History.Items.Any(x => !x.Favorita) ? Visibility.Visible : Visibility.Collapsed;
        _lista.Montar();
    }

    protected override void Arruma()
    {
        base.Arruma();
        _lista.Margin = new(Margem, 0, Margem, 0);
    }
}
