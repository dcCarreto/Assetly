using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Aplicacao.Servico;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Cotacoes;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class InvestimentosTests
{
    private static readonly DateOnly Hoje = new(2026, 3, 15);

    [Fact]
    public void PrecoMedioResultadoDaVendaEProventos()
    {
        var f = Novo();
        var corretora = f.Corretora();
        var petr = f.Investimentos.CriarAtivo(new AtivoComando("Petrobras PN", "petr4", ClasseAtivo.Acao, "BRL", corretora.Id, null));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Compra, new DateOnly(2026, 1, 5), 100, 3000m, Custos: 10m));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Compra, new DateOnly(2026, 2, 5), 100, 4000m));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Venda, new DateOnly(2026, 3, 1), 50, 2000m, Custos: 5m));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(petr.Id, TipoOperacao.Jcp, new DateOnly(2026, 3, 10), 0, 100m, ImpostoRetido: 15m));
        f.Investimentos.InformarCotacao(petr.Id, 42m, DateTimeOffset.Now);

        var posicao = f.Investimentos.Carteira(Hoje).Single();

        posicao.Ativo.Codigo.ShouldBe("PETR4");
        posicao.Quantidade.ShouldBe(150);
        posicao.PrecoMedio.ShouldBe(35.05m); // (3010 + 4000) / 200
        posicao.Investido.ShouldBe(5257.50m);
        posicao.Vendas.Single().Ganho.ShouldBe(1995m - 1752.50m);
        posicao.Proventos.ShouldBe(85m);
        posicao.ValorAtual.ShouldBe(6300m);
        posicao.OrigemValor.ShouldBe("cotação informada");

        // No livro-caixa: compras e venda são transferências da corretora (não despesa/receita); JCP líquido é receita.
        var saldo = LivroCaixa.Saldo(corretora, f.Livro.Movimentos(), Hoje);
        saldo.ShouldBe(10000m - 3010m - 4000m + 1995m + 85m);
        f.Livro.Movimentos().Where(m => m.Origem == OrigemMovimento.Investimento).Count(m => m.Tipo == TipoLancamento.Despesa).ShouldBe(0);
        f.Livro.Movimentos().Single(m => m.Tipo == TipoLancamento.Receita).Categoria.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.Dividendos));
    }

    [Fact]
    public void PesoDeCadaAtivoEComposicaoPorClasse()
    {
        var f = Novo();
        var cdb = f.Investimentos.CriarAtivo(new AtivoComando("CDB 110% CDI", "", ClasseAtivo.RendaFixa, "BRL", null, null));
        var lci = f.Investimentos.CriarAtivo(new AtivoComando("LCI", "", ClasseAtivo.RendaFixa, "BRL", null, null));
        var petr = f.Investimentos.CriarAtivo(new AtivoComando("Petrobras PN", "PETR4", ClasseAtivo.Acao, "BRL", null, null));
        var hglg = f.Investimentos.CriarAtivo(new AtivoComando("CSHG Logística", "HGLG11", ClasseAtivo.Fii, "BRL", null, null));
        var ivv = f.Investimentos.CriarAtivo(new AtivoComando("iShares S&P 500", "IVV", ClasseAtivo.Etf, "USD", null, null));
        var vendido = f.Investimentos.CriarAtivo(new AtivoComando("Vale ON", "VALE3", ClasseAtivo.Acao, "BRL", null, null));
        foreach (var (ativo, valor) in new[] { (cdb, 10000m), (lci, 5000m), (petr, 4818m), (hglg, 1584m), (ivv, 900m), (vendido, 700m) })
        {
            f.Investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Compra, new DateOnly(2026, 1, 5), 1, valor));
            f.Investimentos.InformarCotacao(ativo.Id, valor, DateTimeOffset.Now);
        }

        f.Investimentos.RegistrarOperacao(new OperacaoComando(vendido.Id, TipoOperacao.Venda, new DateOnly(2026, 2, 5), 1, 750m));
        var carteira = f.Investimentos.Carteira(Hoje);

        // Só o que está aberto e em reais: 21.402, como no protótipo (47%, 23%, 23%, 7%); o ETF em dólar e a venda ficam fora.
        var pesos = Carteira.Pesos(carteira, "BRL");
        pesos.Count.ShouldBe(4);
        Math.Round(pesos[cdb.Id], 2).ShouldBe(0.47m);
        Math.Round(pesos[lci.Id], 2).ShouldBe(0.23m);
        Math.Round(pesos[petr.Id], 2).ShouldBe(0.23m);
        Math.Round(pesos[hglg.Id], 2).ShouldBe(0.07m);
        pesos.Values.Sum().ShouldBe(1m, 0.0000001m);

        var composicao = Carteira.Composicao(carteira, "BRL");
        composicao.Select(c => c.Classe).ShouldBe([ClasseAtivo.RendaFixa, ClasseAtivo.Acao, ClasseAtivo.Fii]);
        composicao[0].Valor.ShouldBe(15000m);
        Math.Round(composicao[0].Peso, 2).ShouldBe(0.70m);
        Carteira.Composicao([], "BRL").ShouldBeEmpty();
    }

    [Fact]
    public void VendaNaoPodeDeixarQuantidadeNegativaNemExcluirAtivoComOperacoes()
    {
        var f = Novo();
        var ativo = f.Investimentos.CriarAtivo(new AtivoComando("HGLG11", "HGLG11", ClasseAtivo.Fii, "BRL", null, null));
        var compra = f.Investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Compra, new DateOnly(2026, 2, 1), 10, 1600m));

        Should.Throw<InvalidOperationException>(() =>
            f.Investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Venda, new DateOnly(2026, 1, 15), 5, 800m)));
        var venda = f.Investimentos.RegistrarOperacao(new OperacaoComando(ativo.Id, TipoOperacao.Venda, new DateOnly(2026, 3, 1), 10, 1700m));
        Should.Throw<InvalidOperationException>(() =>
            f.Investimentos.EditarOperacao(compra.Id, new OperacaoComando(ativo.Id, TipoOperacao.Compra, new DateOnly(2026, 2, 1), 5, 800m)));
        Should.Throw<InvalidOperationException>(() => f.Investimentos.ExcluirAtivo(ativo.Id));

        var posicao = f.Investimentos.Carteira(Hoje).Single();
        posicao.Encerrada.ShouldBeTrue();
        posicao.ResultadoRealizado.ShouldBe(100m);
        venda.EfeitoNaConta.ShouldBe(1700m);
    }

    [Fact]
    public void RendaFixaPeloCdiEPrefixado()
    {
        // CDI de 0,05% ao dia em 4 dias úteis, aplicação a 100% e a 110%.
        var serie = new[] { 2, 3, 4, 5 }.Select(d => new ValorIndice(new DateOnly(2026, 3, d), 0.05m)).ToList();
        Carteira.Fator(Indexador.Cdi, 100, serie, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 5)).ShouldBe(1.0005m * 1.0005m * 1.0005m * 1.0005m);
        Carteira.Fator(Indexador.Cdi, 110, serie, new DateOnly(2026, 3, 3), new DateOnly(2026, 3, 5)).ShouldBe(1.00055m * 1.00055m);

        // 252 dias úteis a 10% a.a. = 10%.
        var inicio = new DateOnly(2026, 1, 1);
        var fim = inicio;
        for (var uteis = 0; uteis < 252;)
        {
            fim = fim.AddDays(1);
            uteis += fim.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 1;
        }

        Math.Round(Carteira.Fator(Indexador.Prefixado, 10, [], inicio, fim), 6).ShouldBe(1.1m);

        var f = Novo();
        var cdb = f.Investimentos.CriarAtivo(new AtivoComando("CDB Banco X", null, ClasseAtivo.RendaFixa, "BRL", null, null, Indexador.Cdi, 100));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(cdb.Id, TipoOperacao.Compra, new DateOnly(2026, 3, 1), 1, 10000m));
        f.Investimentos.Carteira(new DateOnly(2026, 3, 5)).Single().OrigemValor.ShouldBe("custo"); // sem índices ainda
        f.Indices.Salvar(SerieIndice.Cdi, serie);
        var posicao = f.Investimentos.Carteira(new DateOnly(2026, 3, 5)).Single();
        posicao.OrigemValor.ShouldBe("calculado pelo CDI");
        posicao.ValorAtual.ShouldBe(Math.Round(10000m * 1.0005m * 1.0005m * 1.0005m * 1.0005m, 2));
        Should.Throw<ArgumentException>(() => f.Investimentos.CriarAtivo(new AtivoComando("LCI", null, ClasseAtivo.RendaFixa, "BRL", null, null, Indexador.Cdi, 0)));
    }

    [Theory]
    [InlineData(ClasseAtivo.Acao, "BRL", "PETR4", "PETR4.SA")]
    [InlineData(ClasseAtivo.Fii, "BRL", "HGLG11", "HGLG11.SA")]
    [InlineData(ClasseAtivo.Acao, "USD", "AAPL", "AAPL")]
    [InlineData(ClasseAtivo.Cripto, "BRL", "BTC", "BTC-USD")]
    [InlineData(ClasseAtivo.Cripto, "BRL", "ETH-USD", "ETH-USD")]
    [InlineData(ClasseAtivo.RendaFixa, "BRL", "", null)]
    [InlineData(ClasseAtivo.Fundo, "BRL", "XPTO", null)]
    public void CodigoParaCotacaoOnline(ClasseAtivo classe, string moeda, string codigo, string? esperado) =>
        ObterCotacoes.CodigoOnline(Ativo.Criar("x", codigo, classe, moeda, null, null)).ShouldBe(esperado);

    [Fact]
    public void LeRespostasDoYahooEDoBancoCentral()
    {
        var yahoo = ServicoCotacoesOnline.LerYahoo("PETR4.SA",
            """{"chart":{"result":[{"meta":{"currency":"BRL","symbol":"PETR4.SA","regularMarketPrice":38.27,"regularMarketTime":1764691200}}],"error":null}}""");
        yahoo.ShouldNotBeNull();
        yahoo.Preco.ShouldBe(38.27m);
        yahoo.Moeda.ShouldBe("BRL");
        ServicoCotacoesOnline.LerYahoo("XXXX.SA", """{"chart":{"result":null,"error":{"code":"Not Found"}}}""").ShouldBeNull();

        var sgs = ServicoCotacoesOnline.LerSgs("""[{"data":"02/01/2026","valor":"0.055131"},{"data":"05/01/2026","valor":"0.055131"},{"data":"x","valor":"1"}]""");
        sgs.Count.ShouldBe(2);
        sgs[0].ShouldBe(new ValorIndice(new DateOnly(2026, 1, 2), 0.055131m));
    }

    [Fact]
    public async Task ObterCotacoesAtualizaPrecosIndicesEDataSemRedeReal()
    {
        var f = Novo();
        var petr = f.Investimentos.CriarAtivo(new AtivoComando("Petrobras", "PETR4", ClasseAtivo.Acao, "BRL", null, null));
        var ruim = f.Investimentos.CriarAtivo(new AtivoComando("Inexistente", "ZZZZ3", ClasseAtivo.Acao, "BRL", null, null));
        var cdb = f.Investimentos.CriarAtivo(new AtivoComando("CDB", null, ClasseAtivo.RendaFixa, "BRL", null, null, Indexador.Cdi, 100));
        var btc = f.Investimentos.CriarAtivo(new AtivoComando("Bitcoin", "BTC", ClasseAtivo.Cripto, "BRL", null, null));
        f.Investimentos.RegistrarOperacao(new OperacaoComando(cdb.Id, TipoOperacao.Compra, new DateOnly(2026, 3, 1), 1, 1000m));
        var servico = new ServicoFalso();
        var obter = new ObterCotacoes(f.Fonte, f.Indices, servico);
        f.Fonte.Configuracao.Obter().CotacoesAutomaticas.ShouldBeFalse();
        obter.Devida(DateTimeOffset.Now).ShouldBeFalse(); // desligado por padrão

        var resultado = await obter.ExecutarAsync(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero), CancellationToken.None);

        resultado.Atualizadas.ShouldBe(2);
        resultado.SemCotacao.ShouldBe([ruim.Nome]);
        resultado.IndicesNovos.ShouldBe(2);
        servico.Pedidos.ShouldBe(["PETR4.SA", "ZZZZ3.SA", "BTC-USD", "USDBRL=X"], ignoreOrder: true);
        f.Fonte.Ativos.BuscarPorId(btc.Id)!.Cotacao.ShouldBe(300000m); // 60.000 dólares × 5,00
        servico.DesdeCdi.ShouldBe(new DateOnly(2026, 3, 1));
        f.Fonte.Ativos.BuscarPorId(petr.Id)!.Cotacao.ShouldBe(40m);
        f.Fonte.Ativos.BuscarPorId(petr.Id)!.FonteCotacao.ShouldBe("Yahoo Finance");
        f.Indices.Listar(SerieIndice.Cdi).Count.ShouldBe(2);
        f.Fonte.Configuracao.Obter().CotacoesAtualizadasEm.ShouldNotBeNull();

        f.Fonte.Configuracao.Salvar(f.Fonte.Configuracao.Obter() with { CotacoesAutomaticas = true, AvisoCotacoesAceito = true });
        obter.Devida(new DateTimeOffset(2026, 3, 15, 13, 0, 0, TimeSpan.Zero)).ShouldBeFalse(); // menos de 6 horas
        obter.Devida(new DateTimeOffset(2026, 3, 15, 19, 0, 0, TimeSpan.Zero)).ShouldBeTrue();
        await obter.ExecutarAsync(new DateTimeOffset(2026, 3, 16, 12, 0, 0, TimeSpan.Zero), CancellationToken.None);
        servico.DesdeCdi.ShouldBe(new DateOnly(2026, 3, 4)); // continua de onde parou
    }

    private sealed class ServicoFalso : IServicoCotacoes
    {
        public List<string> Pedidos { get; } = [];
        public DateOnly? DesdeCdi { get; private set; }
        public string Declaracao => "teste";

        public Task<IReadOnlyList<CotacaoOnline>> CotacoesAsync(IReadOnlyCollection<string> codigos, CancellationToken cancelamento)
        {
            Pedidos.Clear();
            Pedidos.AddRange(codigos);
            var precos = new Dictionary<string, CotacaoOnline>
            {
                ["PETR4.SA"] = new("PETR4.SA", 40m, "BRL", DateTimeOffset.Now),
                ["BTC-USD"] = new("BTC-USD", 60000m, "USD", DateTimeOffset.Now),
                ["USDBRL=X"] = new("USDBRL=X", 5m, "BRL", DateTimeOffset.Now)
            };
            return Task.FromResult<IReadOnlyList<CotacaoOnline>>(codigos.Where(precos.ContainsKey).Select(c => precos[c]).ToList());
        }

        public Task<IReadOnlyList<ValorIndice>> IndiceAsync(SerieIndice serie, DateOnly desde, DateOnly ate, CancellationToken cancelamento)
        {
            DesdeCdi = desde;
            return Task.FromResult<IReadOnlyList<ValorIndice>>(desde > new DateOnly(2026, 3, 3) ? []
                : [new ValorIndice(new DateOnly(2026, 3, 2), 0.05m), new ValorIndice(new DateOnly(2026, 3, 3), 0.05m)]);
        }
    }

    private static Investimento Novo()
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
        return new Investimento(fonte, new RepositorioIndiceSqlite(fabrica));
    }

    private sealed record Investimento(FonteFinanceira Fonte, IRepositorioIndice Indices)
    {
        public Investimentos Investimentos => new(Fonte, Indices);

        public LivroCaixa Livro => new(Fonte);

        public ContaFinanceira Corretora() =>
            new GerenciarContas(Fonte).Criar(new ContaComando("Corretora", TipoConta.Investimento, "XP", "BRL", 10000m, new DateOnly(2026, 1, 1), null));
    }
}
