using Assetly.Aplicacao.Financeiro;
using Assetly.Aplicacao.Repositorio;
using Assetly.Dominio.Bem;
using Assetly.Dominio.Compartilhado;
using Assetly.Dominio.Despesa;
using Assetly.Dominio.Financeiro;
using Assetly.Dominio.Manutencao;
using Assetly.Dominio.Saude;
using Assetly.Dominio.Veiculo;
using Assetly.Infraestrutura.Banco;
using Assetly.Infraestrutura.Repositorio;
using Shouldly;

namespace Assetly.Testes.Aplicacao;

public class FinanceiroTests
{
    private static readonly DateOnly Hoje = new(2026, 3, 15);

    [Theory]
    [InlineData(3, 10, "2026-01-02", "2026-01-10")]
    [InlineData(3, 10, "2026-01-03", "2026-02-10")] // no dia do fechamento já vai para a próxima
    [InlineData(28, 5, "2026-01-27", "2026-02-05")]
    [InlineData(28, 5, "2026-01-28", "2026-03-05")]
    [InlineData(31, 10, "2028-02-29", "2028-04-10")] // fechamento 31 vira 29 em fevereiro
    [InlineData(31, 10, "2028-02-28", "2028-03-10")]
    public void VencimentoDaFaturaSegueFechamentoEVencimento(int fechamento, int vencimento, string compra, string esperado)
    {
        var cartao = ContaFinanceira.Criar("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, Hoje);
        cartao.DefinirCartao(5000, fechamento, vencimento, null);

        var venc = cartao.VencimentoFatura(DateOnly.Parse(compra));

        venc.ShouldBe(DateOnly.Parse(esperado));
        cartao.FechamentoDaFatura(venc).ShouldBeLessThanOrEqualTo(venc);
    }

    [Fact]
    public void ContaComumNaoGuardaDadosDeCartao()
    {
        var conta = ContaFinanceira.Criar("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", -50, Hoje);
        conta.DefinirCartao(1000, 5, 12, null);

        conta.Limite.ShouldBeNull();
        conta.DiaFechamento.ShouldBeNull();
        conta.SaldoInicial.ShouldBe(-50);
        Should.Throw<ArgumentException>(() => ContaFinanceira.Criar("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, Hoje).DefinirCartao(null, 0, 10, null));
    }

    [Fact]
    public void TransferenciaPrecisaDeOutraContaENaoTemCategoria()
    {
        var conta = ContaFinanceiraId.Nova();
        Should.Throw<ArgumentException>(() => Lancamento.Criar(TipoLancamento.Transferencia, conta, conta, Dinheiro.De(10, "BRL"), Hoje, "x", null));
        Should.Throw<ArgumentException>(() => Lancamento.Criar(TipoLancamento.Transferencia, conta, null, Dinheiro.De(10, "BRL"), Hoje, "x", null));

        var transferencia = Lancamento.Criar(TipoLancamento.Transferencia, conta, ContaFinanceiraId.Nova(), Dinheiro.De(10, "BRL"), Hoje, "x",
            CategoriasPadrao.Id(CategoriasPadrao.Outros));
        transferencia.CategoriaId.ShouldBeNull();

        var despesa = Lancamento.Criar(TipoLancamento.Despesa, conta, ContaFinanceiraId.Nova(), Dinheiro.De(10, "BRL"), Hoje, "x", null);
        despesa.ContaDestinoId.ShouldBeNull();
        Should.Throw<ArgumentException>(() => Lancamento.Criar(TipoLancamento.Despesa, conta, null, Dinheiro.De(0, "BRL"), Hoje, "x", null));
    }

    [Fact]
    public void CategoriasDoSistemaSaoCriadasUmaVezSemDesfazerORenomeado()
    {
        var f = Novo();
        var categorias = f.Categorias();
        categorias.GarantirPadrao();
        var combustivel = CategoriasPadrao.Id(CategoriasPadrao.Combustivel);
        categorias.Renomear(combustivel, "Gasolina e etanol");
        categorias.GarantirPadrao();

        var todas = f.Fonte.Categorias.Listar();
        todas.Count.ShouldBe(CategoriasPadrao.Todas.Count);
        todas.Single(c => c.Id == combustivel).Nome.ShouldBe("Gasolina e etanol");
        todas.Where(c => c.PaiId is { } pai).ShouldAllBe(c => todas.Any(p => p.Id == c.PaiId));
        Should.Throw<InvalidOperationException>(() => categorias.Excluir(combustivel));
    }

    [Fact]
    public void ParcelamentoDivideOTotalComOsCentavosNaPrimeira()
    {
        var f = Novo();
        var cartao = f.Cartao(fechamento: 3, vencimento: 10);

        var parcelas = f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, cartao.Id, null, 100m, new DateOnly(2026, 1, 20), null,
            "Geladeira", CategoriasPadrao.Id(CategoriasPadrao.Outros), Parcelas: 3));

        parcelas.Select(p => p.Valor.Valor).ShouldBe([33.34m, 33.33m, 33.33m]);
        parcelas.Select(p => p.Data).ShouldBe([new DateOnly(2026, 1, 20), new DateOnly(2026, 2, 20), new DateOnly(2026, 3, 20)]);
        parcelas.Select(p => p.GrupoId).Distinct().Count().ShouldBe(1);
        parcelas.ShouldAllBe(p => p.PagoEm == p.Data); // compra no cartão já aconteceu
        parcelas.Select(p => cartao.VencimentoFatura(p.Data)).ShouldBe([new DateOnly(2026, 2, 10), new DateOnly(2026, 3, 10), new DateOnly(2026, 4, 10)]);

        f.Lancamentos.Excluir(parcelas[1].Id, tambemProximasParcelas: true).ShouldBe(2);
        f.Fonte.Lancamentos.Listar().Single().Id.ShouldBe(parcelas[0].Id);
        Should.Throw<ArgumentException>(() => f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, cartao.Id, null, 10m, Hoje, null,
            "x", null, Parcelas: 2, Recorrente: true)));
    }

    [Fact]
    public void RecorrenteGeraOProximoAoSerPagoSemDuplicar()
    {
        var f = Novo();
        var conta = f.Conta();
        var salario = f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Receita, conta.Id, null, 5000m, new DateOnly(2026, 3, 5), null,
            "Salário", CategoriasPadrao.Id(CategoriasPadrao.Salario), Recorrente: true)).Single();

        f.Lancamentos.Pagar(OrigemMovimento.Lancamento, salario.Id.Valor, new DateOnly(2026, 3, 5));
        f.Lancamentos.DesfazerPagamento(OrigemMovimento.Lancamento, salario.Id.Valor);
        f.Lancamentos.Pagar(OrigemMovimento.Lancamento, salario.Id.Valor, new DateOnly(2026, 3, 6));

        var todos = f.Fonte.Lancamentos.Listar().OrderBy(l => l.Data).ToList();
        todos.Count.ShouldBe(2);
        todos[1].Data.ShouldBe(new DateOnly(2026, 4, 5));
        todos[1].PagoEm.ShouldBeNull();
        todos[1].Recorrente.ShouldBeTrue();
        Should.Throw<ArgumentException>(() => f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Receita, conta.Id, null, 1m, Hoje, null,
            "x", CategoriasPadrao.Id(CategoriasPadrao.Combustivel))));
    }

    [Fact]
    public void SaldoAtualEPrevistoDoMes()
    {
        var f = Novo();
        var conta = f.Conta(saldoInicial: 1000m, em: new DateOnly(2026, 3, 1));
        var poupanca = f.Contas.Criar(new ContaComando("Poupança", TipoConta.Poupanca, null, "BRL", 0, new DateOnly(2026, 3, 1), null));
        f.Registrar(TipoLancamento.Despesa, conta, 999m, new DateOnly(2026, 2, 20), pagoEm: new DateOnly(2026, 2, 20)); // antes do saldo inicial
        f.Registrar(TipoLancamento.Receita, conta, 500m, new DateOnly(2026, 3, 5), pagoEm: new DateOnly(2026, 3, 5));
        f.Registrar(TipoLancamento.Despesa, conta, 200m, new DateOnly(2026, 3, 20));
        f.Registrar(TipoLancamento.Despesa, conta, 80m, new DateOnly(2026, 4, 2));
        f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Transferencia, conta.Id, poupanca.Id, 300m, Hoje, Hoje, "Guardar", null));

        var saldos = f.Livro.Saldos(Hoje).ToDictionary(s => s.Conta.Id);

        saldos[conta.Id].Atual.ShouldBe(1200m);
        saldos[conta.Id].PrevistoFimDoMes.ShouldBe(1000m);
        saldos[poupanca.Id].Atual.ShouldBe(300m);
    }

    [Fact]
    public void FaturaSomaComprasDoCicloEPagamentoQuitaPelaContaCorrente()
    {
        var f = Novo();
        var corrente = f.Conta(saldoInicial: 2000m, em: new DateOnly(2026, 1, 1));
        var cartao = f.Cartao(fechamento: 3, vencimento: 10);
        f.Registrar(TipoLancamento.Despesa, cartao, 150m, new DateOnly(2026, 2, 5));
        f.Registrar(TipoLancamento.Despesa, cartao, 50m, new DateOnly(2026, 3, 2));
        f.Registrar(TipoLancamento.Receita, cartao, 20m, new DateOnly(2026, 2, 10)); // estorno
        f.Registrar(TipoLancamento.Despesa, cartao, 70m, new DateOnly(2026, 3, 4)); // já na fatura de abril

        var marco = LivroCaixa.Faturas(cartao, f.Livro.Movimentos(), Hoje).Single(x => x.Vencimento == new DateOnly(2026, 3, 10));
        marco.Total.ShouldBe(180m);
        marco.Fechamento.ShouldBe(new DateOnly(2026, 3, 3));
        marco.Status.ShouldBe(StatusFatura.Vencida);

        f.Lancamentos.PagarFatura(cartao.Id, marco.Vencimento, corrente.Id, 180m, Hoje);

        var faturas = LivroCaixa.Faturas(cartao, f.Livro.Movimentos(), Hoje);
        faturas.Single(x => x.Vencimento == new DateOnly(2026, 3, 10)).Status.ShouldBe(StatusFatura.Paga);
        var abril = faturas.Single(x => x.Vencimento == new DateOnly(2026, 4, 10));
        abril.Total.ShouldBe(70m);
        abril.Status.ShouldBe(StatusFatura.Aberta);
        var saldos = f.Livro.Saldos(Hoje).ToDictionary(s => s.Conta.Id);
        saldos[corrente.Id].Atual.ShouldBe(1820m);
        saldos[cartao.Id].Atual.ShouldBe(-70m); // o que ainda se deve no cartão
    }

    [Fact]
    public void RegistrosDeOutrosModulosEntramNoLivroCaixaComContaCategoriaETitular()
    {
        var f = Novo();
        var pessoa = Bem.Criar(new NomeBem("Ana"), TipoBem.Pessoa);
        var carro = Bem.Criar(new NomeBem("Carro"), TipoBem.Veiculo);
        carro.DefinirResponsavel(pessoa.Id);
        f.Fonte.Bens.Salvar(pessoa);
        f.Fonte.Bens.Salvar(carro);
        var corrente = f.Conta();
        var cartao = f.Cartao(fechamento: 3, vencimento: 10);

        var ipva = Despesa.Registrar(carro.Id, TipoDespesa.Ipva, "IPVA", new DateOnly(2026, 3, 20), Dinheiro.De(1200, "BRL"));
        f.Fonte.Despesas.Salvar(ipva);
        var abastecimento = Abastecimento.Registrar(carro.Id, Hoje, 1000, 40, Dinheiro.De(250, "BRL"), TipoCombustivel.Gasolina, true, "Posto");
        new RepositorioAbastecimentoSqlite(f.Fabrica).Salvar(abastecimento);
        var viagem = Abastecimento.Registrar(carro.Id, Hoje, 1100, 30, Dinheiro.De(90, "USD"), TipoCombustivel.Gasolina, true, null);
        new RepositorioAbastecimentoSqlite(f.Fabrica).Salvar(viagem);
        var revisao = Manutencao.Agendar(carro.Id, TipoManutencao.Preventiva, "Revisão", Hoje);
        revisao.Concluir(Hoje, Dinheiro.De(600, "BRL"));
        f.Fonte.Manutencoes.Salvar(revisao);
        f.Fonte.GastosSaude.Salvar(GastoSaude.Registrar(pessoa.Id, TipoGastoSaude.Farmacia, "Remédio", Hoje, Dinheiro.De(45, "BRL")));

        var antes = f.Livro.Movimentos();
        antes.Count.ShouldBe(5);
        var movIpva = antes.Single(m => m.Origem == OrigemMovimento.DespesaBem);
        movIpva.Categoria.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.Ipva));
        movIpva.Titular.ShouldBe(pessoa.Id);
        movIpva.Conta.ShouldBeNull();
        antes.Single(m => m.Origem == OrigemMovimento.Manutencao).Categoria.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.ManutencaoVeiculo));
        antes.Single(m => m.Origem == OrigemMovimento.GastoSaude).Titular.ShouldBe(pessoa.Id);

        f.Lancamentos.DefinirContaPadrao(corrente.Id);
        f.Lancamentos.DefinirVinculo(OrigemMovimento.Abastecimento, abastecimento.Id.Valor, cartao.Id, null, null);

        var depois = f.Livro.Movimentos();
        depois.Single(m => m.Id == ipva.Id.Valor).Conta.ShouldBe(corrente.Id);
        depois.Single(m => m.Id == abastecimento.Id.Valor).Conta.ShouldBe(cartao.Id);
        depois.Single(m => m.Id == abastecimento.Id.Valor).Categoria.ShouldBe(CategoriasPadrao.Id(CategoriasPadrao.Combustivel));
        depois.Single(m => m.Id == viagem.Id.Valor).Conta.ShouldBeNull(); // outra moeda: a conta padrão não vale

        f.Lancamentos.Pagar(OrigemMovimento.DespesaBem, ipva.Id.Valor, Hoje);
        f.Fonte.Despesas.BuscarPorId(ipva.Id)!.PagaEm.ShouldBe(Hoje);
        LivroCaixa.Faturas(cartao, f.Livro.Movimentos(), Hoje).Single().Total.ShouldBe(250m);
        Should.Throw<InvalidOperationException>(() => f.Lancamentos.Pagar(OrigemMovimento.Abastecimento, abastecimento.Id.Valor, Hoje));
    }

    [Fact]
    public void ContaComLancamentosSoPodeSerArquivada()
    {
        var f = Novo();
        var conta = f.Conta();
        f.Lancamentos.DefinirContaPadrao(conta.Id);
        f.Registrar(TipoLancamento.Despesa, conta, 10m, Hoje);

        Should.Throw<InvalidOperationException>(() => f.Contas.Excluir(conta.Id));
        f.Contas.Arquivar(conta.Id, arquivar: true);
        Should.Throw<InvalidOperationException>(() => f.Registrar(TipoLancamento.Despesa, conta, 10m, Hoje));

        var vazia = f.Conta();
        f.Lancamentos.DefinirContaPadrao(vazia.Id);
        f.Contas.Excluir(vazia.Id);
        f.Fonte.Configuracao.Obter().ContaPadrao.ShouldBeNull();
    }

    [Fact]
    public void PersisteContasELancamentosComTodosOsCampos()
    {
        var f = Novo();
        var pessoa = Bem.Criar(new NomeBem("Ana"), TipoBem.Pessoa);
        f.Fonte.Bens.Salvar(pessoa);
        var corrente = f.Conta();
        var cartao = ContaFinanceira.Criar("Cartão Ana", TipoConta.CartaoCredito, "Banco X", "BRL", -12.34m, new DateOnly(2026, 1, 1), pessoa.Id);
        cartao.DefinirCartao(8000.5m, 28, 5, corrente.Id);
        f.Fonte.Contas.Salvar(cartao);

        var lancamento = Lancamento.Criar(TipoLancamento.Despesa, cartao.Id, null, Dinheiro.De(99.99m, "BRL"), new DateOnly(2026, 2, 1), "Compra",
            CategoriasPadrao.Id(CategoriasPadrao.Outros), pessoa.Id, pessoa.Id, "obs");
        lancamento.DefinirParcela(2, 10, Guid.NewGuid());
        lancamento.DefinirIdExterno("FITID-1");
        lancamento.DefinirOrigem(OrigemLancamento.Importacao, Guid.NewGuid());
        lancamento.Pagar(new DateOnly(2026, 2, 1));
        f.Fonte.Lancamentos.Salvar(lancamento);
        var pagamento = Lancamento.Criar(TipoLancamento.Transferencia, corrente.Id, cartao.Id, Dinheiro.De(10, "BRL"), Hoje, "Fatura", null);
        pagamento.DefinirFatura(new DateOnly(2026, 3, 5));
        f.Fonte.Lancamentos.Salvar(pagamento);

        var conta = f.Fonte.Contas.BuscarPorId(cartao.Id)!;
        (conta.Nome, conta.Instituicao, conta.SaldoInicial, conta.TitularId, conta.Limite, conta.DiaFechamento, conta.DiaVencimento, conta.ContaPagamentoId)
            .ShouldBe(("Cartão Ana", "Banco X", -12.34m, (BemId?)pessoa.Id, (decimal?)8000.5m, (int?)28, (int?)5, (ContaFinanceiraId?)corrente.Id));
        var lido = f.Fonte.Lancamentos.BuscarPorId(lancamento.Id)!;
        (lido.Valor.Valor, lido.Parcela, lido.TotalParcelas, lido.GrupoId, lido.IdExterno, lido.Origem, lido.OrigemId, lido.PagoEm, lido.Observacoes, lido.BemId)
            .ShouldBe((99.99m, (int?)2, (int?)10, lancamento.GrupoId, "FITID-1", (OrigemLancamento?)OrigemLancamento.Importacao, lancamento.OrigemId,
                (DateOnly?)new DateOnly(2026, 2, 1), "obs", (BemId?)pessoa.Id));
        f.Fonte.Lancamentos.BuscarPorId(pagamento.Id)!.FaturaReferencia.ShouldBe(new DateOnly(2026, 3, 5));

        // Excluir a pessoa não apaga dinheiro: a conta e o lançamento só ficam sem titular.
        f.Fonte.Bens.Excluir(pessoa.Id);
        f.Fonte.Contas.BuscarPorId(cartao.Id)!.TitularId.ShouldBeNull();
        f.Fonte.Lancamentos.BuscarPorId(lancamento.Id)!.TitularId.ShouldBeNull();
    }

    [Fact]
    public void OrcamentoSomaSubcategoriasEFiltraPorPessoa()
    {
        var f = Novo();
        var ana = Bem.Criar(new NomeBem("Ana"), TipoBem.Pessoa);
        f.Fonte.Bens.Salvar(ana);
        var conta = f.Conta();
        var alimentacao = CategoriasPadrao.Todas.Single(d => d.Nome == "Alimentação").Chave;
        var supermercado = CategoriasPadrao.Todas.First(d => d.ChavePai == alimentacao).Chave;
        f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 700m, new DateOnly(2026, 3, 2), null, "Mercado",
            CategoriasPadrao.Id(supermercado), ana.Id));
        f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 200m, new DateOnly(2026, 3, 9), null, "Padaria",
            CategoriasPadrao.Id(alimentacao)));
        f.Lancamentos.Registrar(new LancamentoComando(TipoLancamento.Despesa, conta.Id, null, 999m, new DateOnly(2026, 2, 9), null, "Mês passado",
            CategoriasPadrao.Id(alimentacao)));

        var familia = f.Planejamento.DefinirOrcamento(null, CategoriasPadrao.Id(alimentacao), null, 1000m);
        var daAna = f.Planejamento.DefinirOrcamento(null, CategoriasPadrao.Id(alimentacao), ana.Id, 600m);
        var marco = f.Planejamento.Acompanhar(Hoje).ToDictionary(a => a.Orcamento.Id);

        marco[familia.Id].Gasto.ShouldBe(900m);
        marco[familia.Id].Situacao.ShouldBe(SituacaoOrcamento.Atencao);
        marco[daAna.Id].Gasto.ShouldBe(700m);
        marco[daAna.Id].Situacao.ShouldBe(SituacaoOrcamento.Estourado);
        Should.Throw<InvalidOperationException>(() => f.Planejamento.DefinirOrcamento(null, CategoriasPadrao.Id(alimentacao), null, 50m));
        Should.Throw<ArgumentException>(() => f.Planejamento.DefinirOrcamento(null, CategoriasPadrao.Id(CategoriasPadrao.Salario), null, 50m));
        f.Planejamento.Pendencias(Hoje).ShouldContain(p => p.Titulo == "Orçamento estourado" && p.Mensagem.Contains("Ana"));

        // Excluir a pessoa leva junto o orçamento dela.
        f.Fonte.Bens.Excluir(ana.Id);
        f.Planejamento.Acompanhar(Hoje).Single().Orcamento.Id.ShouldBe(familia.Id);
    }

    [Fact]
    public void MetaUsaOSaldoDaContaLigadaOuOValorInformado()
    {
        var f = Novo();
        var reserva = f.Contas.Criar(new ContaComando("Reserva", TipoConta.Poupanca, null, "BRL", 3000m, new DateOnly(2026, 1, 1), null));
        var comConta = f.Planejamento.SalvarMeta(null, "Reserva de emergência", 12000m, new DateOnly(2026, 12, 31), reserva.Id, 999m);
        var manual = f.Planejamento.SalvarMeta(null, "Viagem", 5000m, new DateOnly(2026, 1, 31), null, 1000m);
        f.Planejamento.SalvarMeta(null, "Celular", 1000m, null, null, 1500m);

        var progresso = f.Planejamento.Metas(Hoje).ToDictionary(p => p.Meta.Nome);

        progresso["Reserva de emergência"].Atual.ShouldBe(3000m);
        progresso["Reserva de emergência"].PorMes.ShouldBe(1000m); // 9000 em 9 meses (março → dezembro)
        comConta.Guardado.ShouldBe(999m); // guardado para quando a conta for desligada; com ela, vale o saldo
        progresso["Viagem"].PrazoVencido.ShouldBeTrue();
        progresso["Celular"].Atingida.ShouldBeTrue();
        progresso["Celular"].Percentual.ShouldBe(1);
        f.Planejamento.Pendencias(Hoje).ShouldContain(p => p.Chave == $"meta:{manual.Id.Valor}");
    }

    [Fact]
    public void PendenciasDeContasFaturasSaldoELimite()
    {
        var f = Novo();
        var corrente = f.Conta(saldoInicial: 100m, em: new DateOnly(2026, 1, 1));
        var cartao = f.Contas.Criar(new ContaComando("Cartão", TipoConta.CartaoCredito, null, "BRL", 0, new DateOnly(2026, 1, 1), null, 100m, 3, 10));
        var atrasada = f.Registrar(TipoLancamento.Despesa, corrente, 50m, new DateOnly(2026, 3, 10));
        var vence = f.Registrar(TipoLancamento.Despesa, corrente, 30m, new DateOnly(2026, 3, 17));
        f.Registrar(TipoLancamento.Despesa, corrente, 30m, new DateOnly(2026, 3, 30)); // longe: não pende
        f.Registrar(TipoLancamento.Despesa, corrente, 300m, new DateOnly(2026, 3, 1), pagoEm: new DateOnly(2026, 3, 1));
        f.Registrar(TipoLancamento.Despesa, cartao, 150m, new DateOnly(2026, 2, 20));

        var pendencias = f.Planejamento.Pendencias(Hoje);

        pendencias.ShouldContain(p => p.Chave == $"lancamento:{atrasada.Id.Valor}:atrasado" && p.Critico);
        pendencias.ShouldContain(p => p.Chave == $"lancamento:{vence.Id.Valor}:vence" && !p.Critico);
        pendencias.Count(p => p.Chave.StartsWith("lancamento:", StringComparison.Ordinal)).ShouldBe(2);
        pendencias.ShouldContain(p => p.Titulo == "Fatura vencida" && p.Critico);
        pendencias.ShouldContain(p => p.Titulo == "Saldo negativo");
        pendencias.ShouldContain(p => p.Titulo == "Limite do cartão");
        pendencias[0].Critico.ShouldBeTrue();

        var avisadas = new HashSet<string>();
        Assetly.Aplicacao.CasoDeUso.NotificacaoAlertas.NovasPendencias(pendencias, avisadas)!.Critico.ShouldBeTrue();
        Assetly.Aplicacao.CasoDeUso.NotificacaoAlertas.NovasPendencias(f.Planejamento.Pendencias(Hoje), avisadas).ShouldBeNull();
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
        var financeiro = new Financeiro(fabrica, fonte);
        financeiro.Categorias().GarantirPadrao();
        return financeiro;
    }

    private sealed record Financeiro(FabricaConexaoSqlite Fabrica, FonteFinanceira Fonte)
    {
        public Lancamentos Lancamentos => new(Fonte);

        public GerenciarContas Contas => new(Fonte);

        public LivroCaixa Livro => new(Fonte);

        public PlanejamentoFinanceiro Planejamento => new(Fonte, new RepositorioOrcamentoSqlite(Fabrica), new RepositorioMetaSqlite(Fabrica));

        public GerenciarCategorias Categorias() => new(Fonte.Categorias, Fonte.Lancamentos, Fonte.Vinculos);

        public ContaFinanceira Conta(decimal saldoInicial = 0, DateOnly? em = null) =>
            Contas.Criar(new ContaComando("Corrente", TipoConta.ContaCorrente, "Banco", "BRL", saldoInicial, em ?? new DateOnly(2026, 1, 1), null));

        public ContaFinanceira Cartao(int fechamento, int vencimento) =>
            Contas.Criar(new ContaComando("Cartão", TipoConta.CartaoCredito, "Banco", "BRL", 0, new DateOnly(2026, 1, 1), null, 5000, fechamento, vencimento));

        public Lancamento Registrar(TipoLancamento tipo, ContaFinanceira conta, decimal valor, DateOnly data, DateOnly? pagoEm = null) =>
            Lancamentos.Registrar(new LancamentoComando(tipo, conta.Id, null, valor, data, pagoEm, $"{tipo} {valor}",
                CategoriasPadrao.Id(tipo == TipoLancamento.Receita ? CategoriasPadrao.OutrasReceitas : CategoriasPadrao.Outros))).Single();
    }
}
