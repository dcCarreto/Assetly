using Assetly.Apresentacao.Visao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Imovel;
using Assetly.Dominio.Veiculo;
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

    /// <summary>Prazos da ficha do veículo: contas em aberto e datas da ficha por data; a conta de licenciamento em aberto já é o prazo.</summary>
    [Fact]
    public void PrazosDoVeiculoJuntamContasEDatasSemRepetirOLicenciamento()
    {
        var carro = BemId.Novo();
        var veiculo = Veiculo.Criar(carro, new DadosVeiculo("BRA2E19", "VW", "Gol", 2020, 2021, null, null, null, TipoCombustivel.Flex, 41200,
            null, new DateOnly(2027, 2, 1), new DateOnly(2026, 12, 23), null, null, new DateOnly(2027, 6, 23)));
        var ipva = Despesa.Registrar(carro, TipoDespesa.Ipva, "IPVA (2/3)", new DateOnly(2026, 11, 25), Dinheiro.De(980m, "BRL"));
        var paga = Despesa.Registrar(carro, TipoDespesa.Multa, "Multa paga", new DateOnly(2026, 11, 1), Dinheiro.De(50m, "BRL"));
        paga.Pagar(new DateOnly(2026, 11, 2));

        var prazos = PaginaVeiculos.Prazos(veiculo, [ipva, paga]);
        prazos.Select(p => p.Titulo).ShouldBe(["IPVA (2/3)", "Licenciamento anual", "Revisão", "Seguro"]);
        prazos[0].Valor.ShouldBe(980m);
        prazos[0].Despesa.ShouldBe(ipva);

        var licenciamento = Despesa.Registrar(carro, TipoDespesa.Licenciamento, "Licenciamento 2026", new DateOnly(2026, 12, 20), Dinheiro.De(160.22m, "BRL"));
        PaginaVeiculos.Prazos(veiculo, [licenciamento]).Select(p => p.Titulo).ShouldBe(["Licenciamento 2026", "Revisão", "Seguro"]);
    }

    [Fact]
    public void PrazosDoImovelJuntamContasSeguroEContratoSoQuandoAlugado()
    {
        var casa = BemId.Novo();
        DadosImovel Dados(SituacaoImovel situacao) => new(TipoImovel.Apartamento, situacao, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null, null, null, new DateOnly(2027, 3, 1), "Inquilino", Dinheiro.De(2500m, "BRL"), new DateOnly(2027, 1, 31));
        var condominio = Despesa.Registrar(casa, TipoDespesa.Condominio, "Condomínio de dezembro", new DateOnly(2026, 12, 10), Dinheiro.De(780m, "BRL"));

        PaginaImoveis.Prazos(Imovel.Criar(casa, Dados(SituacaoImovel.AlugadoParaTerceiros)), [condominio]).Select(p => p.Titulo)
            .ShouldBe(["Condomínio de dezembro", "Fim do contrato de aluguel", "Seguro do imóvel"]);
        PaginaImoveis.Prazos(Imovel.Criar(casa, Dados(SituacaoImovel.MoradiaPropria)), []).Select(p => p.Titulo).ShouldBe(["Seguro do imóvel"]);

        var seguro = Despesa.Registrar(casa, TipoDespesa.SeguroImovel, "Seguro residencial", new DateOnly(2027, 2, 20), Dinheiro.De(600m, "BRL"));
        PaginaImoveis.Prazos(Imovel.Criar(casa, Dados(SituacaoImovel.MoradiaPropria)), [seguro]).Single().Valor.ShouldBe(600m);
    }
}
