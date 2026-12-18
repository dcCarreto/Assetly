using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Financeiro;
using static Assetly.Apresentacao.Visao.DialogoApoio;
using static Assetly.Apresentacao.Visao.FinancasApoio;

namespace Assetly.Apresentacao.Visao;

/// <summary>Linha da lista: marcada = ligada ao bem.</summary>
internal sealed class LinhaLancamentoDoBem(Lancamento lancamento, string categoria)
{
    public bool Ligado { get; set; }
    public string Data { get; } = Formatador.Data(lancamento.Data);
    public string Descricao { get; } = lancamento.Descricao;
    public string Categoria { get; } = categoria;
    public string Valor { get; } = ValorComSinalTexto(lancamento.Tipo == TipoLancamento.Receita ? lancamento.Valor.Valor : -lancamento.Valor.Valor, lancamento.Valor.CodigoMoeda);
    public LancamentoId Id { get; } = lancamento.Id;
}

/// <summary>Os lançamentos do financeiro que tratam de um imóvel, veículo ou outro bem (IPTU, IPVA, seguro, condomínio
/// pagos pela conta): marcar liga, desmarcar solta. O mesmo vínculo é escolhido no formulário do lançamento.</summary>
internal static class LancamentosDoBemDialogo
{
    internal static void Mostrar(ContextoAplicacao contexto, BemId bem, string nomeBem)
    {
        var categoria = NomesCategorias(contexto.RepositorioCategoria.Listar());
        var linhas = contexto.RepositorioLancamento.Listar()
            .Where(l => l.Tipo != TipoLancamento.Transferencia && (l.BemId is null || l.BemId == bem))
            .OrderByDescending(l => l.BemId == bem).ThenByDescending(l => l.Data)
            .Select(l => new LinhaLancamentoDoBem(l, categoria(l.CategoriaId)) { Ligado = l.BemId == bem })
            .ToList();
        if (linhas.Count == 0)
        {
            MostrarInformacao("Lançamentos do financeiro", "Ainda não há lançamentos em Finanças › Lançamentos para ligar a este bem.");
            return;
        }

        var grade = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, Height = 380, HeadersVisibility = DataGridHeadersVisibility.Column };
        TabelaApoio.AplicarEstiloBase(grade);
        grade.IsReadOnly = false;
        grade.Columns.Add(new DataGridCheckBoxColumn { Header = "Deste bem", Binding = new Binding(nameof(LinhaLancamentoDoBem.Ligado)) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = 80 });
        grade.Columns.Add(new DataGridTextColumn { Header = "Data", Binding = new Binding(nameof(LinhaLancamentoDoBem.Data)), IsReadOnly = true, Width = 100 });
        grade.Columns.Add(new DataGridTextColumn { Header = "Descrição", Binding = new Binding(nameof(LinhaLancamentoDoBem.Descricao)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grade.Columns.Add(new DataGridTextColumn { Header = "Categoria", Binding = new Binding(nameof(LinhaLancamentoDoBem.Categoria)), IsReadOnly = true, Width = 170 });
        grade.Columns.Add(new DataGridTextColumn { Header = "Valor", Binding = new Binding(nameof(LinhaLancamentoDoBem.Valor)), IsReadOnly = true, Width = 120 });
        grade.ItemsSource = linhas;

        var busca = CampoTexto("Buscar por descrição ou categoria (ex.: IPTU)", null);
        var vista = CollectionViewSource.GetDefaultView(linhas);
        busca.TextChanged += (_, _) => vista.Filter = busca.Text.Trim() is { Length: > 0 } termo
            ? o => o is LinhaLancamentoDoBem l && $"{l.Descricao} {l.Categoria}".Contains(termo, StringComparison.CurrentCultureIgnoreCase)
            : null;

        var explicacao = new TextBlock
        {
            Text = "Marque o que foi pago ou recebido por este bem. Num imóvel alugado, IPTU, condomínio e administração ligados a ele entram como dedução no carnê-leão.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)Application.Current.Resources["TextSecondary"]
        };
        if (MostrarFormulario($"Lançamentos do financeiro: {nomeBem}", UiApoio.Coluna(10, explicacao, busca, grade), () =>
            {
                grade.CommitEdit(DataGridEditingUnit.Row, true);
                contexto.Lancamentos().LigarAoBem(bem, linhas.Where(l => l.Ligado).Select(l => l.Id).ToList());
            }, 860))
        {
            contexto.NotificarAlteracao();
        }
    }

    /// <summary>Despesas ligadas ao bem pagas no ano, pela conta (para a ficha); nulo se não há.</summary>
    internal static string? PagoNoAno(ContextoAplicacao contexto, BemId bem, int ano)
    {
        var pagos = contexto.RepositorioLancamento.Listar()
            .Where(l => l.BemId == bem && l.Tipo == TipoLancamento.Despesa && l.PagoEm?.Year == ano)
            .Select(l => (Dinheiro?)l.Valor).ToList();
        return pagos.Count == 0 ? null : Formatador.Total(pagos);
    }
}
