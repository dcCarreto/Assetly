using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class EmprestimosTests
{
    private static readonly DateOnly Inicio = new(2026, 1, 31);

    [Fact]
    public void PriceTemParcelasIguaisESacAmortizacaoIgual()
    {
        var conta = ContaFinanceiraId.Nova();
        var price = Emprestimo.Criar("Carro", TipoEmprestimo.Financiamento, "Banco", SistemaAmortizacao.Price, 10_000m, 1m, 12, Inicio, conta, null, null).Cronograma();
        price[0].Valor.ShouldBe(888.49m);
        price[0].Juros.ShouldBe(100m);
        price.Take(11).ShouldAllBe(p => p.Valor == 888.49m);
        price[^1].SaldoDevedor.ShouldBe(0);
        price.Sum(p => p.Amortizacao).ShouldBe(10_000m);
        price[1].Vencimento.ShouldBe(new DateOnly(2026, 2, 28));
        price[2].Vencimento.ShouldBe(new DateOnly(2026, 3, 31));

        var sac = Emprestimo.Criar("Casa", TipoEmprestimo.Financiamento, null, SistemaAmortizacao.Sac, 12_000m, 1m, 12, Inicio, conta, null, null).Cronograma();
        sac[0].Valor.ShouldBe(1_120m);
        sac[^1].Valor.ShouldBe(1_010m);
        sac.ShouldAllBe(p => p.Amortizacao == 1_000m);

        var semJuros = Emprestimo.Criar("Amigo", TipoEmprestimo.Outro, null, SistemaAmortizacao.Price, 1_000m, 0, 3, Inicio, conta, null, null).Cronograma();
        semJuros.Select(p => p.Valor).ShouldBe([333.33m, 333.33m, 333.34m]);
        Should.Throw<ArgumentException>(() => Emprestimo.Criar("x", TipoEmprestimo.Outro, null, SistemaAmortizacao.Price, 1_000m, 1m, 0, Inicio, conta, null, null));
    }

    [Fact]
    public void ParcelasViramLancamentosESaldoDevedorSegueOsPagamentos()
    {
        var f = Novo();
        var emprestimo = f.Emprestimos.Criar(new EmprestimoComando("Carro", TipoEmprestimo.Financiamento, "Banco", SistemaAmortizacao.Price, 10_000m, 1m, 12, Inicio, f.Conta.Id));
        var parcelas = f.Fonte.Lancamentos.Listar().OrderBy(l => l.Parcela).ToList();
        parcelas.Count.ShouldBe(12);
        parcelas.ShouldAllBe(l => l.Origem == OrigemLancamento.Emprestimo && l.OrigemId == emprestimo.Id.Valor && l.PagoEm == null);
        parcelas[0].Descricao.ShouldBe("Carro 1/12");
        parcelas[0].CategoriaId.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.Parcelas));

        new Lancamentos(f.Fonte).Pagar(OrigemMovimento.Lancamento, parcelas[0].Id.Valor, Inicio);
        new Lancamentos(f.Fonte).Pagar(OrigemMovimento.Lancamento, parcelas[1].Id.Valor, Inicio.AddMonths(1));
        var situacao = f.Emprestimos.Situacao().Single();
        situacao.Pagas.ShouldBe(2);
        situacao.SaldoDevedor.ShouldBe(emprestimo.Cronograma()[1].SaldoDevedor);
        situacao.Proxima!.Numero.ShouldBe(3);
        situacao.JurosPagos.ShouldBe(emprestimo.Cronograma().Take(2).Sum(p => p.Juros));

        // Renegociação: as pagas ficam, as abertas são refeitas.
        f.Emprestimos.Editar(emprestimo.Id, new EmprestimoComando("Carro", TipoEmprestimo.Financiamento, "Banco", SistemaAmortizacao.Price, 10_000m, 0.8m, 12, Inicio, f.Conta.Id));
        var depois = f.Fonte.Lancamentos.Listar();
        depois.Count.ShouldBe(12);
        depois.Count(l => l.PagoEm is not null).ShouldBe(2);
        depois.Single(l => l.Parcela == 1).Id.ShouldBe(parcelas[0].Id);

        var patrimonio = PatrimonioConsolidado.Calcular(new Assetly.Aplicacao.CasoDeUso.CalcularPatrimonio(f.Fonte.Bens, f.Fonte.Despesas).Executar(Inicio),
            new LivroCaixa(f.Fonte).Saldos(Inicio.AddMonths(1)), [], f.Emprestimos.Situacao());
        patrimonio.Emprestimos.ShouldBe(f.Emprestimos.Situacao().Single().SaldoDevedor);
        patrimonio.Contas.ShouldBe(5_000m - parcelas[0].Valor.Valor - parcelas[1].Valor.Valor);
        patrimonio.Liquido.ShouldBe(patrimonio.Contas - patrimonio.Emprestimos);

        f.Emprestimos.Excluir(emprestimo.Id);
        f.Fonte.Lancamentos.Listar().Count.ShouldBe(2);
        f.Emprestimos.Situacao().ShouldBeEmpty();
    }

    private static Financeiro Novo()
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
        var conta = new GerenciarContas(fonte).Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", 5_000m, new DateOnly(2026, 1, 1), null));
        return new Financeiro(fonte, new RepositorioEmprestimoSqlite(fabrica), conta);
    }

    private sealed record Financeiro(FonteFinanceira Fonte, IRepositorioEmprestimo Repositorio, ContaFinanceira Conta)
    {
        public Emprestimos Emprestimos => new(Fonte, Repositorio);
    }
}
