using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Assetly.Aplicacao.Repositorio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Quando e em qual computador cada registro foi criado, alterado ou excluído (útil com a sincronização entre os PCs
/// da família). Guardado por 2 anos.</summary>
internal static class HistoricoDialogo
{
    private static readonly Dictionary<string, string> Tabelas = new()
    {
        ["bens"] = "Bem", ["garantias"] = "Garantia", ["manutencoes"] = "Manutenção", ["documentos"] = "Documento", ["saude"] = "Convênio",
        ["gastos_saude"] = "Gasto de saúde", ["veiculos"] = "Ficha do veículo", ["imoveis"] = "Ficha do imóvel", ["despesas"] = "Conta do bem",
        ["abastecimentos"] = "Abastecimento", ["lancamentos"] = "Lançamento", ["contas_financeiras"] = "Conta", ["ativos"] = "Investimento",
        ["operacoes_investimento"] = "Operação", ["emprestimos"] = "Empréstimo", ["pessoas"] = "Dados da pessoa", ["compromissos_saude"] = "Saúde da família",
        ["fipe_veiculos"] = "Tabela FIPE", ["vendas_bens"] = "Venda", ["contratos_aluguel"] = "Contrato de aluguel", ["fotos_bens"] = "Foto do bem"
    };

    internal static void Mostrar(ContextoAplicacao contexto, string titulo, IReadOnlyList<EntradaHistorico> entradas)
    {
        var recursos = Application.Current.Resources;
        var nomes = contexto.RepositorioBem.Listar().ToDictionary(b => b.Id, b => b.Nome.Valor);
        var lista = new ListBox { Style = (Style)recursos["ListaArquivosStyle"], Height = 340 };
        System.Windows.Automation.AutomationProperties.SetName(lista, "Histórico de alterações");
        lista.ItemsSource = entradas.Count == 0
            ? ["Nenhuma alteração registrada ainda (o histórico começa nesta versão)."]
            : entradas.Select(e =>
                $"{Formatador.DataHora(e.Em.LocalDateTime)}   ·   {e.Acao switch { 'I' => "criado", 'U' => "alterado", _ => "excluído" }}   ·   " +
                $"{Tabelas.GetValueOrDefault(e.Tabela, e.Tabela)}{(e.Bem is { } b && nomes.TryGetValue(b, out var nome) ? $" ({nome})" : string.Empty)}   ·   " +
                $"no computador {e.Dispositivo}").ToList();
        var janela = new Window
        {
            Title = titulo,
            Width = 760,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = DialogoApoio.Posicao(),
            Owner = DialogoApoio.DonoDialogo(),
            ResizeMode = ResizeMode.NoResize
        };
        var nota = UiApoio.Texto("Cada criação, alteração e exclusão fica anotada com a hora e o nome do computador (guardado por 2 anos). " +
            "Alterações feitas pelo próprio programa (alertas, índice de busca) não entram.", 12, FontWeights.Normal, (Brush)recursos["TextSecondary"]);
        nota.TextWrapping = TextWrapping.Wrap;
        nota.Margin = new Thickness(0, 0, 0, 10);
        var fechar = AcoesApoio.BotaoSecundario("Fechar", janela.Close);
        fechar.HorizontalAlignment = HorizontalAlignment.Right;
        var raiz = new DockPanel();
        var rodape = new Border { Padding = new Thickness(16, 12, 16, 12), Child = fechar, BorderBrush = (Brush)recursos["CardBorder"], BorderThickness = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(rodape, Dock.Bottom);
        raiz.Children.Add(rodape);
        raiz.Children.Add(new Border { Padding = new Thickness(18, 16, 18, 16), Child = UiApoio.Coluna(0, nota, lista) });
        JanelaEscura.PrepararDialogo(janela, titulo, raiz);
        DialogoApoio.ExibirModal(janela);
    }
}
