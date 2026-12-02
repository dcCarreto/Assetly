using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;

namespace Assetly.Aplicacao.Financeiro;

public sealed record FluxoMes(DateOnly Mes, decimal Receitas, decimal Despesas)
{
    public decimal Resultado => Receitas - Despesas;
}

public sealed record TotalCategoria(CategoriaId? Categoria, decimal Total, decimal Percentual, IReadOnlyList<(CategoriaId? Subcategoria, decimal Total)> Subcategorias);

public sealed record TotalPessoa(BemId? Pessoa, decimal Receitas, decimal Despesas);

/// <param name="Saldo">Saldo previsto das contas (sem cartões) no fim do mês.</param>
public sealed record ProjecaoMes(DateOnly Mes, decimal Entradas, decimal Saidas, decimal Saldo);

public sealed record OrcadoRealizado(Orcamento Orcamento, decimal OrcadoNoPeriodo, decimal Realizado, int Meses)
{
    public decimal Diferenca => OrcadoNoPeriodo - Realizado;
    public decimal MediaMensal => Meses == 0 ? 0 : Realizado / Meses;
}

/// <summary>
/// Relatórios do financeiro, em reais, pela data de competência (vencimento ou compra; pago ou não): fluxo de caixa mês a
/// mês, totais por categoria e por pessoa, projeção dos próximos meses e orçado × realizado. Transferências não contam
/// (não são receita nem despesa). Todos podem ser filtrados por pessoa.
/// </summary>
public sealed class RelatoriosFinanceiros(FonteFinanceira fonte, PlanejamentoFinanceiro planejamento)
{
    private const string Moeda = "BRL";
    private readonly FonteFinanceira _fonte = fonte ?? throw new ArgumentNullException(nameof(fonte));
    private readonly PlanejamentoFinanceiro _planejamento = planejamento ?? throw new ArgumentNullException(nameof(planejamento));

