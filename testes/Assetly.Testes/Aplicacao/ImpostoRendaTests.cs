using Assetly.Aplicacao.Financeiro;
using Assetly.Dominio.Financeiro;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ImpostoRendaTests
{
    private static readonly Ativo Acao = Ativo.Criar("Petrobras", "PETR4", ClasseAtivo.Acao, "BRL", null, null);
    private static readonly Ativo Etf = Ativo.Criar("IVVB11", "IVVB11", ClasseAtivo.Etf, "BRL", null, null);
    private static readonly Ativo Fii = Ativo.Criar("HGLG11", "HGLG11", ClasseAtivo.Fii, "BRL", null, null);
    private static readonly Ativo Btc = Ativo.Criar("Bitcoin", "BTC", ClasseAtivo.Cripto, "BRL", null, null);

    private static VendaApurada Venda(Ativo ativo, int mes, decimal valor, decimal ganho, bool dayTrade = false, decimal irRetido = 0, int ano = 2026) =>
        new(OperacaoInvestimento.Criar(ativo.Id, TipoOperacao.Venda, new DateOnly(ano, mes, 10), 1, valor, impostoRetido: irRetido, dayTrade: dayTrade),
            ativo, valor - ganho, valor);

    private static ApuracaoGrupo Grupo(ApuracaoMes mes, GrupoIr grupo) => mes.Grupos.Single(g => g.Grupo == grupo);

    [Fact]
    public void AcoesAteVinteMilNoMesSaoIsentasEAcimaPagamQuinzePorCento()
    {
        var meses = ImpostoRenda.Apurar([Venda(Acao, 1, 15_000m, 3_000m), Venda(Acao, 2, 25_000m, 2_000m)], 2026);

        meses.Count.ShouldBe(12);
        meses[0].GanhoIsentoAcoes.ShouldBe(3_000m);
        meses[0].Darf6015.ShouldBe(0);
        meses[1].GanhoIsentoAcoes.ShouldBe(0);
        Grupo(meses[1], GrupoIr.Comum).Imposto.ShouldBe(300m);
        meses[1].Darf6015.ShouldBe(300m);
        meses[1].Vencimento.ShouldBe(new DateOnly(2026, 3, 31));
    }

    [Fact]
    public void PrejuizoCompensaGanhoDoMesmoGrupoInclusiveDeMesIsento()
    {
        var meses = ImpostoRenda.Apurar(
        [
            Venda(Acao, 1, 10_000m, -1_000m), // isento por valor, mas a perda fica para compensar
            Venda(Fii, 1, 5_000m, -500m),
            Venda(Acao, 3, 30_000m, 3_000m),
            Venda(Fii, 3, 5_000m, 300m)
        ], 2026);

        Grupo(meses[0], GrupoIr.Comum).PrejuizoAcumulado.ShouldBe(1_000m);
        var marco = meses[2];
        Grupo(marco, GrupoIr.Comum).PrejuizoCompensado.ShouldBe(1_000m);
        Grupo(marco, GrupoIr.Comum).Imposto.ShouldBe(300m); // (3.000 − 1.000) × 15%
        Grupo(marco, GrupoIr.Fii).Base.ShouldBe(0); // 300 de ganho compensa parte dos 500 de prejuízo
        Grupo(marco, GrupoIr.Fii).PrejuizoAcumulado.ShouldBe(200m);
    }

    [Fact]
    public void EtfNaoTemIsencaoEDayTradePagaVintePorCentoComIrRetidoAbatido()
    {
        var meses = ImpostoRenda.Apurar([Venda(Etf, 4, 5_000m, 1_000m), Venda(Acao, 4, 8_000m, 500m, dayTrade: true, irRetido: 5m)], 2026);

        var abril = meses[3];
        Grupo(abril, GrupoIr.Comum).Imposto.ShouldBe(150m);
        Grupo(abril, GrupoIr.DayTrade).Imposto.ShouldBe(100m);
        abril.IrRetido.ShouldBe(5m);
        abril.Darf6015.ShouldBe(245m);
    }

    [Fact]
    public void DarfAbaixoDeDezReaisFicaParaOMesSeguinte()
    {
        var meses = ImpostoRenda.Apurar([Venda(Etf, 5, 1_000m, 40m), Venda(Etf, 6, 1_000m, 40m)], 2026);

        meses[4].Darf6015.ShouldBe(0);
        meses[4].AcumuladoParaProximo.ShouldBe(6m);
        meses[5].Darf6015.ShouldBe(12m);
    }

    [Fact]
    public void CriptoIsentaAteTrintaECincoMilEDarfSeparado()
    {
        var meses = ImpostoRenda.Apurar([Venda(Btc, 7, 30_000m, 5_000m), Venda(Btc, 8, 50_000m, 10_000m)], 2026);

        meses[6].GanhoIsentoCripto.ShouldBe(5_000m);
        meses[6].Darf4600.ShouldBe(0);
        meses[7].Darf4600.ShouldBe(1_500m);
        meses[7].Darf6015.ShouldBe(0);
    }

    [Fact]
    public void PrejuizoDoAnoAnteriorContinuaValendo()
    {
        var meses = ImpostoRenda.Apurar([Venda(Acao, 11, 30_000m, -2_000m, ano: 2025), Venda(Acao, 2, 30_000m, 3_000m)], 2026);

        Grupo(meses[1], GrupoIr.Comum).PrejuizoCompensado.ShouldBe(2_000m);
        meses[1].Darf6015.ShouldBe(150m);
    }

    [Fact]
    public void ResumoAnualComBensRendimentosEContas()
    {
        var corretora = ContaFinanceira.Criar("Conta", TipoConta.ContaCorrente, "Banco", "BRL", 1_000m, new DateOnly(2025, 1, 1));
        var acao = Ativo.Criar("Itaú", "ITUB4", ClasseAtivo.Acao, "BRL", null, null);
        var lci = Ativo.Criar("LCI Banco", null, ClasseAtivo.RendaFixa, "BRL", null, null);
        lci.DefinirRendaFixa(Indexador.Cdi, 95, null, isentoIr: true);
        var cdb = Ativo.Criar("CDB Banco", null, ClasseAtivo.RendaFixa, "BRL", null, null);
        var operacoes = new[]
        {
            OperacaoInvestimento.Criar(acao.Id, TipoOperacao.Compra, new DateOnly(2025, 6, 1), 100, 3_000m),
            OperacaoInvestimento.Criar(acao.Id, TipoOperacao.Compra, new DateOnly(2026, 2, 1), 100, 3_400m),
            OperacaoInvestimento.Criar(acao.Id, TipoOperacao.Dividendo, new DateOnly(2026, 5, 1), 0, 120m),
            OperacaoInvestimento.Criar(acao.Id, TipoOperacao.Jcp, new DateOnly(2026, 6, 1), 0, 100m, impostoRetido: 15m),
            OperacaoInvestimento.Criar(lci.Id, TipoOperacao.Compra, new DateOnly(2026, 1, 1), 1, 10_000m),
            OperacaoInvestimento.Criar(lci.Id, TipoOperacao.Venda, new DateOnly(2026, 12, 1), 1, 10_800m),
            OperacaoInvestimento.Criar(cdb.Id, TipoOperacao.Compra, new DateOnly(2026, 1, 1), 1, 5_000m),
            OperacaoInvestimento.Criar(cdb.Id, TipoOperacao.Venda, new DateOnly(2026, 12, 1), 1, 5_500m, impostoRetido: 87.5m)
        };

        var resumo = ImpostoRenda.Resumir(2026, [acao, lci, cdb], operacoes, [corretora], [], _ => []);

        var bem = resumo.Bens.Single(b => b.Discriminacao.StartsWith("Itaú", StringComparison.Ordinal));
        bem.Codigo.ShouldBe("03-01");
        (bem.SituacaoAnterior, bem.SituacaoAtual).ShouldBe((3_000m, 6_400m));
        resumo.Bens.Single(b => b.Codigo == "06-01").SituacaoAtual.ShouldBe(1_000m);
        resumo.Bens.ShouldNotContain(b => b.Discriminacao.StartsWith("LCI", StringComparison.Ordinal)); // resgatada antes de 31/12
        resumo.Dividendos.ShouldBe(120m);
        resumo.Jcp.ShouldBe(85m);
        resumo.RendaFixaIsenta.ShouldBe(800m);
        resumo.RendaFixaTributada.ShouldBe(412.5m);
        resumo.IrRetidoRendaFixa.ShouldBe(87.5m);
        resumo.ParaTexto().ShouldContain("[03-01] Itaú");
    }
}
