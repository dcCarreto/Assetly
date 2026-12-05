using Assetly.Apresentacao.Visao;
using Shouldly;

namespace Assetly.Testes.Apresentacao;

public class PainelTests
{
    [Theory]
    [InlineData("Conta vencida em 25/11/2026: IPVA (2/3).", "IPVA (2/3)")]
    [InlineData("Manutenção atrasada desde 02/12/2026: Revisar sensor e lente.", "Revisar sensor e lente")]
    [InlineData("Garantia vencida em 30/11/2026.", "Garantia vencida")]
    [InlineData("Convênio Resgate Demo vencido em 01/12/2026.", "Convênio Resgate Demo vencido")]
    [InlineData("Lembrete sem data", "Lembrete sem data")]
    public void TituloCurtoFicaComOQueVence(string mensagem, string esperado) => ModuloPainel.TituloCurto(mensagem).ShouldBe(esperado);

    /// <summary>Eixo do gráfico do Patrimônio: três linhas redondas que cobrem os valores (o protótipo usa 620/670/720 mil).</summary>
    [Theory]
    [InlineData(632_800, 703_900, 630_000, 730_000)]
    [InlineData(420_000, 420_000, 420_000, 440_000)]
    [InlineData(1_000, 9_000, 1_000, 11_000)]
    public void EixoDoPatrimonioCobreOsValoresComPassoRedondo(double menor, double maior, double minimo, double maximo) =>
        ModuloPatrimonio.Eixo((decimal)menor, (decimal)maior).ShouldBe(((decimal)minimo, (decimal)maximo));

    /// <summary>Nota do gráfico de saldo em Finanças: só a palavra que identifica o lançamento.</summary>
    [Theory]
    [InlineData("Escola das crianças · mensal", "escola")]
    [InlineData("IPVA (2/3)", "IPVA")]
    [InlineData("Financiamento da moto 3/36", "financiamento")]
    [InlineData("  ", "")]
    public void NotaDoSaldoUsaAPrimeiraPalavra(string descricao, string esperado) => PaginaVisaoFinanceira.Palavra(descricao).ShouldBe(esperado);

    /// <summary>Frase do fluxo de caixa: o protótipo lê "Abril e junho fecharam negativos: houve despesas sem receita registrada.
    /// De janeiro a agosto não há salário lançado."</summary>
    [Fact]
    public void LeituraDoFluxoApontaMesesNegativosEOInicioSemReceita()
    {
        decimal[] despesas = [0, 0, 0, 1340, 0, 2850, 0, 0, 1084.30m, 3403.46m, 4893.56m, 3934.86m];
        var fluxo = despesas.Select((d, i) => new Assetly.Aplicacao.Financeiro.FluxoMes(new DateOnly(2026, i + 1, 1), i >= 8 ? 6500 : 0, d)).ToList();

        PaginaRelatoriosFinanceiros.LeituraFluxo(fluxo).ShouldBe("Abril e junho fecharam negativos: houve despesas sem receita registrada. De janeiro a agosto não há receita lançada.");
        PaginaRelatoriosFinanceiros.LeituraFluxo(fluxo.Select(f => f with { Receitas = 0, Despesas = 0 }).ToList()).ShouldBe("Nada lançado no período.");
    }
}