    public IReadOnlyList<FluxoMes> Fluxo(DateOnly ultimoMes, int meses, BemId? pessoa = null)
    {
        var movimentos = Validos(pessoa);
        var fim = new DateOnly(ultimoMes.Year, ultimoMes.Month, 1);
        return Enumerable.Range(0, meses).Select(i => fim.AddMonths(i - meses + 1)).Select(mes =>
        {
            var doMes = movimentos.Where(m => m.Data.Year == mes.Year && m.Data.Month == mes.Month).ToList();
            return new FluxoMes(mes, doMes.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor), doMes.Where(m => m.Tipo == TipoLancamento.Despesa).Sum(m => m.Valor));
        }).ToList();
    }

    public IReadOnlyList<TotalCategoria> PorCategoria(DateOnly inicio, DateOnly fim, TipoLancamento tipo, BemId? pessoa = null)
    {
        var pai = _fonte.Categorias.Listar().Where(c => c.PaiId is not null).ToDictionary(c => c.Id, c => c.PaiId!.Value);
        var doPeriodo = Validos(pessoa).Where(m => m.Tipo == tipo && m.Data >= inicio && m.Data <= fim).ToList();
        var total = doPeriodo.Sum(m => m.Valor);
        return doPeriodo
            .GroupBy(m => m.Categoria is { } c && pai.TryGetValue(c, out var principal) ? principal : m.Categoria)
            .Select(g => new TotalCategoria(g.Key, g.Sum(m => m.Valor), total == 0 ? 0 : g.Sum(m => m.Valor) / total,
                g.Where(m => m.Categoria != g.Key).GroupBy(m => m.Categoria).Select(s => (s.Key, s.Sum(m => m.Valor))).OrderByDescending(s => s.Item2).ToList()))
            .OrderByDescending(t => t.Total).ToList();
    }

    public IReadOnlyList<TotalPessoa> PorPessoa(DateOnly inicio, DateOnly fim) =>
        Validos(null).Where(m => m.Data >= inicio && m.Data <= fim)
            .GroupBy(m => m.Titular)
            .Select(g => new TotalPessoa(g.Key, g.Where(m => m.Tipo == TipoLancamento.Receita).Sum(m => m.Valor), g.Where(m => m.Tipo == TipoLancamento.Despesa).Sum(m => m.Valor)))
            .OrderByDescending(t => t.Despesas).ToList();

    /// <summary>Próximos meses: o que já está previsto (contas a pagar e a receber, parcelas) mais os recorrentes ainda não
    /// gerados (salário, aluguel, assinaturas — repetidos pelo valor do último), a partir do saldo de hoje das contas.</summary>
    public IReadOnlyList<ProjecaoMes> Projecao(DateOnly hoje, int meses, BemId? pessoa = null)
    {
        var livro = new LivroCaixa(_fonte);
        var movimentos = livro.Movimentos().Where(m => m.Moeda == Moeda && (pessoa is null || m.Titular == pessoa)).ToList();
        var contas = _fonte.Contas.Listar().Where(c => !c.Arquivada && !c.EhCartao && c.Moeda == Moeda && (pessoa is null || c.TitularId == pessoa)).ToList();
        var idsContas = contas.Select(c => c.Id).ToHashSet();
        var saldo = contas.Sum(c => LivroCaixa.Saldo(c, movimentos, hoje));

        // O último de cada série recorrente (mesma descrição, conta e tipo) se repete todo mês depois dele.
        var recorrentes = movimentos.Where(m => m.Recorrente && m.Tipo != TipoLancamento.Transferencia)
            .GroupBy(m => (m.Descricao, m.Conta, m.Tipo)).Select(g => g.OrderByDescending(m => m.Data).First()).ToList();
        var inicio = new DateOnly(hoje.Year, hoje.Month, 1);
        var projecao = new List<ProjecaoMes>();
        for (var i = 0; i < meses; i++)
        {
            var mes = inicio.AddMonths(i);
            var fimMes = mes.AddMonths(1).AddDays(-1);
            // Em aberto com data no mês (o que já venceu e não foi pago entra no mês atual).
            var abertos = movimentos.Where(m => m.PagoEm is null && (i == 0 ? m.Data <= fimMes : m.Data >= mes && m.Data <= fimMes)).ToList();
            var gerados = recorrentes.Where(r => r.Data < mes)
                .Select(r => r with { Data = r.Data.AddMonths(MesesEntre(r.Data, mes)), PagoEm = null }).ToList();
            var todos = abertos.Concat(gerados).ToList();
            decimal Efeito(MovimentoFinanceiro m) => m.Tipo switch
            {
                TipoLancamento.Receita => m.Valor,
                TipoLancamento.Despesa => -m.Valor,
                _ => (m.ContaDestino is { } destino && idsContas.Contains(destino) ? m.Valor : 0) - (m.Conta is { } origem && idsContas.Contains(origem) ? m.Valor : 0)
            };
            var entradas = todos.Select(Efeito).Where(v => v > 0).Sum();
            var saidas = -todos.Select(Efeito).Where(v => v < 0).Sum();
            // Compras no cartão já entraram como pagas na data delas; o que pesa no caixa é a fatura, prevista pelo restante das faturas.
            var faturas = _fonte.Contas.Listar().Where(c => c.EhCartao && !c.Arquivada && c.Moeda == Moeda && (pessoa is null || c.TitularId == pessoa))
                .SelectMany(c => LivroCaixa.Faturas(c, movimentos, hoje)).Where(f => f.Restante > 0 && (i == 0 ? f.Vencimento <= fimMes : f.Vencimento >= mes && f.Vencimento <= fimMes))
                .Sum(f => f.Restante);
            saidas += faturas;
            saldo += entradas - saidas;
            projecao.Add(new ProjecaoMes(mes, entradas, saidas, saldo));
        }

        return projecao;
    }

    public IReadOnlyList<OrcadoRealizado> OrcadoVersusRealizado(int ano, DateOnly hoje)
    {
        var meses = ano < hoje.Year ? 12 : ano == hoje.Year ? hoje.Month : 0;
        var acompanhamentos = Enumerable.Range(1, Math.Max(meses, 1)).Take(meses).Select(m => _planejamento.Acompanhar(new DateOnly(ano, m, 1))).ToList();
        return acompanhamentos.SelectMany(a => a).GroupBy(a => a.Orcamento.Id)
            .Select(g => new OrcadoRealizado(g.First().Orcamento, g.First().Orcamento.LimiteMensal * meses, g.Sum(a => a.Gasto), meses))
            .OrderByDescending(o => o.Realizado).ToList();
    }

    private static int MesesEntre(DateOnly de, DateOnly mes) => (mes.Year - de.Year) * 12 + mes.Month - de.Month;

    private List<MovimentoFinanceiro> Validos(BemId? pessoa) =>
        new LivroCaixa(_fonte).Movimentos().Where(m => m.Moeda == Moeda && m.Tipo != TipoLancamento.Transferencia && (pessoa is null || m.Titular == pessoa)).ToList();
}
