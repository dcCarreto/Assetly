using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Financeiro;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ResultadoDoMesTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 5);

    private static MovimentoFinanceiro Movimento(TipoLancamento tipo, decimal valor, string data, string? pagoEm = null, string moeda = "BRL") =>
        new(OrigemMovimento.Lancamento, Guid.NewGuid(), tipo, null, null, valor, moeda, DateOnly.Parse(data),
            pagoEm is null ? null : DateOnly.Parse(pagoEm), "teste", null, null, null);

    [Fact]
    public void SeparaSaidasPagasDasAPagarSoNoMesENaMoeda()
    {
        var resultado = ResultadoDoMes.Calcular(
        [
            Movimento(TipoLancamento.Receita, 6500m, "2026-12-01", "2026-12-01"),
            Movimento(TipoLancamento.Despesa, 571.30m, "2026-12-02", "2026-12-02"),
            Movimento(TipoLancamento.Despesa, 3363.56m, "2026-12-20"),
            Movimento(TipoLancamento.Despesa, 999m, "2026-11-30"),               // mês anterior
            Movimento(TipoLancamento.Despesa, 50m, "2026-12-10", moeda: "USD"),   // outra moeda
            Movimento(TipoLancamento.Transferencia, 1000m, "2026-12-03", "2026-12-03")
        ], Hoje, "BRL");

        resultado.Entradas.ShouldBe(6500m);
        resultado.SaidasPagas.ShouldBe(571.30m);
        resultado.SaidasAPagar.ShouldBe(3363.56m);
        resultado.Saidas.ShouldBe(3934.86m);
        resultado.Resultado.ShouldBe(2565.14m);
    }
}
