using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Dados;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Apresentacao;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Imovel;
using Assetly.Dominio.Veiculo;
using Assetly.Infraestrutura.Seguranca;
using Assetly.Testes.Dominio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

/// <summary>Erros humanos achados no teste de QA: cada um deve ser recusado antes de gravar, ou corrigido sem perder dados.</summary>
public class CorrecoesQaTests
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Now);

    private static (ContextoAplicacao Contexto, string Pasta) Novo()
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}");
        return (ContextoAplicacao.Isolado(pasta, semearDadosFicticios: false), pasta);
    }

    private static ContaFinanceira Conta(ContextoAplicacao c) =>
        c.GerenciarContas().Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 0, Hoje.AddYears(-2), null));

    [Fact]
    public void EmprestimoComParcelaAbaixoDeUmCentavoNaoApagaAsParcelasNemFicaOrfao()
    {
        var (c, _) = Novo();
        var conta = Conta(c);
        var comando = new EmprestimoComando("Carro", TipoEmprestimo.Outro, null, SistemaAmortizacao.Price, 30000m, 1.5m, 48, Hoje.AddMonths(1), conta.Id);
        var criado = c.Emprestimos().Criar(comando);
        int Parcelas() => c.FonteFinanceira().Lancamentos.Listar().Count(l => l.Origem == OrigemLancamento.Emprestimo);

        Should.Throw<ArgumentException>(() => c.Emprestimos().Editar(criado.Id, comando with { ValorFinanciado = 1m, TaxaMensal = 0, Parcelas = 420 }));
        Parcelas().ShouldBe(48);
        c.Emprestimos().Situacao().Single().Emprestimo.ValorFinanciado.ShouldBe(30000m);

        Should.Throw<ArgumentException>(() => c.Emprestimos().Criar(comando with { ValorFinanciado = 1m, TaxaMensal = 0, Parcelas = 420 }));
        c.Emprestimos().Situacao().Count.ShouldBe(1);
    }

    [Fact]
    public void ImportacaoDaB3ComVendaSemACompraNaoGravaNada()
    {
        var (c, _) = Novo();
        var conta = Conta(c);
        var plano = c.ImportacaoB3().Planejar(
        [
            new OperacaoB3(Hoje.AddDays(-10), "QATS3", TipoOperacao.Compra, 10, 1000, "Corretora"),
            new OperacaoB3(Hoje.AddDays(-5), "QATS3", TipoOperacao.Venda, 30, 3500, "Corretora")
        ], 0);

        Should.Throw<InvalidOperationException>(() => c.ImportacaoB3().Executar(plano, conta.Id, null)).Message.ShouldContain("Nada foi importado");
        c.FonteFinanceira().Ativos.Listar().ShouldBeEmpty();
        c.FonteFinanceira().Operacoes.Listar().ShouldBeEmpty();
    }

    [Fact]
    public void CompraComVendaDepoisNaoPodeSerExcluida()
    {
        var (c, _) = Novo();
        var investimentos = c.Investimentos();
        var ativo = investimentos.CriarAtivo(new AtivoComando("Ação", "ABCD3", ClasseAtivo.Acao, "BRL", Conta(c).Id, null));
        var compra = investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Compra, Hoje.AddDays(-10), 10, 1000));
        var venda = investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Venda, Hoje.AddDays(-5), 10, 1200));

        Should.Throw<InvalidOperationException>(() => investimentos.ExcluirOperacao(compra.Id));
        investimentos.ExcluirOperacao(venda.Id);
        investimentos.ExcluirOperacao(compra.Id);
        c.FonteFinanceira().Operacoes.Listar().ShouldBeEmpty();
    }

    [Fact]
    public void LancamentoPagoNoFuturoERecusadoComoNaDespesa()
    {
        var (c, _) = Novo();
        Should.Throw<ArgumentException>(() => c.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Despesa, Conta(c).Id, null, 50m, Hoje,
            Hoje.AddDays(3), "Mercado", null)));
        c.FonteFinanceira().Lancamentos.Listar().ShouldBeEmpty();
    }

    [Fact]
    public void ExtratoCsvDoInterComLinhaAntesDoCabecalhoSinalNoFimEDescartadas()
    {
        const string Csv = "Extrato Inter\nData de emissão: 05/11/2026\nData Lançamento;Histórico;Descrição;Valor;Saldo\n" +
                           "05/11/2026;Pix enviado;Fulano;-80,00;100,00\n06/11/2026;Compra;Mercado;80,00-;20,00\n" +
                           "2026/11/07;Pix recebido;Ciclano;50,00;70,00\n31/02/2026;Erro;Linha ruim;10,00;80,00\n";
        var descartadas = new List<string>();

        var linhas = LeitorExtrato.LerCsv(Csv, descartadas);

        linhas.Count.ShouldBe(3);
        linhas[0].Descricao.ShouldBe("Pix enviado");
        linhas.Select(l => l.Valor).ShouldBe([-80m, -80m, 50m]);
        linhas[2].Data.ShouldBe(new DateOnly(2026, 11, 7));
        descartadas.Single().ShouldContain("31/02/2026");
    }

    [Fact]
    public void OfxComValorNoFormatoBrasileiro()
    {
        LeitorExtrato.LerOfx("<OFX><BANKTRANLIST><STMTTRN><DTPOSTED>20261105</DTPOSTED><TRNAMT>-1.234,56</TRNAMT><FITID>A</FITID><MEMO>Aluguel</MEMO>" +
                             "</STMTTRN></BANKTRANLIST></OFX>").Single().Valor.ShouldBe(-1234.56m);
    }

    [Fact]
    public void CarneLeaoContaAluguelDeImovelSemContrato()
    {
        var (c, _) = Novo();
        var sala = c.CadastrarBem().Executar(new CadastrarBemComando("Sala", TipoBem.Imovel, null, null, null, null));
        c.CadastrarImovel().Executar(new CadastrarImovelComando(sala.Id, null, null, null, null, new DadosImovel(TipoImovel.SalaComercial,
            SituacaoImovel.AlugadoParaTerceiros, "Rua A", "10", null, null, "Curitiba", "PR", null, null, null, null, null, null, null, null, null, null, null,
            "João", Dinheiro.De(6000m, "BRL"), null)));
        c.Lancamentos().Registrar(new LancamentoComando(TipoLancamento.Receita, Conta(c).Id, null, 6000m, new DateOnly(2026, 6, 5), new DateOnly(2026, 6, 5),
            "Aluguel junho", CategoriasPadrao.Id(CategoriasPadrao.AluguelRecebido), Bem: sala.Id));
        var aluguel = c.AluguelImovel();

        aluguel.CarneLeao(2026, c.LivroCaixa().Movimentos()).Single(m => m.Mes.Month == 6).Recebido.ShouldBe(6000m);

        aluguel.SalvarContrato(new ContratoAluguel(sala.Id, new DateOnly(2025, 1, 1), IndiceReajuste.Nenhum, null, InquilinoPessoaJuridica: true));
        aluguel.CarneLeao(2026, c.LivroCaixa().Movimentos()).Sum(m => m.Recebido).ShouldBe(0);
        AluguelImovel.CarneLeaoParaTexto(2023, aluguel.CarneLeao(2023, c.LivroCaixa().Movimentos())).ShouldContain("não está no Assetly");
    }

    [Fact]
    public void ContratoDeAluguelComDatasImpossiveisERecusado()
    {
        var (c, _) = Novo();
        var sala = c.CadastrarBem().Executar(new CadastrarBemComando("Sala", TipoBem.Imovel, null, null, null, null));
        c.CadastrarImovel().Executar(new CadastrarImovelComando(sala.Id, null, null, null, null, new DadosImovel(TipoImovel.SalaComercial,
            SituacaoImovel.AlugadoParaTerceiros, "Rua A", "10", null, null, "Curitiba", "PR", null, null, null, null, null, null, null, null, null, null, null,
            "João", Dinheiro.De(2500m, "BRL"), null)));
        var aluguel = c.AluguelImovel();

        Should.Throw<ArgumentException>(() => aluguel.SalvarContrato(new ContratoAluguel(sala.Id, Hoje.AddYears(2), IndiceReajuste.Igpm, null, false)));
        Should.Throw<ArgumentException>(() => aluguel.SalvarContrato(new ContratoAluguel(sala.Id, new DateOnly(2020, 3, 1), IndiceReajuste.Igpm,
            new DateOnly(2019, 3, 1), false)));

        var contrato = new ContratoAluguel(sala.Id, new DateOnly(2020, 3, 1), IndiceReajuste.Igpm, null, false);
        AluguelImovel.UltimoAniversario(contrato, new DateOnly(2026, 12, 11)).ShouldBe(new DateOnly(2026, 3, 1));
        AluguelImovel.UltimoAniversario(contrato, new DateOnly(2026, 2, 28)).ShouldBe(new DateOnly(2025, 3, 1));
        AluguelImovel.UltimoAniversario(contrato with { Inicio = new DateOnly(2026, 6, 1) }, new DateOnly(2026, 12, 11)).ShouldBeNull();
    }

    [Fact]
    public void DespesaParceladaDivideOTotalComoNosLancamentos()
    {
        var (c, _) = Novo();
        var carro = c.CadastrarBem().Executar(new CadastrarBemComando("Carro", TipoBem.Veiculo, null, null, null, null));

        c.RegistrarDespesa().Executar(new RegistrarDespesaComando(carro.Id, TipoDespesa.Ipva, "IPVA", Hoje.AddDays(10), 100m, "BRL", 3))
            .Select(d => d.Valor.Valor).ShouldBe([33.34m, 33.33m, 33.33m]);
        c.RegistrarDespesa().Executar(new RegistrarDespesaComando(carro.Id, TipoDespesa.Ipva, "IPVA", Hoje.AddDays(10), 100m, "BRL", 3, ValorEhDaParcela: true))
            .Select(d => d.Valor.Valor).ShouldBe([100m, 100m, 100m]);
    }

    [Fact]
    public void HodometroComZeroAMaisAvisaECorrigirDevolveAQuilometragem()
    {
        var (c, _) = Novo();
        var carro = c.CadastrarBem().Executar(new CadastrarBemComando("Carro", TipoBem.Veiculo, null, null, null, null));
        c.CadastrarVeiculo().Executar(new CadastrarVeiculoComando(carro.Id, null, null, null, null, VeiculoImovelTests.Ficha(km: 41000)));
        var registrar = c.RegistrarAbastecimento();
        registrar.Executar(new RegistrarAbastecimentoComando(carro.Id, Hoje.AddDays(-20), 41200, 40m, 240m, "BRL", TipoCombustivel.Gasolina, true, null));
        var anteriores = c.RepositorioAbastecimento.ListarPorBem(carro.Id);

        RegistrarAbastecimento.AvisoHodometro(anteriores, Hoje, 41600, null, 41200).ShouldBeNull();
        RegistrarAbastecimento.AvisoHodometro(anteriores, Hoje, 412000, null, 41200).ShouldNotBeNull();
        RegistrarAbastecimento.AvisoHodometro(anteriores, Hoje, 4120, null, 41200).ShouldNotBeNull();
        RegistrarAbastecimento.AvisoHodometro([], Hoje, 412000, null, 41000).ShouldNotBeNull();

        var errado = registrar.Executar(new RegistrarAbastecimentoComando(carro.Id, Hoje, 412000, 40m, 240m, "BRL", TipoCombustivel.Gasolina, true, null));
        c.RepositorioVeiculo.BuscarPorBem(carro.Id)!.Quilometragem.ShouldBe(412000);
        c.EditarAbastecimento().Executar(new EditarAbastecimentoComando(errado.Id, Hoje, 41600, 40m, 240m, "BRL", TipoCombustivel.Gasolina, true, null));
        c.RepositorioVeiculo.BuscarPorBem(carro.Id)!.Quilometragem.ShouldBe(41600);
    }

    [Fact]
    public void MetaNaoPerdeOGuardadoEContaNaoServeADuasMetas()
    {
        var (c, _) = Novo();
        var poupanca = c.GerenciarContas().Criar(new ContaComando("Poupança", TipoConta.Poupanca, null, "BRL", 9000m, Hoje.AddYears(-1), null));
        var planejamento = c.PlanejamentoFinanceiro();
        var viagem = planejamento.SalvarMeta(null, "Viagem", 10000m, null, null, 2500m);

        planejamento.SalvarMeta(viagem.Id, "Viagem", 10000m, null, poupanca.Id, 2500m);
        planejamento.SalvarMeta(viagem.Id, "Viagem", 10000m, null, null, 2500m).Guardado.ShouldBe(2500m);

        planejamento.SalvarMeta(null, "Reserva", 20000m, null, poupanca.Id, 0);
        Should.Throw<InvalidOperationException>(() => planejamento.SalvarMeta(null, "Carro novo", 50000m, null, poupanca.Id, 0));
        Should.Throw<InvalidOperationException>(() => planejamento.SalvarMeta(viagem.Id, "Viagem", 10000m, null, poupanca.Id, 2500m));
    }

    [Theory]
    [InlineData("{\"bens\": 5}")]
    [InlineData("{\"bens\": [], \"garantias\": 5}")]
    public void ImportacaoDeJsonComColecaoQueNaoELista(string json)
    {
        var (c, _) = Novo();
        Should.Throw<ArgumentException>(() => c.ImportarDados().Executar(json));
    }

    [Fact]
    public void EsperaDoPinCresceEValeEntreAberturas()
    {
        var arquivo = Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}", "bloqueio.json");
        var bloqueio = new BloqueioPin(arquivo);
        bloqueio.Definir("1234", "1234");
        var agora = DateTimeOffset.Now;

        bloqueio.RegistrarFalha(agora);
        bloqueio.RegistrarFalha(agora);
        bloqueio.Espera(agora).ShouldBe(TimeSpan.Zero);
        bloqueio.RegistrarFalha(agora);
        new BloqueioPin(arquivo).Espera(agora).ShouldBe(TimeSpan.FromSeconds(5));
        bloqueio.RegistrarFalha(agora);
        bloqueio.Espera(agora).ShouldBe(TimeSpan.FromSeconds(10));
        bloqueio.Conferir("1234").ShouldBeTrue();

        bloqueio.ZerarFalhas();
        bloqueio.Espera(agora).ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void RestaurarUmaPastaQueNaoEBackupNaoGeraCopiaDeSeguranca()
    {
        var (c, pasta) = Novo();
        var errada = Directory.CreateDirectory(Path.Combine(pasta, "fotos")).FullName;
        File.WriteAllText(Path.Combine(errada, "foto.txt"), "não é backup");
        var seguranca = Path.Combine(pasta, "seguranca");
        int Copias() => Directory.Exists(seguranca) ? Directory.EnumerateFileSystemEntries(seguranca, "Assetly-Backup-*").Count() : 0;
        var antes = Copias();

        Should.Throw<Exception>(() => c.RestaurarBackup().Executar(errada));
        Copias().ShouldBe(antes);
    }
}
