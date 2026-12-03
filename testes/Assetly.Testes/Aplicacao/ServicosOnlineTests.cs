using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Cotacoes;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ServicosOnlineTests
{
    private static readonly DateTimeOffset Agora = new(2026, 3, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void LeRespostasDosServicos()
    {
        var cep = ConsultasOnline.LerCep("""{"cep":"01001-000","logradouro":"Praça da Sé","complemento":"lado ímpar","bairro":"Sé","localidade":"São Paulo","uf":"SP"}""");
        cep.ShouldBe(new EnderecoCep("01001-000", "Praça da Sé", "lado ímpar", "Sé", "São Paulo", "SP"));
        ConsultasOnline.LerCep("""{"erro": true}""").ShouldBeNull();

        var cnpj = ConsultasOnline.LerCnpj("""{"cnpj":"33000167000101","razao_social":"PETROLEO BRASILEIRO S A PETROBRAS","nome_fantasia":"PETROBRAS"}""");
        cnpj!.Nome.ShouldBe("Petrobras");
        cnpj.RazaoSocial.ShouldBe("Petroleo Brasileiro S A Petrobras");

        ConsultasOnline.LerOpcoesFipe("""[{"code":"2014-1","name":"2014 Gasolina"}]""").Single().ShouldBe(new OpcaoFipe("2014-1", "2014 Gasolina"));
        var preco = ConsultasOnline.LerPrecoFipe("""{"price":"R$ 52.345,00","brand":"Fiat","model":"Palio","modelYear":2014,"fuel":"Gasolina","codeFipe":"001004-9","referenceMonth":"março de 2026"}""");
        preco.ShouldBe(new PrecoFipe("001004-9", "Fiat", "Palio", 2014, "Gasolina", 52345m, "março de 2026"));

        var ptax = ConsultasOnline.LerPtax("EUR", """{"value":[{"cotacaoVenda":6.431,"dataHoraCotacao":"2026-03-13 10:11:11.2","tipoBoletim":"Abertura"},{"cotacaoVenda":6.4176,"dataHoraCotacao":"2026-03-13 13:09:11.8","tipoBoletim":"Fechamento"}]}""");
        ptax.ShouldBe(new CotacaoCambio("EUR", 6.4176m, new DateOnly(2026, 3, 13)));
        ConsultasOnline.LerPtax("XXX", """{"value":[]}""").ShouldBeNull();

        ConsultasOnline.LerFeriados("""[{"date":"2026-04-21","name":"Tiradentes","type":"national"}]""").Single().ShouldBe(new Feriado(new DateOnly(2026, 4, 21), "Tiradentes"));
    }

    [Fact]
    public async Task DesligadoNadaFicaDevidoELigadoSoNaHora()
    {
        var f = Novo();
        var notebook = Bem.Criar(new NomeBem("Notebook importado"), TipoBem.Eletronico, new DateOnly(2025, 1, 1), Dinheiro.De(1000m, "USD"));
        f.Bens.Salvar(notebook);
        var servicos = f.Servicos();

        servicos.Devidos(Agora).ShouldBeEmpty();
        servicos.DefinirAutomatico(ServicoOnline.Cambio, true);
        servicos.Devidos(Agora).ShouldBeEmpty(); // sem aceitar o aviso, nada
        servicos.AceitarAviso(ServicoOnline.Cambio);
        servicos.Devidos(Agora).ShouldBe([ServicoOnline.Cambio]);

        (await servicos.AtualizarCambioAsync(Agora, CancellationToken.None)).ShouldBe(1);
        f.Consultas.MoedasPedidas.ShouldBe(["USD"]);
        servicos.Devidos(Agora.AddHours(1)).ShouldBeEmpty();
        servicos.Devidos(Agora.AddHours(13)).ShouldBe([ServicoOnline.Cambio]);

        // O bem em dólar entra nos totais em reais.
        var resumo = new CalcularPatrimonio(f.Bens, new RepositorioDespesaSqlite(f.Fabrica), f.Cambio).Executar(new DateOnly(2026, 3, 16));
        resumo.EmOutraMoeda.ShouldBe(0);
        resumo.ValorCompra.ShouldBe(5000m);

        servicos.DefinirAutomatico(ServicoOnline.Feriados, true);
        servicos.AceitarAviso(ServicoOnline.Feriados);
        servicos.Devidos(Agora).ShouldContain(ServicoOnline.Feriados);
        await servicos.AtualizarFeriadosAsync(Agora, CancellationToken.None);
        f.Feriados.Listar().Select(x => x.Data.Year).Distinct().ShouldBe([2026, 2027]);
        servicos.Devidos(Agora).ShouldNotContain(ServicoOnline.Feriados);
    }

    [Fact]
    public async Task FipeViraValorAtualDoVeiculoECnpjNaoAceitaCpf()
    {
        var f = Novo();
        var carro = Bem.Criar(new NomeBem("Carro"), TipoBem.Veiculo, new DateOnly(2022, 1, 1), Dinheiro.De(80000m, "BRL"));
        f.Bens.Salvar(carro);
        var servicos = f.Servicos();

        var preco = await servicos.VincularFipeAsync(carro.Id, TipoVeiculoFipe.Carro, "001004-9", "2022-1", Agora, CancellationToken.None);

        preco.Valor.ShouldBe(52345m);
        var bem = f.Bens.BuscarPorId(carro.Id)!;
        bem.ValorInformado!.Valor.ShouldBe(52345m);
        bem.ValorInformadoEm.ShouldBe(new DateOnly(2026, 3, 16));
        f.Fipe.Listar().Single().MesReferencia.ShouldBe("março de 2026");
        servicos.DefinirAutomatico(ServicoOnline.Fipe, true);
        servicos.AceitarAviso(ServicoOnline.Fipe);
        servicos.Devidos(Agora.AddDays(31)).ShouldContain(ServicoOnline.Fipe);
        (await servicos.AtualizarFipeAsync(Agora.AddDays(31), CancellationToken.None)).ShouldBe(1);

        await Should.ThrowAsync<ArgumentException>(() => servicos.ConsultarCnpjAsync("529.982.247-25", CancellationToken.None));
        (await servicos.ConsultarCnpjAsync("33.000.167/0001-01", CancellationToken.None))!.Nome.ShouldBe("Petrobras");
        await Should.ThrowAsync<ArgumentException>(() => servicos.ConsultarCepAsync("123", CancellationToken.None));
    }

    [Fact]
    public void FeriadosObtidosTiramDiasUteis()
    {
        try
        {
            DiasUteis.Entre(new DateOnly(2026, 4, 20), new DateOnly(2026, 4, 22)).ShouldBe(2);
            DiasUteis.DefinirFeriados([new DateOnly(2026, 4, 21)]);
            DiasUteis.Entre(new DateOnly(2026, 4, 20), new DateOnly(2026, 4, 22)).ShouldBe(1);
            DiasUteis.DefinirFeriados([new DateOnly(2026, 7, 31)]);
            DiasUteis.UltimoDoMes(new DateOnly(2026, 7, 1)).ShouldBe(new DateOnly(2026, 7, 30));
        }
        finally
        {
            DiasUteis.DefinirFeriados([]);
        }
    }

    [Fact]
    public async Task FalhaFicaRegistradaEABuscaAutomaticaEsperaUmaHora()
    {
        var f = Novo();
        f.Bens.Salvar(Bem.Criar(new NomeBem("Notebook importado"), TipoBem.Eletronico, new DateOnly(2025, 1, 1), Dinheiro.De(1000m, "USD")));
        var servicos = f.Servicos();
        servicos.DefinirAutomatico(ServicoOnline.Cambio, true);
        servicos.AceitarAviso(ServicoOnline.Cambio);
        f.Consultas.SemInternet = true;

        await Should.ThrowAsync<HttpRequestException>(() => servicos.AtualizarCambioAsync(Agora, CancellationToken.None));

        var configuracao = servicos.Configuracao(ServicoOnline.Cambio);
        configuracao.ComFalha.ShouldBeTrue();
        configuracao.UltimaFalha.ShouldBe("sem conexão com o serviço");
        servicos.Devidos(Agora.AddMinutes(30)).ShouldBeEmpty(); // não insiste a cada ciclo
        servicos.Devidos(Agora.AddHours(1)).ShouldBe([ServicoOnline.Cambio]);

        f.Consultas.SemInternet = false;
        await servicos.AtualizarCambioAsync(Agora.AddHours(1), CancellationToken.None);
        servicos.Configuracao(ServicoOnline.Cambio).ComFalha.ShouldBeFalse();
    }

    [Fact]
    public void FipeDaBrasilApiEscolheOAnoEOCombustivel()
    {
        const string json = """
            [{"valor":"R$ 40.100,00","marca":"VW","modelo":"Gol 1.0","anoModelo":2015,"combustivel":"Álcool","codigoFipe":"005340-6","mesReferencia":"março de 2026","siglaCombustivel":"A"},
             {"valor":"R$ 41.200,00","marca":"VW","modelo":"Gol 1.0","anoModelo":2015,"combustivel":"Gasolina","codigoFipe":"005340-6","mesReferencia":"março de 2026","siglaCombustivel":"G"},
             {"valor":"R$ 45.000,00","marca":"VW","modelo":"Gol 1.0","anoModelo":2016,"combustivel":"Gasolina","codigoFipe":"005340-6","mesReferencia":"março de 2026","siglaCombustivel":"G"}]
            """;

        ConsultasOnline.LerPrecoFipeBrasilApi(json, "2015-1")!.Valor.ShouldBe(41200m);
        ConsultasOnline.LerPrecoFipeBrasilApi(json, "2015-2")!.Valor.ShouldBe(40100m);
        ConsultasOnline.LerPrecoFipeBrasilApi(json, "2014-1").ShouldBeNull();
    }

    private sealed class ConsultasFalsas : IConsultasOnline
    {
        public List<string> MoedasPedidas { get; } = [];

        public bool SemInternet { get; set; }

        public string Declaracao(ServicoOnline servico) => "teste";

        public Task<EnderecoCep?> CepAsync(string cep, CancellationToken cancelamento) => Task.FromResult<EnderecoCep?>(null);

        public Task<EmpresaCnpj?> CnpjAsync(string cnpj, CancellationToken cancelamento) =>
            Task.FromResult<EmpresaCnpj?>(new EmpresaCnpj(cnpj, "Petroleo Brasileiro", "Petrobras"));

        public Task<IReadOnlyList<OpcaoFipe>> MarcasFipeAsync(TipoVeiculoFipe tipo, CancellationToken cancelamento) => Task.FromResult<IReadOnlyList<OpcaoFipe>>([]);

        public Task<IReadOnlyList<OpcaoFipe>> ModelosFipeAsync(TipoVeiculoFipe tipo, string marca, CancellationToken cancelamento) => Task.FromResult<IReadOnlyList<OpcaoFipe>>([]);

        public Task<IReadOnlyList<OpcaoFipe>> AnosFipeAsync(TipoVeiculoFipe tipo, string marca, string modelo, CancellationToken cancelamento) =>
            Task.FromResult<IReadOnlyList<OpcaoFipe>>([]);

        public Task<IReadOnlyList<OpcaoFipe>> AnosPorCodigoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, CancellationToken cancelamento) =>
            Task.FromResult<IReadOnlyList<OpcaoFipe>>([]);

        public Task<PrecoFipe?> PrecoFipeAsync(TipoVeiculoFipe tipo, string codigoFipe, string ano, CancellationToken cancelamento) =>
            Task.FromResult<PrecoFipe?>(new PrecoFipe(codigoFipe, "Fiat", "Palio", 2022, "Gasolina", 52345m, "março de 2026"));

        public Task<PrecoFipe?> PrecoFipeModeloAsync(TipoVeiculoFipe tipo, string marca, string modelo, string ano, CancellationToken cancelamento) =>
            PrecoFipeAsync(tipo, "001004-9", ano, cancelamento);

        public Task<IReadOnlyList<CotacaoCambio>> CambioAsync(IReadOnlyCollection<string> moedas, DateOnly ate, CancellationToken cancelamento)
        {
            if (SemInternet)
            {
                throw new HttpRequestException("sem rede");
            }

            MoedasPedidas.AddRange(moedas);
            return Task.FromResult<IReadOnlyList<CotacaoCambio>>(moedas.Select(m => new CotacaoCambio(m, 5m, ate)).ToList());
        }

        public Task<IReadOnlyList<Feriado>> FeriadosAsync(int ano, CancellationToken cancelamento) =>
            Task.FromResult<IReadOnlyList<Feriado>>([new Feriado(new DateOnly(ano, 1, 1), "Confraternização"), new Feriado(new DateOnly(ano, 4, 21), "Tiradentes")]);
    }

    private static Ambiente Novo()
    {
        var banco = new BancoDadosAssetly(new FabricaConexaoSqlite(Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}", "assetly.sqlite3")));
        banco.Inicializar();
        return new Ambiente(banco.FabricaConexao);
    }

    private sealed record Ambiente(FabricaConexaoSqlite Fabrica)
    {
        public RepositorioBemSqlite Bens { get; } = new(Fabrica);
        public RepositorioCambioSqlite Cambio { get; } = new(Fabrica);
        public RepositorioFeriadosSqlite Feriados { get; } = new(Fabrica);
        public RepositorioFipeSqlite Fipe { get; } = new(Fabrica);
        public ConsultasFalsas Consultas { get; } = new();

        public ServicosOnline Servicos() => new(new RepositorioServicosOnlineSqlite(Fabrica), Consultas, Cambio, Feriados, Fipe, Bens,
            () => Bens.Listar().Select(b => b.PrecoCompra?.CodigoMoeda).OfType<string>());
    }
}
