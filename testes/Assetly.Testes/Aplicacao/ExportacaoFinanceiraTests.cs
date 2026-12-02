using Assetly.Aplicacao.CasoDeUso;
using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Financeiro;
using Assetly.Infraestrutura.Armazenamento;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class ExportacaoFinanceiraTests
{
    [Fact]
    public void SemFinanceiroAImpressaoDigitalContinuaAMesmaDeAntes()
    {
        var banco = Banco();
        var bem = Bem.Criar(new NomeBem("Notebook"), TipoBem.Eletronico);
        new RepositorioBemSqlite(banco.Fabrica).Salvar(bem);

        var antes = new ExportarDados(banco.FonteDados(comFinanceiro: false)).ImpressaoDigital();
        var depois = new ExportarDados(banco.FonteDados(comFinanceiro: true)).ImpressaoDigital();

        depois.ShouldBe(antes); // categorias do sistema intactas e nenhum outro dado financeiro: nada muda
        new ExportarDados(banco.FonteDados(comFinanceiro: true)).Executar().ShouldNotContain("categoriasFinanceiras");
    }

    [Fact]
    public void FinanceiroEntraNaImpressaoDigitalMasCotacaoOnlineNao()
    {
        var banco = Banco();
        var dados = banco.Dados();
        var exportar = new ExportarDados(banco.FonteDados(comFinanceiro: true));
        var vazio = exportar.ImpressaoDigital();
        exportar.SemDados().ShouldBeTrue();

        var conta = new GerenciarContas(dados.Fonte).Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, null, "BRL", 100, new DateOnly(2026, 1, 1), null));
        var comConta = exportar.ImpressaoDigital();
        comConta.ShouldNotBe(vazio);
        exportar.SemDados().ShouldBeFalse();

        var investimentos = new Investimentos(dados.Fonte, new RepositorioIndiceSqlite(banco.Fabrica));
        var ativo = investimentos.CriarAtivo(new AtivoComando("Petrobras", "PETR4", ClasseAtivo.Acao, "BRL", conta.Id, null));
        var comAtivo = exportar.ImpressaoDigital();
        var online = dados.Fonte.Ativos.BuscarPorId(ativo.Id)!;
        online.DefinirCotacao(40m, DateTimeOffset.Now, "Yahoo Finance");
        dados.Fonte.Ativos.Salvar(online);
        exportar.ImpressaoDigital().ShouldBe(comAtivo);
        investimentos.InformarCotacao(ativo.Id, 41m, DateTimeOffset.Now);
        exportar.ImpressaoDigital().ShouldNotBe(comAtivo);
    }

    [Fact]
    public void ExportarEImportarLevaTodoOFinanceiro()
    {
        var origem = Banco();
        var dados = origem.Dados();
        var pessoa = Bem.Criar(new NomeBem("Ana"), TipoBem.Pessoa);
        new RepositorioBemSqlite(origem.Fabrica).Salvar(pessoa);
        var conta = new GerenciarContas(dados.Fonte).Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", 1000, new DateOnly(2026, 1, 1), pessoa.Id));
        var cartao = new GerenciarContas(dados.Fonte).Criar(new ContaComando("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, new DateOnly(2026, 1, 1), null, 3000, 5, 12, conta.Id));
        var categorias = new GerenciarCategorias(dados.Fonte.Categorias, dados.Fonte.Lancamentos, dados.Fonte.Vinculos);
        var pets = categorias.Criar("Pet shop", TipoCategoria.Despesa, null);
        categorias.Renomear(CategoriasPadrao.Id(CategoriasPadrao.Combustivel), "Gasolina");
        new Lancamentos(dados.Fonte).Registrar(new LancamentoComando(TipoLancamento.Despesa, cartao.Id, null, 300m, new DateOnly(2026, 2, 1), null, "Ração", pets.Id,
            Parcelas: 3));
        new Lancamentos(dados.Fonte).DefinirContaPadrao(conta.Id);
        var planejamento = new PlanejamentoFinanceiro(dados.Fonte, dados.Orcamentos, dados.Metas);
        planejamento.DefinirOrcamento(null, pets.Id, pessoa.Id, 200m);
        planejamento.SalvarMeta(null, "Viagem", 5000m, new DateOnly(2026, 12, 1), null, 700m);
        var investimentos = new Investimentos(dados.Fonte, new RepositorioIndiceSqlite(origem.Fabrica));
        var cdb = investimentos.CriarAtivo(new AtivoComando("CDB", null, ClasseAtivo.RendaFixa, "BRL", conta.Id, pessoa.Id, Indexador.Cdi, 105, new DateOnly(2028, 1, 1)));
        investimentos.RegistrarOperacao(new OperacaoComando(cdb.Id, TipoOperacao.Compra, new DateOnly(2026, 1, 10), 1, 500m, Custos: 1m));
        new Emprestimos(dados.Fonte, dados.Emprestimos).Criar(new EmprestimoComando("Carro", TipoEmprestimo.Financiamento, "Banco", SistemaAmortizacao.Sac, 6000m, 1m, 6,
            new DateOnly(2026, 3, 10), conta.Id));
        new ImportarExtrato(dados.Fonte, dados.Regras).CriarRegra("PETZ", pets.Id, null);
        var exportarOrigem = new ExportarDados(origem.FonteDados(comFinanceiro: true));
        var json = exportarOrigem.Executar();

        var destino = Banco();
        var resultado = new ImportarDados(destino.FonteDados(comFinanceiro: true), new ArmazenamentoDocumentoLocal(Path.Combine(destino.Pasta, "docs"))).Executar(json);

        resultado.Registros.ShouldBeGreaterThan(10);
        var importado = destino.Dados();
        importado.Fonte.Contas.Listar().Count.ShouldBe(2);
        importado.Fonte.Contas.BuscarPorId(cartao.Id)!.ContaPagamentoId.ShouldBe(conta.Id);
        importado.Fonte.Contas.BuscarPorId(conta.Id)!.TitularId.ShouldBe(pessoa.Id);
        importado.Fonte.Lancamentos.Listar().Count.ShouldBe(dados.Fonte.Lancamentos.Listar().Count);
        importado.Fonte.Categorias.Listar().Single(c => c.Id == CategoriasPadrao.Id(CategoriasPadrao.Combustivel)).Nome.ShouldBe("Gasolina");
        importado.Fonte.Configuracao.Obter().ContaPadrao.ShouldBe(conta.Id);
        importado.Orcamentos.Listar().Single().TitularId.ShouldBe(pessoa.Id);
        importado.Metas.Listar().Single().Guardado.ShouldBe(700m);
        importado.Fonte.Operacoes.Listar().Single().Custos.ShouldBe(1m);
        importado.Fonte.Ativos.Listar().Single().Taxa.ShouldBe(105m);
        importado.Emprestimos.Listar().Single().Sistema.ShouldBe(SistemaAmortizacao.Sac);
        importado.Regras.Listar().Single().Contem.ShouldBe("PETZ");
        new ExportarDados(destino.FonteDados(comFinanceiro: true)).ImpressaoDigital().ShouldBe(exportarOrigem.ImpressaoDigital());

        // Registro inválido no financeiro: nada é gravado, nem os bens.
        var outro = Banco();
        var quebrado = json.Replace("\"tipo\": \"CartaoCredito\"", "\"tipo\": \"Inexistente\"", StringComparison.Ordinal);
        Should.Throw<ArgumentException>(() =>
            new ImportarDados(outro.FonteDados(comFinanceiro: true), new ArmazenamentoDocumentoLocal(Path.Combine(outro.Pasta, "docs"))).Executar(quebrado));
        new RepositorioBemSqlite(outro.Fabrica).Listar().ShouldBeEmpty();
    }

    [Fact]
    public void BuscaGeralAchaContasLancamentosInvestimentosEEmprestimos()
    {
        var banco = Banco();
        var dados = banco.Dados();
        var conta = new GerenciarContas(dados.Fonte).Criar(new ContaComando("Nubank", TipoConta.ContaCorrente, "Nu Pagamentos", "BRL", 0, new DateOnly(2026, 1, 1), null));
        new Lancamentos(dados.Fonte).Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 89.9m, new DateOnly(2026, 3, 1), null, "Farmácia São João", null));
        new Investimentos(dados.Fonte, new RepositorioIndiceSqlite(banco.Fabrica)).CriarAtivo(new AtivoComando("Itaú Unibanco", "ITUB4", ClasseAtivo.Acao, "BRL", null, null));
        new Emprestimos(dados.Fonte, dados.Emprestimos).Criar(new EmprestimoComando("Financiamento da casa", TipoEmprestimo.Financiamento, "Caixa", SistemaAmortizacao.Sac,
            100_000m, 0.8m, 120, new DateOnly(2026, 4, 1), conta.Id));
        var busca = new BuscaGeral(banco.FonteDados(comFinanceiro: true));

        busca.Executar("nubank").ShouldContain(r => r.Area == AreaBusca.ContaFinanceira && Equals(r.Chave, conta.Id));
        busca.Executar("farmacia sao").Single(r => r.Area == AreaBusca.Lancamento).Detalhe.ShouldContain("Nubank");
        busca.Executar("itub4").Single().Area.ShouldBe(AreaBusca.Investimento);
        busca.Executar("casa caixa").ShouldContain(r => r.Area == AreaBusca.Emprestimo);
    }

    private static BancoTeste Banco()
    {
        var pasta = Path.Combine(Path.GetTempPath(), $"assetly-{Guid.NewGuid()}");
        var banco = new BancoDadosAssetly(new FabricaConexaoSqlite(Path.Combine(pasta, "assetly.sqlite3")));
        banco.Inicializar();
        var teste = new BancoTeste(banco.FabricaConexao, pasta);
        new GerenciarCategorias(teste.Dados().Fonte.Categorias, teste.Dados().Fonte.Lancamentos, teste.Dados().Fonte.Vinculos).GarantirPadrao();
        return teste;
    }

    private sealed record BancoTeste(FabricaConexaoSqlite Fabrica, string Pasta)
    {
        public DadosFinanceiros Dados() => new(
            new FonteFinanceira(new RepositorioContaFinanceiraSqlite(Fabrica), new RepositorioCategoriaSqlite(Fabrica), new RepositorioLancamentoSqlite(Fabrica),
                new RepositorioVinculoFinanceiroSqlite(Fabrica), new RepositorioConfiguracaoFinanceiraSqlite(Fabrica), new RepositorioBemSqlite(Fabrica),
                new RepositorioDespesaSqlite(Fabrica), new RepositorioManutencaoSqlite(Fabrica), new RepositorioAbastecimentoSqlite(Fabrica),
                new RepositorioGastoSaudeSqlite(Fabrica), new RepositorioAtivoSqlite(Fabrica), new RepositorioOperacaoInvestimentoSqlite(Fabrica)),
            new RepositorioOrcamentoSqlite(Fabrica), new RepositorioMetaSqlite(Fabrica), new RepositorioEmprestimoSqlite(Fabrica), new RepositorioRegraCategorizacaoSqlite(Fabrica));

        public FonteDados FonteDados(bool comFinanceiro) => new(
            new RepositorioBemSqlite(Fabrica), new RepositorioGarantiaSqlite(Fabrica), new RepositorioManutencaoSqlite(Fabrica), new RepositorioDocumentoSqlite(Fabrica),
            new RepositorioAlertaSqlite(Fabrica), new RepositorioSaudeSqlite(Fabrica), new RepositorioGastoSaudeSqlite(Fabrica), new RepositorioVeiculoSqlite(Fabrica),
            new RepositorioAbastecimentoSqlite(Fabrica), new RepositorioImovelSqlite(Fabrica), new RepositorioDespesaSqlite(Fabrica), comFinanceiro ? Dados() : null);
    }
}
