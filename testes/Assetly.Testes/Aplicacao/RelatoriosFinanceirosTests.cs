using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class RelatoriosFinanceirosTests
{
    private static readonly DateOnly Hoje = new(2026, 3, 15);

    [Fact]
    public void FluxoCategoriasPessoasEProjecao()
    {
        var (fonte, relatorios) = Novo();
        var ana = Bem.Criar(new NomeBem("Ana"), TipoBem.Pessoa);
        fonte.Bens.Salvar(ana);
        var contas = new GerenciarContas(fonte);
        var corrente = contas.Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 1000m, new DateOnly(2026, 1, 1), null));
        var cartao = contas.Criar(new ContaComando("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, new DateOnly(2026, 1, 1), null, 5000m, 3, 10, corrente.Id));
        var lancamentos = new Lancamentos(fonte);
        var alimentacao = CategoriasPadrao.Todas.Single(d => d.Nome == "Alimentação").Chave;
        var supermercado = CategoriasPadrao.Todas.Single(d => d.Nome == "Supermercado").Chave;
        void Despesa(ContaFinanceira conta, decimal valor, DateOnly data, string chave, BemId? pessoa = null, DateOnly? pago = null) =>
            lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, valor, data, pago, $"d{valor}", CategoriasPadrao.Id(chave), pessoa));

        var salario = lancamentos.Registrar(new LancamentoComando(TipoLancamento.Receita, corrente.Id, null, 3000m, new DateOnly(2026, 3, 5), null,
            "Salário", CategoriasPadrao.Id(CategoriasPadrao.Salario), Recorrente: true)).Single();
        lancamentos.Pagar(OrigemMovimento.Lancamento, salario.Id.Valor, new DateOnly(2026, 3, 5)); // já pago: gera abril
        Despesa(corrente, 400m, new DateOnly(2026, 2, 10), supermercado, ana.Id, new DateOnly(2026, 2, 10));
        Despesa(corrente, 100m, new DateOnly(2026, 3, 8), alimentacao, pago: new DateOnly(2026, 3, 8));
        Despesa(cartao, 300m, new DateOnly(2026, 3, 2), supermercado, ana.Id); // fatura de 10/03 (já vencida e sem pagamento)
        Despesa(corrente, 200m, new DateOnly(2026, 4, 20), CategoriasPadrao.Energia);

        var fluxo = relatorios.Fluxo(Hoje, 3);
        fluxo.Select(f => f.Mes.Month).ShouldBe([1, 2, 3]);
        fluxo[1].Despesas.ShouldBe(400m);
        fluxo[2].Receitas.ShouldBe(3000m);
        fluxo[2].Despesas.ShouldBe(400m);

        var categorias = relatorios.PorCategoria(new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 31), TipoLancamento.Despesa);
        var comida = categorias.Single();
        comida.Categoria.ShouldBe(CategoriasPadrao.Id(alimentacao)); // supermercado soma na principal
        comida.Total.ShouldBe(800m);
        comida.Subcategorias.Single().Total.ShouldBe(700m);
        relatorios.PorCategoria(new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 31), TipoLancamento.Despesa, ana.Id).Single().Total.ShouldBe(700m);
        relatorios.PorPessoa(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)).Single(p => p.Pessoa == ana.Id).Despesas.ShouldBe(700m);

        var projecao = relatorios.Projecao(Hoje, 3);
        // Hoje: 1000 + 3000 − 400 − 100 = 3500. Março ainda paga a fatura vencida (300).
        projecao[0].Saidas.ShouldBe(300m);
        projecao[0].Saldo.ShouldBe(3200m);
        // Abril: salário previsto (gerado ao pagar março) e a conta de energia.
        projecao[1].Entradas.ShouldBe(3000m);
        projecao[1].Saidas.ShouldBe(200m);
        // Maio: o salário recorrente se repete mesmo sem existir ainda.
        projecao[2].Entradas.ShouldBe(3000m);
        projecao[2].Saldo.ShouldBe(3200m + 2800m + 3000m);
    }

    private static (FonteFinanceira, RelatoriosFinanceiros) Novo()
    {
        var banco = new BancoDadosAssetly(new FabricaConexaoSqlite(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}", "assetly.sqlite3")));
        banco.Inicializar();
        var fabrica = banco.FabricaConexao;
        var fonte = new FonteFinanceira(new RepositorioContaFinanceiraSqlite(fabrica), new RepositorioCategoriaSqlite(fabrica),
            new RepositorioLancamentoSqlite(fabrica), new RepositorioVinculoFinanceiroSqlite(fabrica), new RepositorioConfiguracaoFinanceiraSqlite(fabrica),
            new RepositorioBemSqlite(fabrica), new RepositorioDespesaSqlite(fabrica), new RepositorioManutencaoSqlite(fabrica),
            new RepositorioAbastecimentoSqlite(fabrica), new RepositorioGastoSaudeSqlite(fabrica), new RepositorioAtivoSqlite(fabrica),
            new RepositorioOperacaoInvestimentoSqlite(fabrica));
        new GerenciarCategorias(fonte.Categorias, fonte.Lancamentos, fonte.Vinculos).GarantirPadrao();
        var planejamento = new PlanejamentoFinanceiro(fonte, new RepositorioOrcamentoSqlite(fabrica), new RepositorioMetaSqlite(fabrica));
        return (fonte, new RelatoriosFinanceiros(fonte, planejamento));
    }
}
