using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Financeiro;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ProjecaoSaldoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 5);

    private static MovimentoFinanceiro Movimento(ContaFinanceira conta, TipoLancamento tipo, decimal valor, string data, string? pagoEm = null) =>
        new(OrigemMovimento.Lancamento, Guid.NewGuid(), tipo, conta.Id, null, valor, "BRL", DateOnly.Parse(data),
            pagoEm is null ? null : DateOnly.Parse(pagoEm), "teste", null, null, null);

    [Fact]
    public void DegrausVaoDeHojeAoFimDoMesComOAtrasadoHojeEOPagoNoDiaDoPagamento()
    {
        var corrente = ContaFinanceira.Criar("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", 0, new DateOnly(2026, 1, 1));
        var cartao = ContaFinanceira.Criar("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, new DateOnly(2026, 1, 1));
        var degraus = ProjecaoSaldo.Calcular([new SaldoConta(corrente, 17_852m, 0), new SaldoConta(cartao, -1_000m, 0)],
        [
            Movimento(corrente, TipoLancamento.Despesa, 214.37m, "2026-12-03"),               // atrasada: conta hoje
            Movimento(corrente, TipoLancamento.Despesa, 532.41m, "2026-12-05"),
            Movimento(corrente, TipoLancamento.Despesa, 780m, "2026-12-10"),
            Movimento(corrente, TipoLancamento.Despesa, 1_450m, "2026-12-10"),
            Movimento(corrente, TipoLancamento.Receita, 300m, "2026-12-01", pagoEm: "2026-12-17"), // paga com data futura
            Movimento(corrente, TipoLancamento.Despesa, 99m, "2027-01-04"),                   // mês que vem
            Movimento(corrente, TipoLancamento.Despesa, 50m, "2026-12-01", pagoEm: "2026-12-01"),  // já no saldo
            Movimento(cartao, TipoLancamento.Despesa, 360m, "2026-12-21")                     // cartão fica fora
        ], Hoje, "BRL");

        degraus.Select(d => d.Data.Day).ShouldBe([5, 5, 10, 17]);
        degraus.Select(d => d.Saldo).ShouldBe([17_852m, 17_105.22m, 14_875.22m, 15_175.22m]);
        degraus[2].Movimentos.Count.ShouldBe(2);
    }
}
